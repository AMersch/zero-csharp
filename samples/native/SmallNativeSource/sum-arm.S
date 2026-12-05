// int zn_sum_bytes(byte* bytes, int count) for the Cortex-M boards (the
// Pico 2's M33, the Uno R4's M4), called by samples/SmallNativeSource.cs.
//
// The Arm calling convention: bytes in r0, count in r1, the sum back in r0.
    .syntax unified
    .thumb
    .text
    .globl zn_sum_bytes
    .type zn_sum_bytes, %function
    .thumb_func
zn_sum_bytes:
    movs r2, #0
    cmp r1, #0
    ble 2f
1:  ldrb r3, [r0], #1       // the next byte, and move on
    adds r2, r2, r3
    subs r1, r1, #1
    bne 1b
2:  mov r0, r2
    bx lr
    .size zn_sum_bytes, . - zn_sum_bytes
