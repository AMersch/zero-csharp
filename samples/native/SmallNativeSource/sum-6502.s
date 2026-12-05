; int zn_sum_bytes(byte* bytes, int count) for the C64 and the X16, which
; bind [DllImport("libc")] to cs_ and the EntryPoint (samples/SmallNativeSource.cs).
;
; llvm-mos's calling convention: bytes in __rc2/__rc3; count, a C long, in
; A, X, __rc4, __rc5 (low byte first); the sum back in A, X, __rc2, __rc3.
; A 6502 sees 64 KB, so count fits in A and X, and the sum (at most
; 65535 * 255) in three bytes.
    .text
    .globl cs_zn_sum_bytes
cs_zn_sum_bytes:
    sta __rc4           ; bytes left, low byte
    stx __rc5           ; and high byte
    lda #0
    sta __rc6           ; the sum, three bytes
    sta __rc7
    sta __rc8
    tay                 ; y: where in the current 256-byte page
.Lnext:
    lda __rc4
    ora __rc5
    beq .Ldone
    clc
    lda (__rc2),y
    adc __rc6
    sta __rc6
    bcc .Lcarried
    inc __rc7
    bne .Lcarried
    inc __rc8
.Lcarried:
    iny
    bne .Lcount
    inc __rc3           ; on to the next page
.Lcount:
    lda __rc4           ; bytes left - 1
    bne .Llow
    dec __rc5
.Llow:
    dec __rc4
    jmp .Lnext
.Ldone:
    lda __rc8
    sta __rc2
    lda #0
    sta __rc3
    lda __rc6
    ldx __rc7
    rts
