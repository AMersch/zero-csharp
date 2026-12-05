#!/usr/bin/env python3
"""Names the methods in the trace a failing program prints.

Environment.FailFast ends its message with one line, "at +0x13cc +0x1445c ...":
the return addresses of the calls the program was in, innermost first, as
offsets from the start of the program. Programs are built without their
symbols, so this script reads them from what the build kept:

    bin/sym/<Sample>.map    Linux (lld's link map; bin/android/sym too)
    bin/mac/sym/<Sample>    macOS (an unstripped copy; bin/ios/sym too)
    bin/win/<Sample>.map    Windows (lld-link's map)

    python3 scripts/symbolize.py SYMBOLS < output

copies its input to its output, with each trace line replaced by one line per
call, as .NET writes them ("   at Method +0x12"). The frames at the top that
are zerocore's own way to the failure (FailFast, the throw helpers) are left
out. Reads the copies with nm (Xcode's on macOS, binutils' on Linux; NM= to
choose another).

run.sh sends a program's whole output through this, so it must never lose or
hold back any of it: bytes are copied as they are (no decoding, no newline
translation), as soon as they arrive; a partial line waits only while it could
still become a trace line. The symbols are read when the first trace line
comes, and if they can't be, the line is copied unchanged.
"""

import bisect
import os
import re
import signal
import subprocess
import sys

TRACE = re.compile(rb"^at((?: \+0x[0-9a-f]+)+)\r?$")
# What the start of a trace line can look like before its newline arrives.
TRACE_PREFIX = re.compile(rb"^(a|at|at(?: \+0x[0-9a-f]+)*(?: \+?0?x?[0-9a-f]*)?\r?)$")

# zerocore's own frames between the failure and the code that failed: exact
# names (Mach-O's leading underscore removed), skipped only at the top.
ZEROCORE_FRAMES = re.compile(
    r"^(S_P_CoreLib_System_Environment__(FailFast|WriteTrace)"
    r"|S_P_CoreLib_Internal_Runtime_CompilerHelpers_ThrowHelpers__\w+"
    r"|S_P_CoreLib_System_Runtime_RuntimeExports__Rhp\w+"
    r"|S_P_CoreLib_System_Runtime_CatchFrames__Throw"
    r"|S_P_CoreLib_System_Runtime_Platform__\w+"  # unoptimized: the imports' stubs
    r"|RhpThrowEx|RhpFallbackFailFast|ZeroBacktrace|backtrace)$"
)


def read_nm(path):
    """(addresses, names, image start) from a program with its symbols."""
    nm = os.environ.get("NM", "nm")
    output = subprocess.run([nm, "-n", path], check=True, capture_output=True,
                            text=True, errors="replace").stdout
    addresses, names, start = [], [], None
    for line in output.splitlines():
        parts = line.split()
        if len(parts) != 3:
            continue
        address, kind, name = parts
        value = int(address, 16)
        # The image's first byte: ELF's header (zerocore/native/*.S asks for
        # __ehdr_start), Mach-O's (the program's __mh_execute_header).
        if name in ("__ehdr_start", "__mh_execute_header", "___dso_handle"):
            start = value if start is None else min(start, value)
        # Code: "t", or "s" for ILC's __managedcode section on Mach-O. A
        # return address is always in code, so its nearest symbol below is
        # in the same section whatever other sections hold.
        if kind.lower() in ("t", "s"):
            addresses.append(value)
            names.append(name)
    return addresses, names, start


def read_elf_map(path):
    """The same from lld's map of an ELF program: "VMA LMA Size Align" and a
    name, indented by what it is: an output section (".text"), an input
    section in it, or a symbol. Only symbols in code sections count. The map
    doesn't list __ehdr_start, but the first section follows the headers at
    the start of the image, in its first page."""
    addresses, names, start, code = [], [], None, False
    line_re = re.compile(r"^\s*([0-9a-f]+)\s+[0-9a-f]+\s+[0-9a-f]+\s+\d+ ( *)(\S+)")
    with open(path, errors="replace") as f:
        for line in f:
            m = line_re.match(line)
            if not m:
                continue
            value, depth, name = int(m.group(1), 16), len(m.group(2)), m.group(3)
            if depth == 0:  # an output section
                if start is None and value != 0:
                    start = value & ~0xFFF
                code = name in (".text", "__managedcode", "__unbox", ".init", ".fini", ".plt") \
                    or name.startswith(".text.")
            elif depth >= 16 and code:  # a symbol
                addresses.append(value)
                names.append(name)
    pairs = sorted(zip(addresses, names))
    return [a for a, _ in pairs], [n for _, n in pairs], start


def read_map(path):
    """lld's map of an ELF program, or lld-link's of a Windows one."""
    with open(path, errors="replace") as f:
        first = f.readline()
    if "VMA" in first and "LMA" in first:
        return read_elf_map(path)
    return read_coff_map(path)


def read_coff_map(path):
    """The same from lld-link's map: its sections ("0001:00000000 00001950H
    .text  CODE"), then its symbols ("0001:0000e210  name  000000014000f210
    obj"). Only symbols in code sections count."""
    addresses, names, start, code = [], [], None, set()
    section = re.compile(r"^\s*([0-9a-f]{4}):[0-9a-f]{8}\s+[0-9a-f]+H\s+\S+\s+CODE\b", re.I)
    entry = re.compile(r"^\s*([0-9a-f]{4}):[0-9a-f]{8}\s+(\S+)\s+([0-9a-f]{16})\s", re.I)
    base = re.compile(r"Preferred load address is ([0-9a-f]+)", re.I)
    with open(path, errors="replace") as f:
        for line in f:
            m = base.search(line)
            if m:
                start = int(m.group(1), 16)
                continue
            m = section.match(line)
            if m:
                code.add(m.group(1))
                continue
            m = entry.match(line)
            if m and m.group(1) in code:
                addresses.append(int(m.group(3), 16))
                names.append(m.group(2))
    pairs = sorted(zip(addresses, names))
    return [a for a, _ in pairs], [n for _, n in pairs], start


def clean(name):
    # Mach-O puts an underscore before every C name; ILC names a method
    # <Assembly>_<Namespace>_<Type>__<Method>.
    if name.startswith("_") and not name.startswith("__"):
        name = name[1:]
    return name


def named(trace, symbols):
    """The lines for one trace line's offsets."""
    addresses, names, start = symbols
    out = []
    top = True
    for word in trace.split():
        offset = int(word[1:], 16)
        # A return address is the instruction after the call: one byte
        # back is inside the call, which belongs to the caller.
        address = start + offset - 1
        i = bisect.bisect_right(addresses, address) - 1
        if i < 0:
            out.append(f"   at ? {word.decode()}\n")
            top = False
            continue
        name = clean(names[i])
        if top and ZEROCORE_FRAMES.match(name):
            continue
        top = False
        out.append(f"   at {name} +0x{address + 1 - addresses[i]:x}\n")
    return "".join(out).encode()


class Symbols:
    """Read the first time a trace line needs them."""

    def __init__(self, path):
        self.path = path
        self.loaded = False
        self.table = None

    def get(self):
        if not self.loaded:
            self.loaded = True
            try:
                table = (read_map if self.path.endswith(".map") else read_nm)(self.path)
                self.table = table if table[2] is not None else None
            except Exception:  # no nm, an unreadable file: no names
                self.table = None
        return self.table


def main():
    if len(sys.argv) != 2:
        sys.exit("usage: symbolize.py SYMBOLS < output")
    # Ctrl-C is for the program: run.sh passes it on, and this goes on
    # copying until the program's end of output.
    signal.signal(signal.SIGINT, signal.SIG_IGN)
    inp, out = sys.stdin.fileno(), sys.stdout.fileno()
    symbols = Symbols(sys.argv[1])
    held = b""          # the start of a line that may be a trace line
    passing = False     # in a line already known not to be one
    while True:
        chunk = os.read(inp, 65536)
        if not chunk:
            break
        data = held + chunk
        held = b""
        written = []
        while data:
            newline = data.find(b"\n")
            if passing:
                end = len(data) if newline < 0 else newline + 1
                written.append(data[:end])
                data = data[end:]
                passing = newline < 0
                continue
            if newline < 0:
                # A partial line: held only while it could still be a trace.
                if TRACE_PREFIX.match(data):
                    held = data
                else:
                    written.append(data)
                    passing = True
                data = b""
                continue
            line, data = data[:newline + 1], data[newline + 1:]
            m = TRACE.match(line[:-1])
            table = symbols.get() if m else None
            written.append(named(m.group(1), table) if table else line)
        if written:
            os.write(out, b"".join(written))
    if held:
        os.write(out, held)


if __name__ == "__main__":
    try:
        main()
    except BrokenPipeError:
        pass
