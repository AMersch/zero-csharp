; int zn_answer(): ANSWER (answer.inc, beside this file). On the 6502,
; [DllImport("libc")] NAME calls cs_NAME, and llvm-mos returns 32 bits in A,
; X, __rc2 and __rc3.
    .include "answer.inc"
    .text
    .globl cs_zn_answer
cs_zn_answer:
    lda #ANSWER
    ldx #0
    stx __rc2
    stx __rc3
    rts

; Data after a label: changing payload.bin builds the program again.
    .section .rodata.zn_payload,"a",@progbits
zn_payload: .incbin "payload.bin"
