// int zn_answer(void): 90, for a Cortex-M (Thumb).
    .syntax unified
    .thumb
    .text
    .globl zn_answer
    .type zn_answer, %function
    .thumb_func
zn_answer:
    movs r0, #90
    bx lr
