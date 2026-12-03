; int zn_answer(): 90. On the 6502, [DllImport("libc")] NAME calls cs_NAME,
; and llvm-mos returns 32 bits in A, X, __rc2 and __rc3.
    .text
    .globl cs_zn_answer
cs_zn_answer:
    lda #90
    ldx #0
    stx __rc2
    stx __rc3
    rts
