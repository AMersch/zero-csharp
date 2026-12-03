#!/usr/bin/env bash
# Checks the DOS monotonic clock's arithmetic (dos/runtime.c's
# dos_milliseconds) on this machine with its own C compiler: 40 days of BIOS
# ticks, where ticks * 925 in 32 bits once passed 2^32 after 2.95 days and
# set the clock 49.7 days ahead. A real run would take days. ./test.sh --dos
# runs it first.
set -euo pipefail
cd "$(dirname "$0")/../.."
work=bin/dos/clock
mkdir -p "$work"
python3 - "$work/clock.h" <<'PY'
import sys
s = open("dos/runtime.c").read()
start = s.index("static u32 dos_milliseconds")
end = s.index("\n}\n", start) + 3
open(sys.argv[1], "w").write(s[start:end])
PY
${CC:-cc} -O2 -Wall -I "$work" tests/dos-clock/check.c -o "$work/check"
if out=$("$work/check"); then
    echo "PASS DOS clock arithmetic ($out)"
else
    echo "$out"
    echo "FAIL DOS clock arithmetic (dos/runtime.c dos_milliseconds)"
    exit 1
fi
