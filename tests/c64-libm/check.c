// One of the C64's math functions (musl's from efi/libm, or the C64's own
// from c64/runtime.c; TEST_<name> says which) on fixed inputs, printed as
// bits: run.sh builds this for llvm-mos's 6502 simulator and for the
// machine it runs on, and compares the outputs. musl was written for a
// 32-bit int; llvm-mos's is 16 bits, and a slip there shows as a different
// answer for some input.
//
// TEST_huge runs on the 6502 only: sin and cos of arguments past where the
// C64's reduction stops being exact (c64/runtime.c, __rem_pio2_large) must
// still be in [-1, 1], with sin^2 + cos^2 = 1.

#include <stdio.h>
#include <stdint.h>
#include <string.h>

double sin(double), cos(double), tan(double), atan2(double, double), exp(double), log(double);
double log10(double), log2(double), pow(double, double), rint(double);
float sinf(float), cosf(float), expf(float), logf(float), powf(float, float), rintf(float), tanhf(float);

double sin(double), cos(double);
static double fabs_(double x) { return x < 0 ? -x : x; }
static int ilogb_(double x) { uint64_t b; memcpy(&b, &x, 8); return (int)((b >> 52) & 0x7ff) - 1023; }
static double scalbn_(double x, int n) { while (n > 0) { x *= 2; n--; } while (n < 0) { x /= 2; n++; } return x; }

static uint64_t state = 0x9E3779B97F4A7C15ull;
static uint64_t next(void)
{
    state ^= state << 13;
    state ^= state >> 7;
    state ^= state << 17;
    return state;
}

static double as_double(uint64_t bits) { double d; memcpy(&d, &bits, 8); return d; }
static uint64_t bits_of(double d) { uint64_t b; memcpy(&b, &d, 8); return b; }
static uint32_t bits_of_f(float f) { uint32_t b; memcpy(&b, &f, 4); return b; }

// A double spread over magnitudes: sign, an exponent in [-range, range]
// around 1, random fraction bits. range 1100: everything, inf and nan
// included.
static double any(int range)
{
    uint64_t r = next();
    int e = (int)(r % (unsigned)(2 * range + 1)) - range + 1023;
    if (e < 0) e = 0;
    if (e > 2047) e = 2047;
    uint64_t bits = ((r >> 63) << 63) | ((uint64_t)e << 52) | (next() & 0xFFFFFFFFFFFFFull);
    return as_double(bits);
}

static void hex64(uint64_t v)
{
    static const char digits[] = "0123456789abcdef";
    char s[17];
    for (int i = 15; i >= 0; i--) { s[i] = digits[v & 15]; v >>= 4; }
    s[16] = 0;
    fputs(s, stdout);
}

// A NaN's sign and payload mean nothing, and machines differ in them: 0/0
// on x86's SSE is -NaN (fff8...), on the 6502's soft float and on Arm +NaN
// (7ff8...). Every NaN result is printed as +NaN; any other bits must match.
static uint64_t result64(uint64_t b)
{
    return (b & 0x7FFFFFFFFFFFFFFFull) > 0x7FF0000000000000ull ? 0x7FF8000000000000ull : b;
}

static uint64_t result32(uint64_t b)
{
    return (b & 0x7FFFFFFFull) > 0x7F800000ull ? 0x7FC00000ull : b;
}

static void out(char name, uint64_t in, uint64_t result)
{
    putchar(name);
    putchar(' ');
    hex64(in);
    putchar(' ');
    hex64(result);
    putchar('\n');
}

static const double specials[] = {
    0.0, -0.0, 1.0, -1.0, 0.5, 2.0, 3.141592653589793, 1.5707963267948966, 1e-300, 1e300,
    710.0, -745.0, 1e22, 6.0e5, 2.5, -2.5, 3.5, 0.49999999999999994,
};

int main(void)
{
    int count = 0;
    for (int i = 0; i < (int)(sizeof specials / sizeof specials[0]) + COUNT; i++) {
        double x = i < (int)(sizeof specials / sizeof specials[0]) ? specials[i] : any(i % 3 == 0 ? 1100 : 40);
#if defined(TEST_sin) || defined(TEST_cos) || defined(TEST_tan) || defined(TEST_sinf) || defined(TEST_cosf)
        // Up to 2^20: below 2^20*pi/2, where the C64's reduction takes over.
        if (fabs_(x) >= 1048576.0 && x == x && fabs_(x) != 1.0 / 0.0)
            x = scalbn_(x, -(int)(ilogb_(x) - 19));
#endif
#if defined(TEST_huge)
        if (!(fabs_(x) >= 2e6) || x != x || fabs_(x) == 1.0 / 0.0)
            continue;
        {
            double sx = sin(x), cx = cos(x), one = sx * sx + cx * cx - 1;
            if (!(sx >= -1 && sx <= 1 && cx >= -1 && cx <= 1 && one > -1e-12 && one < 1e-12))
                out('!', bits_of(x), bits_of(one));
            count++;
            continue;
        }
#endif
        // Every fourth y a small whole number: pow of a negative base.
        double y = i % 4 == 0 ? (double)((int)(next() % 21) - 10) : any(8);
        float xf = (float)x, yf = (float)y;
#if defined(TEST_sin)
        out('s', bits_of(x), result64(bits_of(sin(x))));
#elif defined(TEST_cos)
        out('c', bits_of(x), result64(bits_of(cos(x))));
#elif defined(TEST_tan)
        out('t', bits_of(x), result64(bits_of(tan(x))));
#elif defined(TEST_atan2)
        out('a', bits_of(x) ^ bits_of(y), result64(bits_of(atan2(y, x))));
#elif defined(TEST_exp)
        out('e', bits_of(x), result64(bits_of(exp(x))));
#elif defined(TEST_log)
        out('l', bits_of(x), result64(bits_of(log(x))));
#elif defined(TEST_log10)
        out('L', bits_of(x), result64(bits_of(log10(x))));
#elif defined(TEST_log2)
        out('2', bits_of(x), result64(bits_of(log2(x))));
#elif defined(TEST_pow)
        out('p', bits_of(x) ^ bits_of(y), result64(bits_of(pow(x, y))));
#elif defined(TEST_rint)
        out('r', bits_of(x), result64(bits_of(rint(x))));
#elif defined(TEST_sinf)
        out('S', bits_of_f(xf), result32(bits_of_f(sinf(xf))));
#elif defined(TEST_cosf)
        out('C', bits_of_f(xf), result32(bits_of_f(cosf(xf))));
#elif defined(TEST_expf)
        out('E', bits_of_f(xf), result32(bits_of_f(expf(xf))));
#elif defined(TEST_logf)
        out('G', bits_of_f(xf), result32(bits_of_f(logf(xf))));
#elif defined(TEST_powf)
        out('P', bits_of_f(xf) ^ bits_of_f(yf), result32(bits_of_f(powf(xf, yf))));
#elif defined(TEST_rintf)
        out('R', bits_of_f(xf), result32(bits_of_f(rintf(xf))));
#elif defined(TEST_tanhf)
        out('T', bits_of_f(xf), result32(bits_of_f(tanhf(xf))));
#endif
        (void)xf; (void)yf; (void)y;
        count++;
    }
    printf("%d\n", count);
    return 0;
}
