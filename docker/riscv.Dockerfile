# The RISC-V microcontroller tools (./build.sh --riscv): LLVM 18's clang and
# lld, which read NativeAOT-LLVM's bitcode (written by the same LLVM 18), and
# picolibc for RISC-V, the C library the Cortex-M programs use too. gcc is
# there for libgcc only: the software floating point and 64-bit division of a
# processor with neither.
FROM ubuntu:24.04
RUN apt-get update \
 && apt-get install -y --no-install-recommends clang-18 lld-18 llvm-18 \
    picolibc-riscv64-unknown-elf gcc-riscv64-unknown-elf \
 && rm -rf /var/lib/apt/lists/*
ENV PATH=/usr/lib/llvm-18/bin:$PATH
