// int zn_answer(void) in x64 or arm64 assembly for the targets bflat links:
// 93, so the test sees that this ran. The preprocessor (.S) picks the
// processor, and the name: macOS and iOS put _ before C names.
#if defined(__APPLE__)
#define NAME _zn_answer
#else
#define NAME zn_answer
#endif
    .text
    .globl NAME
#if defined(__x86_64__)
NAME:
    movl $93, %eax
    ret
#elif defined(__aarch64__)
    .p2align 2
NAME:
    mov w0, #93
    ret
#else
#error "zn_answer is written for x64 and arm64"
#endif
#if defined(__ELF__)
    // No executable stack.
    .section .note.GNU-stack,"",%progbits
#endif
