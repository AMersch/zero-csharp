#!/usr/bin/env bash
# Compiles and links RISC-V programs (./build.sh --riscv), in the
# zero-riscv-tools image (docker/riscv.Dockerfile) with the repository at the
# working directory. build.sh has already turned each program's WebAssembly
# object files into assembly (zero-bitcode wasm2riscv, in
# bin/riscv/obj/<Sample>); this compiles that, the bitcode and the runtime,
# and links bin/riscv/<Sample>.elf.
#
# Usage: riscv/compile.sh <Sample>...
# Env:   RISCV_EXTRA_CFLAGS  more flags for the runtime (ZERO_STACK_CHECK)
set -euo pipefail
source ./env.sh

picolibc=/usr/lib/picolibc/riscv64-unknown-elf
libc=$picolibc/lib/$RISCV_MULTILIB
libgcc=$(dirname "$(riscv64-unknown-elf-gcc -march=rv32imac -mabi=ilp32 -print-libgcc-file-name)")
cc=(clang "${RISCV_TARGET[@]}")
cflags=(-isystem "$picolibc/include")
obj=bin/riscv/obj
extra=()
read -r -a extra <<< "${RISCV_EXTRA_CFLAGS:-}"

# A section per function: --gc-sections then drops what a program never
# calls, as on Cortex-M.
"${cc[@]}" "${cflags[@]}" "${RISCV_DEFINES[@]}" -Os -ffunction-sections -fdata-sections -Wall -Wextra \
    ${extra[@]+"${extra[@]}"} -c riscv/runtime.c -o "$obj/runtime.o"
"${cc[@]}" "${cflags[@]}" "${RISCV_DEFINES[@]}" -Os -ffunction-sections -fdata-sections -Wall -Wextra \
    -c arm/semihost.c -o "$obj/semihost.o"
clang -E -P -x c -DLIBC_LD_FILE=picolibcpp.ld "$RISCV_LAYOUT" -o "$obj/layout.ld"

for name in "$@"; do
    out=$obj/$name
    bitcode=bin/riscv/bitcode/$name
    for source in "$out"/*.s; do
        "${cc[@]}" -c "$source" -o "$source.o"
    done
    for source in "$out"/*.c; do
        [ -f "$source" ] || continue
        "${cc[@]}" "${cflags[@]}" -Os -ffreestanding -c "$source" -o "$source.o"
    done
    for bc in "$bitcode/$name".*.bc; do
        source=$out/$(basename "${bc%.bc}")
        # One thread, so the flag compiled code checks after every call
        # (RhpExceptionThrown) needs no thread-local storage (see DOS).
        "${cc[@]}" -Wno-override-module -S -emit-llvm "$bc" -o "$source.bc.ll"
        sed -E 's/^(@[A-Za-z0-9_.$]+ = external) thread_local /\1 /' "$source.bc.ll" > "$source.ll"
        rm "$source.bc.ll"
        if grep -qw thread_local "$source.ll"; then
            echo "Error: thread-local variables left in $source.ll" >&2
            exit 1
        fi
        "${cc[@]}" -Wno-override-module -Os -c "$source.ll" -o "$source.o"
    done
    # The program's file positions are 64 bits, this C library's 32: its
    # calls go to riscv/runtime.c's stand-ins.
    for source in "$out"/*.o; do
        llvm-objcopy --redefine-sym fseeko=zero_fseeko64 --redefine-sym ftello=zero_ftello64 "$source"
    done

    # GNU ld, not lld: picolibc's linker script uses ALIGN_WITH_INPUT, which
    # lld 18 doesn't know. crt0-semihost: picolibc's startup code, which gets
    # the command line from the host; libsemihost: its file functions, done
    # by the host; libgcc: software floating point and 64-bit division.
    # --wrap=read: arm/semihost.c reads piped standard input from a file.
    # --no-relax: with GNU ld's relaxation, clang's code came out wrong (a
    # string's address loaded into tp instead of a1).
    # --no-warn-rwx-segments: GNU ld marks the flash segment writable under
    # picolibc's linker script (a plain C program gets it too), although every
    # section in it is read-only; riscv/runtime.c makes flash fault on a write.
    riscv64-unknown-elf-ld -m elf32lriscv -L "$libc" -L "$picolibc/lib" -L "$libgcc" \
        -T "$obj/layout.ld" --gc-sections --wrap=read --no-relax --no-warn-rwx-segments \
        -o "bin/riscv/$name.elf" "$libc/crt0-semihost.o" "$obj/runtime.o" "$obj/semihost.o" "$out"/*.o \
        --start-group -lsemihost -lc -lgcc --end-group
done
