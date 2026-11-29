#!/usr/bin/env bash
# The size ledger: how big each Commodore 64 and Arduino Uno R4 program is,
# checked against tests/expected/sizes-<target>.txt after a build.
#
# Why: those machines have 50 KB (the C64's whole program, heap and stacks)
# and 32 KB of RAM (the R4), and several samples sit within a few KB of the
# limit. A change elsewhere in lib/ or zerocore that adds a few KB to every
# program goes unnoticed until one stops fitting, long after; this makes
# the pull request that grows them say so.
#
#   sizes-c64.txt  <sample> <bytes of the .prg>
#   sizes-r4.txt   <sample> <flash bytes> <RAM bytes before the heap>
#
# A program more than SIZE_SLACK bytes (default 256) bigger than its line,
# or one with no line, fails the check; one that shrank by more is
# reported, so its line can be lowered. --update writes the sizes built now.
#
# Usage:  scripts/sizes.sh c64|r4 [--update]    (after ./build.sh --c64 / --r4)
set -euo pipefail
cd "$(dirname "$0")/.."

target=${1:?c64 or r4}
mode=${2:-check}
case "$target" in
    c64) dir=bin/c64 ext=prg ;;
    r4) dir=bin/r4 ext=elf ;;
    *) echo "Error: c64 or r4, not $target" >&2; exit 2 ;;
esac
ledger=tests/expected/sizes-$target.txt

python3 - "$target" "$dir" "$ext" "$ledger" "$mode" "${SIZE_SLACK:-256}" <<'PY'
import os, struct, sys

target, folder, ext, ledger, mode, slack = sys.argv[1:7]
slack = int(slack)

def elf_sizes(path):
    # flash and RAM as llvm-size's default (Berkeley) totals give them:
    # text = allocated, not writable; data = allocated, writable, with
    # contents; bss = allocated, without (NOBITS). Flash holds text + data,
    # RAM before the heap is data + bss. 32-bit little-endian ELF.
    with open(path, "rb") as f:
        elf = f.read()
    shoff, = struct.unpack_from("<I", elf, 0x20)
    shentsize, shnum = struct.unpack_from("<HH", elf, 0x2E)
    text = data = bss = 0
    for i in range(shnum):
        _, kind, flags, _, _, size = struct.unpack_from("<IIIIII", elf, shoff + i * shentsize)
        if not flags & 2:   # SHF_ALLOC
            continue
        if kind == 8:       # SHT_NOBITS
            bss += size
        elif flags & 1:     # SHF_WRITE
            data += size
        else:
            text += size
    return [text + data, data + bss]

def measure(name):
    path = os.path.join(folder, f"{name}.{ext}")
    return [os.path.getsize(path)] if target == "c64" else elf_sizes(path)

built = sorted(f[: -len(ext) - 1] for f in os.listdir(folder) if f.endswith("." + ext))
now = {name: measure(name) for name in built}

if mode == "--update":
    with open(ledger, "w") as f:
        for name in built:
            f.write(" ".join([name] + [str(n) for n in now[name]]) + "\n")
    print(f"[sizes] {ledger}: {len(built)} programs written")
    sys.exit(0)

recorded = {}
if os.path.exists(ledger):
    for line in open(ledger):
        parts = line.split()
        if parts:
            recorded[parts[0]] = [int(n) for n in parts[1:]]

what = ["bytes"] if target == "c64" else ["flash bytes", "RAM bytes"]
failed = False
for name in built:
    if name not in recorded:
        print(f"FAIL size of {name} ({target}): not in {ledger}")
        failed = True
        continue
    for label, was, size in zip(what, recorded[name], now[name]):
        if size > was + slack:
            print(f"FAIL size of {name} ({target}): {size} {label}, {size - was} more than {ledger} says ({was})")
            failed = True
        elif size < was - slack:
            print(f"note size of {name} ({target}): {size} {label}, {was - size} fewer than {ledger} says ({was}): lower it with scripts/sizes.sh {target} --update")
for name in sorted(set(recorded) - set(built)):
    print(f"note size of {name} ({target}): in {ledger} but not built")
if failed:
    print(f"       If the growth is meant, record it: scripts/sizes.sh {target} --update, and say why in the pull request.")
    sys.exit(1)
print(f"ok   sizes ({target}): {len(built)} programs within {slack} bytes of {ledger}")
PY
