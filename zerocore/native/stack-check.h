// The stack check: how deep a program's stacks went, for the targets where
// running off the end of one corrupts memory without a word (the C64, DOS,
// the microcontrollers). build.sh compiles a runtime with ZERO_STACK_CHECK
// when ZERO_STACK_CHECK is set; without it this file isn't included and costs
// nothing.
//
// Before Main, the runtime fills each stack's free part with a pattern; at
// exit it finds the deepest byte that isn't the pattern any more. A stack
// with less than an eighth left stops the program with a message, so a test
// run finds a program close to overflowing before it does. ZERO_STACK_CHECK=2
// also says how much of each was used, for sizing them.
//
//   machine stack, grows down:     shadow stack, grows up:
//
//   hi +-----------+ <- top         hi +-----------+
//      |   used    |                   |  pattern  |
//      +-----------+ <- deepest        +-----------+ <- deepest
//      |  pattern  |                   |   used    |
//   lo +-----------+                lo +-----------+ <- base
//
// A pattern byte the program happened to write counts as unused, so a
// measurement can be a few bytes short; an overflow past lo shows as all of
// it used. Each runtime defines ZERO_STACK_WRITE(text, length) to write to
// standard error before including this file, or ZERO_STACK_PUTCHAR(c).

#define ZERO_STACK_PATTERN 0xCD

// A size in bytes: a runtime whose stacks are smaller than 64 KB (the C64)
// defines it as unsigned, sparing 32-bit arithmetic. One that counts every
// byte (the C64 again) defines ZERO_STACK_NO_NUMBERS: at level 1 a stack's
// message then leaves out how much was used, which saves printing numbers.
#ifndef ZERO_STACK_SIZE
#define ZERO_STACK_SIZE unsigned long
#endif

__attribute__((noinline)) static void zero_stack_fill(unsigned char *lo, unsigned char *hi)
{
    volatile unsigned char *p = lo;   // volatile: not a call to memset
    while (p < hi)
        *p++ = ZERO_STACK_PATTERN;
}

// Bytes in use of a stack that grows down from hi to lo.
__attribute__((noinline)) static ZERO_STACK_SIZE zero_stack_used_down(const unsigned char *lo, const unsigned char *hi)
{
    const unsigned char *p = lo;
    while (p < hi && *p == ZERO_STACK_PATTERN)
        p++;
    return (ZERO_STACK_SIZE)(hi - p);
}

// Bytes in use of a stack that grows up from lo to hi.
__attribute__((noinline)) static ZERO_STACK_SIZE zero_stack_used_up(const unsigned char *lo, const unsigned char *hi)
{
    const unsigned char *p = hi;
    while (p > lo && p[-1] == ZERO_STACK_PATTERN)
        p--;
    return (ZERO_STACK_SIZE)(p - lo);
}

#if ZERO_STACK_CHECK >= 2 || !defined(ZERO_STACK_NO_NUMBERS)
#define ZERO_STACK_NUMBERS 1
#endif

#ifdef ZERO_STACK_NUMBERS
static void zero_stack_write_number(ZERO_STACK_SIZE n)
{
    char digits[12];
    int i = sizeof digits;
    do {
        digits[--i] = (char)('0' + n % 10);
        n /= 10;
    } while (n != 0);
#ifdef ZERO_STACK_PUTCHAR
    while (i < (int)sizeof digits)
        ZERO_STACK_PUTCHAR(digits[i++]);
#else
    ZERO_STACK_WRITE(digits + i, sizeof digits - i);
#endif
}
#endif

static void zero_stack_write_text(const char *text)
{
#ifdef ZERO_STACK_PUTCHAR
    while (*text)
        ZERO_STACK_PUTCHAR(*text++);
#else
    ZERO_STACK_SIZE length = 0;
    while (text[length])
        length++;
    ZERO_STACK_WRITE(text, length);
#endif
}

// Reports on one stack: returns 1 (after saying so) if less than an eighth of
// it was left.
static int zero_stack_check(const char *name, ZERO_STACK_SIZE used, ZERO_STACK_SIZE size)
{
    int close = used > size - size / 8;
#if ZERO_STACK_CHECK < 2
    if (!close)
        return 0;
#endif
#if ZERO_STACK_CHECK < 2
    zero_stack_write_text("Stack check: the ");
#else
    zero_stack_write_text(close ? "Stack check: the " : "Stack check: ");
#endif
    zero_stack_write_text(name);
#ifdef ZERO_STACK_NUMBERS
    zero_stack_write_text(" used ");
    zero_stack_write_number(used);
    zero_stack_write_text(" of ");
    zero_stack_write_number(size);
    zero_stack_write_text(close ? " bytes: less than 1/8 was left\n" : " bytes\n");
#else
    zero_stack_write_text(" had less than 1/8 left\n");
#endif
    return close;
}
