#!/usr/bin/env bash
# Checks the C64's math functions (musl's, efi/libm, which the C64 link
# compiles beside c64/runtime.c for Math.Sin, Math.Exp and the rest, and
# the C64's own pow and huge-argument reduction from c64/runtime.c): each
# on the same 400 inputs in llvm-mos's 6502 simulator (mos-sim) and on this
# machine. musl's answers must be the same, bit for bit; pow within 1 ulp. musl was
# written for a 32-bit int; llvm-mos's is 16 bits, and a slip there (a shift
# that overflows) shows as a different answer for some input. ./test.sh
# --c64 runs it. Needs ./setup.sh --c64 and a C compiler for this machine.
set -euo pipefail
cd "$(dirname "$0")/../.."
source ./env.sh

if [ ! -x "$LLVM_MOS/bin/mos-sim" ]; then
    echo "Error: no llvm-mos in $LLVM_MOS. Run ./setup.sh --c64" >&2
    exit 1
fi
cc=${CC:-$(command -v clang || command -v cc)}
work=bin/c64/libm
mkdir -p "$work"

# The C64's floating point (c64/runtime.c, from "floating point" to the end
# of "math the C64 has its own of"), on its own: its floor, sqrt and the
# rest, and what it links instead of musl's pow and __rem_pio2_large.
python3 - "$work/own.c" <<'PY'
import sys
s = open("c64/runtime.c").read()
start = s.index("// ---- floating point")
end = s.index("// ---- end of the C64's own math")
head = ("typedef long i32;\ntypedef unsigned long u32;\ntypedef long long i64;\n"
        "typedef unsigned long long u64;\n")
open(sys.argv[1], "w").write(head + s[start:end])
PY

# Helpers every function may need (floor and sqrt come from own.c on the
# 6502, from musl and this machine's C library here).
common="__math_oflow __math_uflow __math_xflow __math_oflowf __math_uflowf __math_xflowf __math_divzero __math_divzerof __math_invalid __math_invalidf scalbn"
needs() {
    case $1 in
        sin|huge) echo "sin cos __sin __cos __rem_pio2" ;;
        cos) echo "cos __sin __cos __rem_pio2" ;;
        tan) echo "tan __tan __rem_pio2" ;;
        atan2) echo "atan2 atan" ;;
        exp) echo "exp exp_data" ;;
        log) echo "log log_data" ;;
        log10) echo "log10" ;;
        log2) echo "log2 log2_data" ;;
        pow) echo "" ;;
        rint) echo "rint" ;;
        sinf) echo "sinf __sindf __cosdf __rem_pio2f" ;;
        cosf) echo "cosf __sindf __cosdf __rem_pio2f" ;;
        expf) echo "expf exp2f_data" ;;
        logf) echo "logf logf_data" ;;
        powf) echo "powf powf_data exp2f_data" ;;
        rintf) echo "rintf" ;;
        tanhf) echo "tanhf expm1f" ;;
    esac
}

# How the 6502's answers are judged: musl's must be the same bits as on this
# machine; the C64's own pow within one unit in the last place of this
# machine's own pow (and the same bits for every special value).
ulp_check() {
    python3 - "$1" "$2" <<'PY'
import struct, sys
def lines(p):
    return [l.split() for l in open(p) if l.startswith("p ")]
def key(h):
    b = int(h, 16)
    return b if b < 1 << 63 else (1 << 63) - b  # ordered like the doubles
def nan(h):
    b = int(h, 16) & ((1 << 63) - 1)
    return b > 0x7FF0000000000000
bad = 0
for (_, i1, a), (_, i2, b) in zip(lines(sys.argv[1]), lines(sys.argv[2])):
    if nan(a) and nan(b):
        continue
    if nan(a) != nan(b) or abs(key(a) - key(b)) > 1:
        if bad < 5:
            print(f"       input {i1}: 6502 {a}, this machine {b}")
        bad += 1
sys.exit(1 if bad else 0)
PY
}

failed=0
total=0
for fn in sin cos tan atan2 exp log log10 log2 pow rint sinf cosf expf logf powf rintf tanhf huge; do
    musl=()
    for f in $(needs $fn) $common; do musl+=("efi/libm/$f.c"); done
    flags=(-std=c99 -w -DCOUNT=400 "-DTEST_$fn" -Iefi/libm/include)
    "$LLVM_MOS/bin/mos-sim-clang" -Os "${flags[@]}" tests/c64-libm/check.c "${musl[@]}" "$work/own.c" -o "$work/$fn.mos"
    "$LLVM_MOS/bin/mos-sim" "$work/$fn.mos" > "$work/$fn.mos.txt"
    total=$((total + $(tail -1 "$work/$fn.mos.txt")))
    if [ "$fn" = huge ]; then
        if grep -q '^!' "$work/$fn.mos.txt"; then
            echo "FAIL huge arguments: sin or cos out of range, or sin^2 + cos^2 isn't 1 (input, sin^2 + cos^2 - 1):"
            grep '^!' "$work/$fn.mos.txt" | head -5 | sed 's/^/       /'
            failed=1
        fi
        continue
    fi
    # This machine: musl's own, with its exact reduction (never reached:
    # the inputs stay below it); for pow, this machine's C library.
    host=("${musl[@]}" efi/libm/floor.c)
    [ "$fn" != pow ] && [[ "$(needs $fn)" == *__rem_pio2* ]] && host+=(efi/libm/__rem_pio2_large.c)
    # -ffp-contract=off: no fused multiply-adds, which the 6502 hasn't.
    # musl's features.h, math.h and endian.h (efi/libm/include) have the
    # names of glibc's own: musl's sources are built freestanding so they
    # never reach glibc's headers, and check.c without them.
    rm -rf "$work/$fn.obj" && mkdir -p "$work/$fn.obj"
    (cd "$work/$fn.obj" && "$cc" -O2 -ffp-contract=off -fno-builtin -ffreestanding -std=c99 -w \
        "-I$OLDPWD/efi/libm/include" -c "${host[@]/#/$OLDPWD/}")
    "$cc" -O2 -ffp-contract=off -fno-builtin -std=c99 -w -DCOUNT=400 "-DTEST_$fn" \
        tests/c64-libm/check.c "$work/$fn.obj"/*.o -lm -o "$work/$fn.host"
    "$work/$fn.host" > "$work/$fn.host.txt"
    if [ "$fn" = pow ]; then
        if ! ulp_check "$work/$fn.mos.txt" "$work/$fn.host.txt"; then
            echo "FAIL pow: the C64's own (c64/runtime.c) is more than 1 ulp from this machine's"
            failed=1
        fi
    elif ! diff -q "$work/$fn.mos.txt" "$work/$fn.host.txt" > /dev/null; then
        echo "FAIL $fn: the 6502's answers differ (input, 6502, this machine):"
        diff "$work/$fn.mos.txt" "$work/$fn.host.txt" | head -6 | sed 's/^/       /'
        failed=1
    fi
done
if [ "$failed" -ne 0 ]; then
    echo "FAIL C64 math functions"
    exit 1
fi
echo "PASS C64 math functions (17 functions and huge arguments, $total inputs: musl's bit for bit as on this machine, pow within 1 ulp)"
