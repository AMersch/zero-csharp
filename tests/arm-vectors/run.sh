#!/usr/bin/env bash
# Checks the interrupt table of arm/runtime.c when both of the Pico 2's
# cores attach handlers (zero_irq_attach): each core has its own VTOR, the
# table is shared, and a core that attached second once filled the table
# again, wiping the other core's handlers. QEMU's board has one core, so
# this runs the C on this machine, with a VTOR per pretend core. ./test.sh
# --pico2 runs it first.
set -euo pipefail
cd "$(dirname "$0")/../.."
work=bin/arm-vectors
mkdir -p "$work"
python3 - "$work/vectors.h" <<'PY'
import re, sys
s = open("arm/runtime.c").read()
start = s.index("// An interrupt that was enabled without a handler.")
end = s.index("// Enables a line (NVIC_ISER)")
part = s[start:end]
# Host code: no sections, and no Arm barriers.
part = re.sub(r'__attribute__\(\(section\([^)]*\)\)\)', '', part)
part = re.sub(r'__asm__ volatile\([^;]*\);', ';', part)
open(sys.argv[1], "w").write(part)
PY
${CC:-cc} -O1 -Wall -Wno-unused-function -Wno-pointer-to-int-cast -I "$work" tests/arm-vectors/check.c -o "$work/check"
if out=$("$work/check"); then
    echo "PASS the interrupt table with two cores ($(echo "$out" | wc -l | tr -d ' ') orders)"
else
    echo "$out"
    echo "FAIL the interrupt table with two cores (arm/runtime.c use_ram_vectors)"
    exit 1
fi
