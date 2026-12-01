// The native half of zerocore on the Commander X16.
//
// c64/runtime.c with the X16's differences: a 65C02 at 8 MHz, 38 KB of fixed
// RAM from $0801 to $9EFF (llvm-mos's cx16 platform), the KERNAL's X16 jump
// table, a 60 Hz jiffy clock from RDTIM, and, when the program runs in the
// emulator (x16emu), the emulator's debug registers at $9FB0-$9FBF for what
// the C64 gets from VICE: a port that is the program's standard output and a
// register that reports its exit code. Everything else, the heap, the
// shadow stack, the Rhp* functions, is the same C, for the same bitcode.
//
// C's int is 16 bits here and C#'s is 32: see c64/runtime.c, whose notes on
// the cs_ prefix and the 4-byte object references hold here too.

#include <cbm.h>
#include <cx16.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef long i32;
typedef unsigned long u32;
typedef long long i64;
typedef unsigned long long u64;

// ---- entry and exit ---------------------------------------------------------

i32 __managed__Main(i32 argc, char **argv);

// The emulator's debug registers (x16emu README, "Emulator I/O registers").
// $9FBE and $9FBF read "1" and "6" in the emulator, and nothing on a real
// machine. $9FBB is a port: a byte written to it is printed on the host's
// standard output, as it is (newlines and all, unlike BSOUT's echo). Writing
// a byte to $9FB9 prints "User debug 1: $xx" there.
#define EMU_ID_1 (*(volatile unsigned char *)0x9FBE)
#define EMU_ID_2 (*(volatile unsigned char *)0x9FBF)
#define EMU_STDOUT (*(volatile unsigned char *)0x9FBB)
#define EMU_DEBUG1 (*(volatile unsigned char *)0x9FB9)

// For every function here that switches the RAM bank, or puts it back after the KERNAL: it
// must stay in fixed RAM. The link optimizes the program and this file as one, and would
// otherwise build such a function into a caller in a code bank, which then switches away the
// very code that is running. (Seen with constant arguments: Banks.Fill(0, 400, 1) hung.)
#define FIXED_RAM __attribute__((noinline))

static char in_emulator;
static int file_errno;          // what lib/FileSystem.cs reads after a failed call: C's error numbers

// Leaves the program: back to BASIC's READY (the build links llvm-mos's
// save-basic.o, which puts back the memory BASIC needs). The exit code has
// nowhere to go on an X16, so in the emulator it is written to $9FB9, where
// cx16/run.sh finds it ("User debug 1: $xx" on the emulator's standard output)
// and ends the emulator.
static void leave(int code)
{
    if (in_emulator)
        EMU_DEBUG1 = (unsigned char)code;
    exit(code);
}

#ifdef CX16_CODE_BANKS
// A program with more code than fixed RAM holds has some of its functions in
// RAM banks 1 to CX16_CODE_BANKS (see sdk/ZeroCSharp.Bitcode/X16.cs). They
// are in a file next to the program, which one KERNAL LOAD into $A000 reads:
// it carries on into the next bank when one is full, and leaves the last one
// selected.
static void load_code_banks(void)
{
    unsigned char device = *(volatile unsigned char *)0x00BA;   // the one the program came from
    RAM_BANK = 1;
    cbm_k_setnam(CX16_BANK_FILE);
    cbm_k_setlfs(0, device ? device : 8, 0);
    void *end = cbm_k_load(0, (void *)0xA000);
    RAM_BANK = 1;
    if (end == 0 || cbm_k_readst() & 0xBF) {
        puts("can't load " CX16_BANK_FILE);
        leave(1);
    }
}
#define CODE_BANKS CX16_CODE_BANKS
#else
#define CODE_BANKS 0
#endif

int main(void)
{
    in_emulator = EMU_ID_1 == 0x31 && EMU_ID_2 == 0x36;
#ifdef CX16_CODE_BANKS
    load_code_banks();
#endif
    leave((int)__managed__Main(0, 0));
    return 0;
}

void cs_exit(i32 code) { leave((int)code); }
void cs_abort(void) { leave(134); } // what a Unix shell reports for abort()

// zerocore's startup (Runtime/Startup.cs) needs the module header to set up
// static fields of reference types; C# can't take a data symbol's address.
extern char __ReadyToRunHeader[];
void *ZeroGetModuleHeader(void *shadowStack) { (void)shadowStack; return __ReadyToRunHeader; }

// ---- transitions between native and managed code ---------------------------

// Compiled C# keeps the locals that hold object references on a stack of its
// own, the "shadow stack", which every method gets as a hidden first
// argument. It isn't checked for overflow; deep recursion needs more.
static char shadow_stack[2048];

void *RhpReversePInvokeAndPushSparseVirtualUnwindFrame(i32 frame, void *a, i32 b)
{
    (void)frame; (void)a; (void)b;
    return shadow_stack;
}
void RhpReversePInvokeReturnAndPopSparseVirtualUnwindFrame(void *frame) { (void)frame; }
void RhpPushSparseVirtualUnwindFrame(void *frame, void *table, i32 index) { (void)frame; (void)table; (void)index; }
void RhpPopSparseVirtualUnwindFrame(void) {}

// Managed code calling native code: nothing to do without a GC.
i32 RhpTrapThreads; // 0: never stop for a GC
void RhpPInvoke(void *frame) { (void)frame; }
void RhpPInvokeReturn(void *frame) { (void)frame; }

// ---- exceptions: zero mode has none ------------------------------------------

// RhpExceptionThrown, the flag compiled code checks after calls, is missing
// on purpose: ll2mos replaces every read of it with zero, and if a write
// survived the optimizer the program wouldn't link. These two are only called
// from the code those checks guard, so they normally aren't linked in either.
void *RhpHandleExceptionWasmCatch(void *a, i32 b)
{
    (void)a; (void)b;
    fputs("zero mode: exception thrown\n", stdout);
    leave(134);
    return 0;
}

void RhpHandleUnhandledException(void *a, void *b)
{
    (void)a; (void)b;
    fputs("zero mode: unhandled exception\n", stdout);
    leave(134);
}

// ---- object references ---------------------------------------------------------

// Storing an object reference: no GC, so a plain store, of all four bytes.
void RhpAssignRef(u32 *destination, void *reference) { *destination = (unsigned)reference; }
void RhpCheckedAssignRef(u32 *destination, void *reference) { *destination = (unsigned)reference; }

// Call sites of interface methods hold this function's address until their
// first call. Nothing calls it: compiled code asks zerocore for the method.
void RhpInitialDynamicInterfaceDispatch(void) { leave(134); }

// ---- memory --------------------------------------------------------------------

// The heap: the memory between the program and the stack, handed out in
// 4-byte units. zerocore keeps flags in the two low bits of pointers to what
// it allocates (an interface call's cache, for one), as every 32-bit system
// lets it, so every block starts on a multiple of 4.
//
// llvm-mos's own malloc, with the wrapper it needed (it aligns to nothing),
// came to 2.1 to 2.7 KB; this one is about half that. Each block has a 4-byte
// header: its size in units, header included, and, while it is free, the
// next free block. Free blocks are kept in address order, and one freed next
// to another becomes part of it, so an arena that grows, is freed and grows
// again reuses the same memory. A request is served by the first free block
// big enough, else from memory never used yet.
typedef struct chunk {
    struct chunk *next;
    unsigned units;
} chunk;

// The heap runs from the end of the program to 1 KB below where the stack
// is when the first block is asked for, as llvm-mos's own malloc does.
// __rc0 and __rc1 are llvm-mos's stack pointer, in the zero page.
extern char __heap_start[], __stack_reserve_size[];
extern volatile unsigned char __rc0, __rc1;
static chunk *free_list;
static chunk *unused, *heap_end;

// The C library's names: anything in it that allocates gets this heap too.
// llvm-mos's malloc then never comes into the program, which is the point:
// two allocators would hand out the same memory. (If something ever needs
// another function from its malloc.cc, such as aligned_alloc, the link
// fails on a second definition of malloc instead.)
void *malloc(size_t size)
{
    unsigned units;
    chunk **link, *block;
    if (size > 0xFFF0)
        return 0;
    units = (size + 3) / 4 + 1;
    for (link = &free_list; (block = *link) != 0; link = &block->next) {
        if (block->units >= units) {
            if (block->units == units) {
                *link = block->next;
            } else { // the block's end is the new block
                block->units -= units;
                block += block->units;
                block->units = units;
            }
            return block + 1;
        }
    }
    if (!unused) { // the first request
        unsigned stack = __rc0 | (unsigned)__rc1 << 8;
        unused = (chunk *)(((unsigned)__heap_start + 3) & ~3u);
        heap_end = (chunk *)((stack - (unsigned)__stack_reserve_size) & ~3u);
        if (heap_end < unused)
            heap_end = unused;
    }
    if ((unsigned)(heap_end - unused) < units)
        return 0;
    block = unused;
    unused += units;
    block->units = units;
    return block + 1;
}

void free(void *pointer)
{
    chunk *block, *before = 0, *after = free_list;
    if (!pointer)
        return;
    block = (chunk *)pointer - 1;
    while (after && after < block) {
        before = after;
        after = after->next;
    }
    if (after && block + block->units == after) { // joins the one after it
        block->units += after->units;
        block->next = after->next;
    } else {
        block->next = after;
    }
    if (!before)
        free_list = block;
    else if (before + before->units == block) { // and the one before it
        before->units += block->units;
        before->next = block->next;
    } else {
        before->next = block;
    }
}

void *calloc(size_t count, size_t size)
{
    unsigned long total = (unsigned long)count * size;
    void *block = total > 0xFFF0 ? 0 : malloc((size_t)total);
    if (block)
        memset(block, 0, (size_t)total);
    return block;
}

void *realloc(void *pointer, size_t size)
{
    void *block;
    size_t had;
    if (!pointer)
        return malloc(size);
    block = malloc(size);
    if (block) {
        had = (((chunk *)pointer - 1)->units - 1) * 4;
        memcpy(block, pointer, had < size ? had : size);
        free(pointer);
    }
    return block;
}

// What C# imports, with its 32-bit sizes.
void *cs_calloc(u32 count, u32 size) { return (count | size) > 0xFFF0 ? 0 : calloc((size_t)count, (size_t)size); }
void *cs_malloc(u32 size) { return size > 0xFFF0 ? 0 : malloc((size_t)size); }
void cs_free(void *pointer) { free(pointer); }
void *cs_realloc(void *pointer, u32 size) { return size > 0xFFF0 ? 0 : realloc(pointer, (size_t)size); }

void *cs_memset(void *destination, i32 value, u32 count) { return memset(destination, (int)value, (size_t)count); }
void *cs_memmove(void *destination, const void *source, u32 count) { return memmove(destination, source, (size_t)count); }

// ---- the screen and the keyboard as standard output and input -----------------

// Every character the program prints goes through here, as ASCII: putchar
// turns it into the X16's character set and calls the KERNAL. In the emulator
// it also goes, untouched, to the emulator's standard output port, which is
// how cx16/run.sh gets a program's output to the terminal.
__attribute__((noinline)) void zero_out(char character)
{
    if (in_emulator)
        EMU_STDOUT = (unsigned char)character;
    putchar(character);
}

i32 cs_write(i32 file, const char *buffer, u32 count)
{
    (void)file; // standard output and standard error are both the screen
    for (u32 i = 0; i < count; i++)
        zero_out(buffer[i]);
    return (i32)count;
}

i32 cs_puts(const char *text)
{
    while (*text)
        zero_out(*text++);
    zero_out('\n');
    return 0;
}

// Reads from the keyboard, a line at a time: the KERNAL's own line editor,
// with a cursor, hands a line over when RETURN is pressed (getchar turns it
// into ASCII). Like a terminal, a read returns what is left of the current
// line, the newline included, or as much of it as fits.
//
// A keyboard has no end of input, and programs wait for one ("until read
// returns 0"). So, as Ctrl-Z does on DOS, a line that holds only the X16's
// left-arrow key (top left; '_' in ASCII) ends the input for good.
static char line[82]; // the editor's longest line is 80 characters
static unsigned char line_length, line_at;
static char input_ended;

// ---- input for tests, from a cartridge -----------------------------------------
//
// The emulator can't type into the keyboard from outside, so cx16/run.sh puts
// the text a test reads into a cartridge image (-cartbin), which the emulator
// maps from ROM bank 32 on: "ZIN1", the length in two bytes, the text. In the
// emulator, and only there, a read takes its bytes from there when that is
// present, and the keyboard is left alone. The bank is switched with
// interrupts off: their handler's vector is in the ROM bank that is switched in.
static unsigned char cart_state; // 0: not looked yet, 1: input, 2: none
static unsigned cart_length, cart_at;

static unsigned char cart_byte(unsigned offset)
{
    volatile unsigned char *bank = (volatile unsigned char *)0x0001;
    unsigned char saved = *bank, value;
    __asm__ volatile("sei" ::: "memory");
    *bank = 32;
    value = *(volatile unsigned char *)(0xC000u + offset);
    *bank = saved;
    __asm__ volatile("cli" ::: "memory");
    return value;
}

static char cart_input(void)
{
    if (cart_state == 0) {
        cart_state = 2;
        if (in_emulator && cart_byte(0) == 'Z' && cart_byte(1) == 'I' && cart_byte(2) == 'N' && cart_byte(3) == '1') {
            cart_length = cart_byte(4) | (unsigned)cart_byte(5) << 8;
            cart_state = 1;
        }
    }
    return cart_state == 1;
}

// The next byte of the test's input, or -1 at its end.
static int cart_getc(void)
{
    return cart_at < cart_length ? cart_byte(6 + cart_at++) : -1;
}

// ---- keys one at a time, for Console.ReadKey (lib/InKeys.cs) -----------------
//
// The POSIX calls ReadKey and KeyAvailable make. A "termios" is one byte, 1
// for raw; tcsetattr remembers it, and in raw mode cs_read returns the next
// key press, from the KERNAL's keyboard buffer (GETIN), as a Unix terminal
// would send it: letters, digits and signs in ASCII, RETURN as '\r', DEL as
// backspace, RUN/STOP as Escape, and the cursor and function keys as escape
// sequences (ESC [ A for cursor up, ESC O P for F1).

struct pollfd {
    i32 fd;
    short events, revents;
};

static char keys_raw;

i32 cs_isatty(i32 fd) { return fd == 0; }

i32 cs_tcgetattr(i32 fd, unsigned char *termios)
{
    if (fd != 0)
        return -1;
    termios[0] = 0;
    return 0;
}

void cs_cfmakeraw(unsigned char *termios) { termios[0] = 1; }

i32 cs_tcsetattr(i32 fd, i32 when, const unsigned char *termios)
{
    (void)when;
    if (fd != 0)
        return -1;
    keys_raw = (char)termios[0];
    return 0;
}

// A key from GETIN (PETSCII) as a terminal's bytes, or 0 bytes for one that
// has no meaning here (colors, CLR, the graphics signs).
static unsigned char keys_bytes(unsigned char key, char *out)
{
    static const char *const sequences[] = {
        "\x1b[B", "\x1b[A", "\x1b[C", "\x1b[D", "\x1b[H", "\x1b[2~",
        "\x1bOP", "\x1bOR", "\x1b[15~", "\x1b[18~", "\x1bOQ", "\x1bOS", "\x1b[17~", "\x1b[19~",
    };
    static const unsigned char codes[] = { 17, 145, 29, 157, 19, 148, 133, 134, 135, 136, 137, 138, 139, 140 };
    for (unsigned char i = 0; i < sizeof codes; i++) {
        if (codes[i] == key) {
            const char *sequence = sequences[i];
            unsigned char n = 0;
            while (sequence[n]) {
                out[n] = sequence[n];
                n++;
            }
            return n;
        }
    }
    char c;
    if (key == 13)
        c = '\r';
    else if (key == 20)
        c = 8; // DEL: backspace
    else if (key == 3)
        c = 0x1B; // RUN/STOP: Escape
    else if (key >= 0x41 && key <= 0x5A)
        c = (char)(key + 0x20); // unshifted letters are lower case here
    else if (key >= 0xC1 && key <= 0xDA)
        c = (char)(key - 0x80); // shifted ones upper case
    else if (key >= 0x20 && key <= 0x3F)
        c = (char)key;
    else if (key == 0x5F)
        c = '_'; // the left-arrow key
    else
        return 0;
    out[0] = c;
    return 1;
}

static i32 keys_read(char *buffer, u32 count)
{
    if (cart_input()) { // the bytes as they are, to the end
        u32 n = 0;
        while (n < count && cart_at < cart_length)
            buffer[n++] = (char)cart_getc();
        return (i32)n;
    }
    for (;;) {
        unsigned char key = cbm_k_getin();
        if (key == 0)
            continue;
        char bytes[8];
        unsigned char n = keys_bytes(key, bytes);
        if (n == 0)
            continue;
        if (n > count)
            n = (unsigned char)count;
        memcpy(buffer, bytes, n);
        return n;
    }
}

// Only standard input is asked about: whether the keyboard buffer has a key.
i32 cs_poll(struct pollfd *fds, u32 count, i32 timeout)
{
    i32 ready = 0;
    (void)timeout;
    for (u32 i = 0; i < count; i++) {
        fds[i].revents = 0;
        if (fds[i].fd == 0 && (fds[i].events & 1)
            && (cart_input() ? cart_at < cart_length : cx16_k_kbdbuf_peek(0) >= 0)) {
            fds[i].revents = 1;
            ready++;
        }
    }
    return ready;
}

i32 cs_read(i32 file, char *buffer, u32 count)
{
    unsigned char available;
    (void)file;
    if (keys_raw)
        return keys_read(buffer, count);
    if (line_at == line_length) {
        if (input_ended)
            return 0;
        line_length = line_at = 0;
        for (;;) {
            int character = cart_input() ? cart_getc() : getchar();
            if (character < 0)
                break;
            if (line_length < sizeof line)
                line[line_length++] = (char)character;
            if (character == '\n')
                break;
        }
        if (line_length == 0 || (line_length == 2 && line[0] == '_' && line[1] == '\n')) {
            input_ended = 1;
            line_length = 0;
            return 0;
        }
    }
    available = line_length - line_at;
    if (count < available)
        available = (unsigned char)count;
    memcpy(buffer, line + line_at, available);
    line_at += available;
    return available;
}

// ---- the clock --------------------------------------------------------------------

// The KERNAL counts sixtieths of a second since the machine was switched on
// (RDTIM, from the vertical blank interrupt), and the real-time clock keeps the
// date and the time of day, to the second (it keeps what was set, usually the
// local time: no time zone is known). Of clock_gettime's two clocks:
//
//   0, the wall clock: the real-time clock, read once and then advanced by the
//     jiffies, so that it has sixtieths of a second and costs no more reads.
//   1, the monotonic clock: the jiffies since power-on, plus an arbitrary start
//     (a monotonic clock's origin is not defined) taken from the hardware's
//     random bits, which makes Random.FromClock() differ from run to run even
//     when the real-time clock isn't set.
// In the headless emulator no frames pass, and the clock stands still: what a program
// sleeps there is added here, so that sleepers wake and timers fire.
static u32 slept;

static u32 jiffies(void) { return cx16_k_rdtim() + slept; }

static char wall_known;                 // the real-time clock has been read
static i64 wall_seconds;                // Unix time then
static u32 wall_jiffies;                // and the jiffies then
static char origin_known;
static i64 origin_ns;                   // the monotonic clock's start, in nanoseconds

// Seconds since 1970-01-01 of a date (the proleptic Gregorian calendar's days from the
// civil date: Howard Hinnant's algorithm), and a time of day.
static i64 unix_seconds(int year, int month, int day, int hour, int minute, int second)
{
    long y = year - (month <= 2), era = (y >= 0 ? y : y - 399) / 400;
    long yoe = y - era * 400, doy = (153L * (month > 2 ? month - 3 : month + 9) + 2) / 5 + day - 1;
    long doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
    i64 days = (i64)era * 146097 + doe - 719468;
    return days * 86400 + (i64)hour * 3600 + minute * 60 + second;
}

static void read_wall_clock(void)
{
    cx16_date_time_t now;
    cx16_k_clock_get_date_time(&now);
    wall_seconds = unix_seconds(1900 + now.year, now.mon, now.day, now.hour, now.min, now.sec);
    wall_jiffies = jiffies();
    wall_known = 1;
}

// getentropy for Guid.NewGuid and lib/CryptoRandom.cs: a Commander X16 has nothing a key
// could come from, so it always fails, and they throw CryptographicException
// rather than hand out bytes that only look random (as on DOS).
i32 cs_getentropy(void *buffer, u32 length) { (void)buffer; (void)length; return -1; }

i32 cs_clock_gettime(i32 clock, i64 *timespec)
{
    // The wall clock is read before the jiffies are looked at: reading it takes a while, and
    // a jiffy that passes meanwhile would make the time since then -1, which without a sign
    // is 828 days. Jiffies below those of the reading (a count that has started again) mean
    // another reading.
    if (clock == 0 && (!wall_known || jiffies() < wall_jiffies))
        read_wall_clock();
    u32 ticks = jiffies();
    if (clock == 0) {
        u32 since = ticks - wall_jiffies;
        timespec[0] = wall_seconds + since / 60;
        timespec[1] = (i64)(since % 60) * 16666667;
    } else {
        if (!origin_known) {
            origin_ns = (i64)cx16_k_entropy_get() * 61;     // up to a second
            origin_known = 1;
        }
        i64 ns = (i64)ticks * 16666667 + origin_ns;
        timespec[0] = ns / 1000000000;
        timespec[1] = ns % 1000000000;
    }
    return 0;
}

// ---- the rest of what zerocore and lib/ import -------------------------------------

// One thread: thread-local keys are plain slots.
#define KEYS 4
static void *key_values[KEYS];
static unsigned char key_count;

i32 cs_pthread_key_create(u32 *key, void *destructor)
{
    (void)destructor;
    if (key_count == KEYS)
        return 11; // EAGAIN
    *key = key_count++;
    return 0;
}

void *cs_pthread_getspecific(u32 key) { return key < key_count ? key_values[key] : 0; }

i32 cs_pthread_setspecific(u32 key, void *value)
{
    if (key >= key_count)
        return 22; // EINVAL
    key_values[key] = value;
    return 0;
}

char *cs_getenv(const char *name) { (void)name; return 0; } // no environment
i32 cs_sched_yield(void) { return 0; }                      // no other thread to yield to
i32 cs_get_nprocs(void) { return 1; }

// ---- integer division and multiplication ---------------------------------------------
//
// As in c64/runtime.c, from which this section is copied: change both. The
// differences are the two loops marked "two pairs": the X16's imaginary
// registers have a gap between __rc9 ($09) and __rc10 ($18), so an index
// mustn't run across it. tests/cx16-math.sh checks the section. The cycle counts
// below are the C64's.
//
// The 6502 can't multiply or divide. For `/`, `%` and `*` it can't do with
// shifts, llvm-mos calls __udivsi3, __mulsi3 and the like from its library,
// written in C: dividing C#'s 32-bit numbers there costs 1,100-5,300 cycles
// of a frame's 19,700, multiplying 1,250-2,500, and printing a number
// (lib/Str.cs, Fmt.UInt: ulong % 10 and / 10) up to 16,000 a digit. The
// library keeps them in three pieces (twenty divisions from 8 to 64 bits;
// the four that give quotient and remainder together; four
// multiplications), and replacing part of a piece means defining all of
// it, here.
//
// The 16-, 32- and 64-bit divisions and the 32-bit multiplication are in
// assembly: 2-5 times faster than the library's for the numbers programs
// use, 1.3-7 for multiplying. The rest are C around them, or the library's
// own method in C, as fast as before (on 8 bits it is hard to beat). The
// library is faster only where its divisor and dividend are within a bit
// or two of each other, by a few hundred cycles.
//
// Arguments and results follow llvm-mos's calling convention: the first
// number's bytes in A, X, __rc2, __rc3, the second's after them, low byte
// first; the result in the first's place. __rc2-__rc19, A, X and Y are the
// caller's to save.

typedef signed char i8;
typedef unsigned char u8;
typedef short i16;
typedef unsigned short u16;

// Unsigned division in assembly. Long division, a bit at a time: the
// dividend shifts left into the remainder, and wherever the divisor fits it
// is subtracted and a 1 shifts into the quotient (where the dividend's bit
// was). Two shortcuts first: a dividend below the divisor is the remainder,
// and the dividend's top bytes go into the remainder whole while it stays
// below the divisor (a zero byte always does). The remainder is then kept
// as wide as the divisor, in A when that is a byte (about 35 cycles a bit),
// with the carry as its extra top bit.
//
// zero_udivmod32: n in A, X, __rc2, __rc3 and d (not 0) in __rc4-__rc7;
// the quotient comes out in __rc8-__rc11, the remainder in __rc12-__rc15.
__asm__(
    "  .section .text.zero_udivmod32,\"ax\",@progbits\n"
    "zero_udivmod32:\n"
    "  sta __rc8\n"
    "  stx __rc9\n"
    "  lda __rc2\n"
    "  sta __rc10\n"
    "  lda __rc3\n"
    "  sta __rc11\n"
    "  lda __rc8\n"                   // n < d: the quotient is 0
    "  cmp __rc4\n"
    "  lda __rc9\n"
    "  sbc __rc5\n"
    "  lda __rc10\n"
    "  sbc __rc6\n"
    "  lda __rc11\n"
    "  sbc __rc7\n"
    "  bcs .Ldiv32\n"
    "  lda __rc8\n"
    "  sta __rc12\n"
    "  lda __rc9\n"
    "  sta __rc13\n"
    "  lda __rc10\n"
    "  sta __rc14\n"
    "  lda __rc11\n"
    "  sta __rc15\n"
    "  lda #0\n"
    "  sta __rc8\n"
    "  sta __rc9\n"
    "  sta __rc10\n"
    "  sta __rc11\n"
    "  rts\n"
    ".Ldiv32:\n"
    "  lda __rc10\n"                  // n under 65,536 (and so d): 16 bits
    "  ora __rc11\n"
    "  bne .Ldiv32_wide\n"
    "  sta __rc14\n"
    "  sta __rc15\n"
    "  jmp zero_udivmod16_from32\n"
    ".Ldiv32_wide:\n"
    "  lda #0\n"
    "  sta __rc12\n"
    "  sta __rc13\n"
    "  sta __rc14\n"
    "  sta __rc15\n"
    "  ldy #32\n"                     // bits left
    ".Ldiv32_zero:\n"                 // a zero top byte (n >= d: not all)
    "  lda __rc11\n"
    "  bne .Ldiv32_byte_in\n"
    "  lda __rc10\n"
    "  sta __rc11\n"
    "  lda __rc9\n"
    "  sta __rc10\n"
    "  lda __rc8\n"
    "  sta __rc9\n"
    "  lda #0\n"
    "  sta __rc8\n"
    "  tya\n"
    "  sec\n"
    "  sbc #8\n"
    "  tay\n"
    "  jmp .Ldiv32_zero\n"
    ".Ldiv32_byte_in:\n"              // remainder * 256 + top byte < d?
    "  lda __rc15\n"
    "  bne .Ldiv32_bits\n"
    "  lda __rc11\n"
    "  cmp __rc4\n"
    "  lda __rc12\n"
    "  sbc __rc5\n"
    "  lda __rc13\n"
    "  sbc __rc6\n"
    "  lda __rc14\n"
    "  sbc __rc7\n"
    "  bcs .Ldiv32_bits\n"
    "  lda __rc14\n"                  // yes: it's the remainder, 8 zero bits
    "  sta __rc15\n"                  // of the quotient (n >= d: not all 32)
    "  lda __rc13\n"
    "  sta __rc14\n"
    "  lda __rc12\n"
    "  sta __rc13\n"
    "  lda __rc11\n"
    "  sta __rc12\n"
    "  lda __rc10\n"
    "  sta __rc11\n"
    "  lda __rc9\n"
    "  sta __rc10\n"
    "  lda __rc8\n"
    "  sta __rc9\n"
    "  lda #0\n"
    "  sta __rc8\n"
    "  tya\n"
    "  sec\n"
    "  sbc #8\n"
    "  tay\n"
    "  jmp .Ldiv32_byte_in\n"
    ".Ldiv32_bits:\n"
    "  lda __rc6\n"
    "  ora __rc7\n"
    "  bne .Ldiv32_long\n"
    "  lda __rc5\n"
    "  bne .Ldiv32_short\n"
    "  lda __rc12\n"                  // a byte: the remainder in A
    ".Ldiv32_byte:\n"
    "  asl __rc8\n"
    "  rol __rc9\n"
    "  rol __rc10\n"
    "  rol __rc11\n"
    "  rol a\n"
    "  bcs .Ldiv32_byte_fits\n"       // a ninth bit: more than d for sure
    "  cmp __rc4\n"
    "  bcc .Ldiv32_byte_next\n"
    ".Ldiv32_byte_fits:\n"
    "  sbc __rc4\n"                   // the carry is set both ways here
    "  inc __rc8\n"
    ".Ldiv32_byte_next:\n"
    "  dey\n"
    "  bne .Ldiv32_byte\n"
    "  sta __rc12\n"
    "  rts\n"
    ".Ldiv32_short:\n"                // 16 bits
    "  asl __rc8\n"
    "  rol __rc9\n"
    "  rol __rc10\n"
    "  rol __rc11\n"
    "  rol __rc12\n"
    "  rol __rc13\n"
    "  bcs .Ldiv32_short_fits\n"
    "  lda __rc12\n"
    "  cmp __rc4\n"
    "  lda __rc13\n"
    "  sbc __rc5\n"
    "  bcc .Ldiv32_short_next\n"
    ".Ldiv32_short_fits:\n"
    "  lda __rc12\n"
    "  sbc __rc4\n"
    "  sta __rc12\n"
    "  lda __rc13\n"
    "  sbc __rc5\n"
    "  sta __rc13\n"
    "  inc __rc8\n"
    ".Ldiv32_short_next:\n"
    "  dey\n"
    "  bne .Ldiv32_short\n"
    "  rts\n"
    ".Ldiv32_long:\n"                 // 32 bits
    "  asl __rc8\n"
    "  rol __rc9\n"
    "  rol __rc10\n"
    "  rol __rc11\n"
    "  rol __rc12\n"
    "  rol __rc13\n"
    "  rol __rc14\n"
    "  rol __rc15\n"
    "  bcs .Ldiv32_long_fits\n"
    "  lda __rc12\n"
    "  cmp __rc4\n"
    "  lda __rc13\n"
    "  sbc __rc5\n"
    "  lda __rc14\n"
    "  sbc __rc6\n"
    "  lda __rc15\n"
    "  sbc __rc7\n"
    "  bcc .Ldiv32_long_next\n"
    ".Ldiv32_long_fits:\n"
    "  lda __rc12\n"
    "  sbc __rc4\n"
    "  sta __rc12\n"
    "  lda __rc13\n"
    "  sbc __rc5\n"
    "  sta __rc13\n"
    "  lda __rc14\n"
    "  sbc __rc6\n"
    "  sta __rc14\n"
    "  lda __rc15\n"
    "  sbc __rc7\n"
    "  sta __rc15\n"
    "  inc __rc8\n"
    ".Ldiv32_long_next:\n"
    "  dey\n"
    "  bne .Ldiv32_long\n"
    "  rts\n"
    "  .section .text.__udivsi3,\"ax\",@progbits\n"
    "  .globl __udivsi3\n"
    "__udivsi3:\n"
    "  jsr zero_udivmod32\n"
    ".Ludivsi3_quotient:\n"
    "  lda __rc10\n"
    "  sta __rc2\n"
    "  lda __rc11\n"
    "  sta __rc3\n"
    "  lda __rc8\n"
    "  ldx __rc9\n"
    "  rts\n"
    "  .section .text.__umodsi3,\"ax\",@progbits\n"
    "  .globl __umodsi3\n"
    "__umodsi3:\n"
    "  jsr zero_udivmod32\n"
    "  lda __rc14\n"
    "  sta __rc2\n"
    "  lda __rc15\n"
    "  sta __rc3\n"
    "  lda __rc12\n"
    "  ldx __rc13\n"
    "  rts\n"
    "  .section .text.__udivmodsi4,\"ax\",@progbits\n"
    "  .globl __udivmodsi4\n"
    "__udivmodsi4:\n"                 // both: the remainder through a pointer,
    "  ldy __rc8\n"                   // in __rc8, __rc9
    "  sty __rc16\n"
    "  ldy __rc9\n"
    "  sty __rc17\n"
    "  jsr zero_udivmod32\n"
    "  ldy #0\n"
    "  lda __rc12\n"
    "  sta (__rc16),y\n"
    "  iny\n"
    "  lda __rc13\n"
    "  sta (__rc16),y\n"
    "  iny\n"
    "  lda __rc14\n"
    "  sta (__rc16),y\n"
    "  iny\n"
    "  lda __rc15\n"
    "  sta (__rc16),y\n"
    "  jmp .Ludivsi3_quotient\n"

    // zero_udivmod16, the same on 16 bits: n in A, X and d (not 0) in
    // __rc2, __rc3; the quotient comes out in __rc8, __rc9 and the
    // remainder in __rc12, __rc13. The 32-bit division comes here for a
    // dividend under 65,536. A dividend under 256, or whose top byte is
    // below d, takes 8 steps on a byte.
    "  .section .text.zero_udivmod16,\"ax\",@progbits\n"
    "zero_udivmod16:\n"
    "  ldy __rc2\n"
    "  sty __rc4\n"
    "  ldy __rc3\n"
    "  sty __rc5\n"
    "  sta __rc8\n"
    "  stx __rc9\n"
    "  cmp __rc4\n"                   // n < d: the quotient is 0
    "  txa\n"
    "  sbc __rc5\n"
    "  bcs zero_udivmod16_from32\n"
    "  lda __rc8\n"
    "  sta __rc12\n"
    "  stx __rc13\n"
    "  lda #0\n"
    "  sta __rc8\n"
    "  sta __rc9\n"
    "  rts\n"
    "zero_udivmod16_from32:\n"        // n >= d in __rc8, __rc9 and d in __rc4, __rc5
    "  lda #0\n"
    "  sta __rc13\n"
    "  ldy #8\n"
    "  ldx __rc9\n"
    "  bne .Ldiv16_two\n"
    ".Ldiv8:\n"                       // a byte left in __rc8, the remainder in A
    "  asl __rc8\n"
    "  rol a\n"
    "  bcs .Ldiv8_fits\n"
    "  cmp __rc4\n"
    "  bcc .Ldiv8_next\n"
    ".Ldiv8_fits:\n"
    "  sbc __rc4\n"
    "  inc __rc8\n"
    ".Ldiv8_next:\n"
    "  dey\n"
    "  bne .Ldiv8\n"
    "  sta __rc12\n"
    "  rts\n"
    ".Ldiv16_two:\n"
    "  lda __rc5\n"
    "  bne .Ldiv16_wide\n"
    "  cpx __rc4\n"                   // the top byte below d: it's the
    "  bcs .Ldiv16_bytes\n"           // remainder, and a byte is left
    "  txa\n"
    "  ldx #0\n"
    "  stx __rc9\n"
    "  beq .Ldiv8\n"
    ".Ldiv16_bytes:\n"                // 16 bits, the remainder in A
    "  lda #0\n"
    "  ldy #16\n"
    ".Ldiv16_byte:\n"
    "  asl __rc8\n"
    "  rol __rc9\n"
    "  rol a\n"
    "  bcs .Ldiv16_byte_fits\n"
    "  cmp __rc4\n"
    "  bcc .Ldiv16_byte_next\n"
    ".Ldiv16_byte_fits:\n"
    "  sbc __rc4\n"
    "  inc __rc8\n"
    ".Ldiv16_byte_next:\n"
    "  dey\n"
    "  bne .Ldiv16_byte\n"
    "  sta __rc12\n"
    "  rts\n"
    ".Ldiv16_wide:\n"                 // d above a byte: the top byte is the
    "  stx __rc12\n"                  // remainder, a byte is left
    "  lda #0\n"
    "  sta __rc9\n"
    ".Ldiv16_short:\n"
    "  asl __rc8\n"
    "  rol __rc12\n"
    "  rol __rc13\n"
    "  bcs .Ldiv16_short_fits\n"
    "  lda __rc12\n"
    "  cmp __rc4\n"
    "  lda __rc13\n"
    "  sbc __rc5\n"
    "  bcc .Ldiv16_short_next\n"
    ".Ldiv16_short_fits:\n"
    "  lda __rc12\n"
    "  sbc __rc4\n"
    "  sta __rc12\n"
    "  lda __rc13\n"
    "  sbc __rc5\n"
    "  sta __rc13\n"
    "  inc __rc8\n"
    ".Ldiv16_short_next:\n"
    "  dey\n"
    "  bne .Ldiv16_short\n"
    "  rts\n"
    "  .section .text.__udivhi3,\"ax\",@progbits\n"
    "  .globl __udivhi3\n"
    "__udivhi3:\n"
    "  jsr zero_udivmod16\n"
    "  lda __rc8\n"
    "  ldx __rc9\n"
    "  rts\n"
    "  .section .text.__umodhi3,\"ax\",@progbits\n"
    "  .globl __umodhi3\n"
    "__umodhi3:\n"
    "  jsr zero_udivmod16\n"
    "  lda __rc12\n"
    "  ldx __rc13\n"
    "  rts\n"
    "  .text\n");

u32 __udivsi3(u32 n, u32 d);
u32 __umodsi3(u32 n, u32 d);
u32 __udivmodsi4(u32 n, u32 d, u32 *rem);
u16 __udivhi3(u16 n, u16 d);
u16 __umodhi3(u16 n, u16 d);

// Unsigned division in C, the library's way: the divisor shifts left up to
// the dividend's top bit, and back down a bit at a time, subtracted
// wherever it fits.
#define ZERO_UDIV(T, udiv, umod)                                                \
    T udiv(T n, T d)                                                            \
    {                                                                           \
        if (d == 0 || d > n)                                                    \
            return 0;                                                           \
        u8 shift = zero_align_##T(n, &d);                                       \
        T q = 1;                                                                \
        n -= d;                                                                 \
        for (; shift != 0; shift--) {                                           \
            d >>= 1;                                                            \
            q <<= 1;                                                            \
            if (d <= n) {                                                       \
                n -= d;                                                         \
                q |= 1;                                                         \
            }                                                                   \
        }                                                                       \
        return q;                                                               \
    }                                                                           \
    T umod(T n, T d)                                                            \
    {                                                                           \
        if (d == 0 || d > n)                                                    \
            return n;                                                           \
        u8 shift = zero_align_##T(n, &d);                                       \
        n -= d;                                                                 \
        for (; shift != 0; shift--) {                                           \
            d >>= 1;                                                            \
            if (d <= n)                                                         \
                n -= d;                                                         \
        }                                                                       \
        return n;                                                               \
    }
// d, at most n, shifted left as far as it stays so; returns how far.
#define ZERO_ALIGN(T)                                                           \
    static inline u8 zero_align_##T(T n, T *dp)                                 \
    {                                                                           \
        T d = *dp;                                                              \
        u8 shift = 0;                                                           \
        while (!(d >> (sizeof(T) * 8 - 1)) && (T)(d << 1) <= n) {              \
            d <<= 1;                                                            \
            shift++;                                                            \
        }                                                                       \
        *dp = d;                                                                \
        return shift;                                                           \
    }
ZERO_ALIGN(u8)
ZERO_UDIV(u8, __udivqi3, __umodqi3)

// zero_udivmod64_short: n in A, X, __rc2-__rc7, d under 65,536 (not 0) in
// __rc8, __rc9 and a pointer for the remainder in __rc10, __rc11; the
// quotient comes back in n's place. The dividend shifts in __rc12-__rc19,
// the remainder in __rc2, __rc3.
u64 zero_udivmod64_short(u64 n, u16 d, u64 *rem);
__asm__(
    "  .section .text.zero_udivmod64_short,\"ax\",@progbits\n"
    "zero_udivmod64_short:\n"
    "  sta __rc12\n"
    "  stx __rc13\n"
    "  ldx #5\n"
    ".Ldiv64_copy:\n"
    "  lda __rc2,x\n"
    "  sta __rc14,x\n"
    "  dex\n"
    "  bpl .Ldiv64_copy\n"
    "  lda #0\n"
    "  sta __rc2\n"
    "  sta __rc3\n"
    "  ldy #64\n"
    ".Ldiv64_skip:\n"                 // the dividend's zero top bytes
    "  lda __rc19\n"
    "  bne .Ldiv64_bits\n"
    "  ldx #6\n"
    ".Ldiv64_move:\n"
    "  lda __rc12,x\n"
    "  sta __rc13,x\n"
    "  dex\n"
    "  bpl .Ldiv64_move\n"
    "  lda #0\n"
    "  sta __rc12\n"
    "  tya\n"
    "  sec\n"
    "  sbc #8\n"
    "  tay\n"
    "  bne .Ldiv64_skip\n"
    "  beq .Ldiv64_out\n"             // n was 0
    ".Ldiv64_bits:\n"
    "  lda __rc9\n"
    "  bne .Ldiv64_short\n"
    "  lda #0\n"                      // a byte: the remainder in A
    ".Ldiv64_byte:\n"
    "  asl __rc12\n"
    "  rol __rc13\n"
    "  rol __rc14\n"
    "  rol __rc15\n"
    "  rol __rc16\n"
    "  rol __rc17\n"
    "  rol __rc18\n"
    "  rol __rc19\n"
    "  rol a\n"
    "  bcs .Ldiv64_byte_fits\n"
    "  cmp __rc8\n"
    "  bcc .Ldiv64_byte_next\n"
    ".Ldiv64_byte_fits:\n"
    "  sbc __rc8\n"
    "  inc __rc12\n"
    ".Ldiv64_byte_next:\n"
    "  dey\n"
    "  bne .Ldiv64_byte\n"
    "  sta __rc2\n"
    "  beq .Ldiv64_out\n"             // Y is 0
    ".Ldiv64_short:\n"
    "  asl __rc12\n"
    "  rol __rc13\n"
    "  rol __rc14\n"
    "  rol __rc15\n"
    "  rol __rc16\n"
    "  rol __rc17\n"
    "  rol __rc18\n"
    "  rol __rc19\n"
    "  rol __rc2\n"
    "  rol __rc3\n"
    "  bcs .Ldiv64_short_fits\n"
    "  lda __rc2\n"
    "  cmp __rc8\n"
    "  lda __rc3\n"
    "  sbc __rc9\n"
    "  bcc .Ldiv64_short_next\n"
    ".Ldiv64_short_fits:\n"
    "  lda __rc2\n"
    "  sbc __rc8\n"
    "  sta __rc2\n"
    "  lda __rc3\n"
    "  sbc __rc9\n"
    "  sta __rc3\n"
    "  inc __rc12\n"
    ".Ldiv64_short_next:\n"
    "  dey\n"
    "  bne .Ldiv64_short\n"
    ".Ldiv64_out:\n"
    "  lda __rc10\n"                  // the remainder, if wanted
    "  ora __rc11\n"
    "  beq .Ldiv64_quotient\n"
    "  ldy #0\n"
    "  lda __rc2\n"
    "  sta (__rc10),y\n"
    "  iny\n"
    "  lda __rc3\n"
    "  sta (__rc10),y\n"
    "  lda #0\n"
    ".Ldiv64_rest:\n"
    "  iny\n"
    "  sta (__rc10),y\n"
    "  cpy #7\n"
    "  bne .Ldiv64_rest\n"
    ".Ldiv64_quotient:\n"
    "  ldx #5\n"
    ".Ldiv64_back:\n"
    "  lda __rc14,x\n"
    "  sta __rc2,x\n"
    "  dex\n"
    "  bpl .Ldiv64_back\n"
    "  lda __rc12\n"
    "  ldx __rc13\n"
    "  rts\n"
    "  .text\n");

// 64 bits (C#'s long and ulong, and the decimal and double formatting
// that works in them). zero_udivmod64: n in A, X, __rc2-__rc7 and d (not
// 0) in __rc8-__rc15; the quotient comes back in n's place and the
// remainder in zero_rem64. A dividend below the divisor is the remainder,
// one that fits in 32 bits goes to the 32-bit division, and a divisor
// under 65,536 to zero_udivmod64_short. Others (rare) go the library's
// way: the divisor shifts left up to the dividend's top bit, and back down
// a bit at a time, subtracted wherever it fits.
__asm__(
    "  .section .noinit.zero_rem64,\"aw\",@nobits\n"
    "  .globl zero_rem64\n"
    "zero_rem64:\n"
    "  .zero 8\n"
    "  .section .text.zero_udivmod64,\"ax\",@progbits\n"
    "zero_udivmod64:\n"
    "  sta __rc18\n"
    "  stx __rc19\n"
    "  cmp __rc8\n"                   // n < d: the quotient is 0
    "  txa\n"
    "  sbc __rc9\n"
    "  lda __rc2\n"
    "  sbc __rc10\n"
    "  lda __rc3\n"
    "  sbc __rc11\n"
    "  lda __rc4\n"
    "  sbc __rc12\n"
    "  lda __rc5\n"
    "  sbc __rc13\n"
    "  lda __rc6\n"
    "  sbc __rc14\n"
    "  lda __rc7\n"
    "  sbc __rc15\n"
    "  bcs .Ldiv64_ge\n"
    "  lda __rc18\n"                  // the remainder is n
    "  sta zero_rem64\n"
    "  lda __rc19\n"
    "  sta zero_rem64+1\n"
    "  ldx #5\n"
    ".Ldiv64_n:\n"
    "  lda __rc2,x\n"
    "  sta zero_rem64+2,x\n"
    "  lda #0\n"
    "  sta __rc2,x\n"
    "  dex\n"
    "  bpl .Ldiv64_n\n"
    "  tax\n"
    "  rts\n"
    ".Ldiv64_ge:\n"
    "  lda __rc4\n"                   // n in 32 bits (and so d)?
    "  ora __rc5\n"
    "  ora __rc6\n"
    "  ora __rc7\n"
    "  bne .Ldiv64_wide\n"
    "  ldx #1\n"                      // two pairs: __rc8-__rc11 aren't
    ".Ldiv64_d32:\n"                  // one block here
    "  lda __rc8,x\n"
    "  sta __rc4,x\n"
    "  lda __rc10,x\n"
    "  sta __rc6,x\n"
    "  dex\n"
    "  bpl .Ldiv64_d32\n"
    "  lda __rc18\n"
    "  ldx __rc19\n"
    "  jsr zero_udivmod32\n"
    "  ldx #3\n"
    ".Ldiv64_r32:\n"
    "  lda __rc12,x\n"
    "  sta zero_rem64,x\n"
    "  lda #0\n"
    "  sta zero_rem64+4,x\n"
    "  sta __rc4,x\n"
    "  dex\n"
    "  bpl .Ldiv64_r32\n"
    "  lda __rc10\n"
    "  sta __rc2\n"
    "  lda __rc11\n"
    "  sta __rc3\n"
    "  lda __rc8\n"
    "  ldx __rc9\n"
    "  rts\n"
    ".Ldiv64_wide:\n"
    "  lda __rc10\n"                  // d under 65,536?
    "  ora __rc11\n"
    "  ora __rc12\n"
    "  ora __rc13\n"
    "  ora __rc14\n"
    "  ora __rc15\n"
    "  bne .Ldiv64_long\n"
    "  lda #mos16lo(zero_rem64)\n"
    "  sta __rc10\n"
    "  lda #mos16hi(zero_rem64)\n"
    "  sta __rc11\n"
    "  lda __rc18\n"
    "  ldx __rc19\n"
    "  jmp zero_udivmod64_short\n"
    ".Ldiv64_long:\n"   // n in __rc18, __rc19, __rc2-__rc7; d shifts
    "  ldy #0\n"   // up to n's top bit, a byte then a bit at a time
    ".Ldiv64_long_bytes:\n"
    "  lda __rc15\n"
    "  bne .Ldiv64_long_bits\n"
    "  lda __rc19\n"
    "  cmp __rc8\n"
    "  lda __rc2\n"
    "  sbc __rc9\n"
    "  lda __rc3\n"
    "  sbc __rc10\n"
    "  lda __rc4\n"
    "  sbc __rc11\n"
    "  lda __rc5\n"
    "  sbc __rc12\n"
    "  lda __rc6\n"
    "  sbc __rc13\n"
    "  lda __rc7\n"
    "  sbc __rc14\n"
    "  bcc .Ldiv64_long_bits\n"
    "  lda __rc14\n"
    "  sta __rc15\n"
    "  lda __rc13\n"
    "  sta __rc14\n"
    "  lda __rc12\n"
    "  sta __rc13\n"
    "  lda __rc11\n"
    "  sta __rc12\n"
    "  lda __rc10\n"
    "  sta __rc11\n"
    "  lda __rc9\n"
    "  sta __rc10\n"
    "  lda __rc8\n"
    "  sta __rc9\n"
    "  lda #0\n"
    "  sta __rc8\n"
    "  tya\n"
    "  clc\n"
    "  adc #8\n"
    "  tay\n"
    "  jmp .Ldiv64_long_bytes\n"
    ".Ldiv64_long_bits:\n"
    "  lda __rc15\n"
    "  bmi .Ldiv64_long_aligned\n"
    "  asl __rc8\n"
    "  rol __rc9\n"
    "  rol __rc10\n"
    "  rol __rc11\n"
    "  rol __rc12\n"
    "  rol __rc13\n"
    "  rol __rc14\n"
    "  rol __rc15\n"
    "  lda __rc18\n"
    "  cmp __rc8\n"
    "  lda __rc19\n"
    "  sbc __rc9\n"
    "  lda __rc2\n"
    "  sbc __rc10\n"
    "  lda __rc3\n"
    "  sbc __rc11\n"
    "  lda __rc4\n"
    "  sbc __rc12\n"
    "  lda __rc5\n"
    "  sbc __rc13\n"
    "  lda __rc6\n"
    "  sbc __rc14\n"
    "  lda __rc7\n"
    "  sbc __rc15\n"
    "  bcc .Ldiv64_long_back\n"
    "  iny\n"
    "  jmp .Ldiv64_long_bits\n"
    ".Ldiv64_long_back:\n"
    "  lsr __rc15\n"
    "  ror __rc14\n"
    "  ror __rc13\n"
    "  ror __rc12\n"
    "  ror __rc11\n"
    "  ror __rc10\n"
    "  ror __rc9\n"
    "  ror __rc8\n"
    ".Ldiv64_long_aligned:\n"   // the quotient, in zero_rem64 for now: 1
    "  lda #1\n"
    "  sta zero_rem64\n"
    "  lda #0\n"
    "  ldx #6\n"
    ".Ldiv64_long_q:\n"
    "  sta zero_rem64+1,x\n"
    "  dex\n"
    "  bpl .Ldiv64_long_q\n"
    "  sec\n"
    "  lda __rc18\n"
    "  sbc __rc8\n"
    "  sta __rc18\n"
    "  lda __rc19\n"
    "  sbc __rc9\n"
    "  sta __rc19\n"
    "  lda __rc2\n"
    "  sbc __rc10\n"
    "  sta __rc2\n"
    "  lda __rc3\n"
    "  sbc __rc11\n"
    "  sta __rc3\n"
    "  lda __rc4\n"
    "  sbc __rc12\n"
    "  sta __rc4\n"
    "  lda __rc5\n"
    "  sbc __rc13\n"
    "  sta __rc5\n"
    "  lda __rc6\n"
    "  sbc __rc14\n"
    "  sta __rc6\n"
    "  lda __rc7\n"
    "  sbc __rc15\n"
    "  sta __rc7\n"
    ".Ldiv64_long_step:\n"   // back down a bit at a time
    "  tya\n"
    "  bne .Ldiv64_long_more\n"
    "  jmp .Ldiv64_long_done\n"
    ".Ldiv64_long_more:\n"
    "  dey\n"
    "  lsr __rc15\n"
    "  ror __rc14\n"
    "  ror __rc13\n"
    "  ror __rc12\n"
    "  ror __rc11\n"
    "  ror __rc10\n"
    "  ror __rc9\n"
    "  ror __rc8\n"
    "  asl zero_rem64\n"
    "  rol zero_rem64+1\n"
    "  rol zero_rem64+2\n"
    "  rol zero_rem64+3\n"
    "  rol zero_rem64+4\n"
    "  rol zero_rem64+5\n"
    "  rol zero_rem64+6\n"
    "  rol zero_rem64+7\n"
    "  lda __rc18\n"
    "  cmp __rc8\n"
    "  lda __rc19\n"
    "  sbc __rc9\n"
    "  lda __rc2\n"
    "  sbc __rc10\n"
    "  lda __rc3\n"
    "  sbc __rc11\n"
    "  lda __rc4\n"
    "  sbc __rc12\n"
    "  lda __rc5\n"
    "  sbc __rc13\n"
    "  lda __rc6\n"
    "  sbc __rc14\n"
    "  lda __rc7\n"
    "  sbc __rc15\n"
    "  bcs .Ldiv64_long_fits\n"
    "  jmp .Ldiv64_long_step\n"
    ".Ldiv64_long_fits:\n"
    "  lda __rc18\n"
    "  sbc __rc8\n"
    "  sta __rc18\n"
    "  lda __rc19\n"
    "  sbc __rc9\n"
    "  sta __rc19\n"
    "  lda __rc2\n"
    "  sbc __rc10\n"
    "  sta __rc2\n"
    "  lda __rc3\n"
    "  sbc __rc11\n"
    "  sta __rc3\n"
    "  lda __rc4\n"
    "  sbc __rc12\n"
    "  sta __rc4\n"
    "  lda __rc5\n"
    "  sbc __rc13\n"
    "  sta __rc5\n"
    "  lda __rc6\n"
    "  sbc __rc14\n"
    "  sta __rc6\n"
    "  lda __rc7\n"
    "  sbc __rc15\n"
    "  sta __rc7\n"
    "  inc zero_rem64\n"
    "  jmp .Ldiv64_long_step\n"
    ".Ldiv64_long_done:\n"   // what's left of n is the remainder: swap
    "  lda zero_rem64+2\n"
    "  ldx __rc2\n"
    "  stx zero_rem64+2\n"
    "  sta __rc2\n"
    "  lda zero_rem64+3\n"
    "  ldx __rc3\n"
    "  stx zero_rem64+3\n"
    "  sta __rc3\n"
    "  lda zero_rem64+4\n"
    "  ldx __rc4\n"
    "  stx zero_rem64+4\n"
    "  sta __rc4\n"
    "  lda zero_rem64+5\n"
    "  ldx __rc5\n"
    "  stx zero_rem64+5\n"
    "  sta __rc5\n"
    "  lda zero_rem64+6\n"
    "  ldx __rc6\n"
    "  stx zero_rem64+6\n"
    "  sta __rc6\n"
    "  lda zero_rem64+7\n"
    "  ldx __rc7\n"
    "  stx zero_rem64+7\n"
    "  sta __rc7\n"
    "  lda zero_rem64\n"
    "  ldx __rc18\n"
    "  stx zero_rem64\n"
    "  sta __rc18\n"
    "  lda zero_rem64+1\n"
    "  ldx __rc19\n"
    "  stx zero_rem64+1\n"
    "  sta __rc19\n"
    "  lda __rc18\n"
    "  ldx __rc19\n"
    "  rts\n"

    // The library's three, on top of it. __udivmoddi4's pointer comes on
    // the stack: the numbers fill the registers.
    "  .section .text.__udivdi3,\"ax\",@progbits\n"
    "  .globl __udivdi3\n"
    "__udivdi3:\n"
    "  jmp zero_udivmod64\n"
    "  .section .text.__umoddi3,\"ax\",@progbits\n"
    "  .globl __umoddi3\n"
    "__umoddi3:\n"
    "  jsr zero_udivmod64\n"
    "  ldx #5\n"
    ".Lumoddi3_copy:\n"
    "  lda zero_rem64+2,x\n"
    "  sta __rc2,x\n"
    "  dex\n"
    "  bpl .Lumoddi3_copy\n"
    "  lda zero_rem64\n"
    "  ldx zero_rem64+1\n"
    "  rts\n"
    "  .section .text.__udivmoddi4,\"ax\",@progbits\n"
    "  .globl __udivmoddi4\n"
    "__udivmoddi4:\n"
    "  jsr zero_udivmod64\n"
    "  sta __rc18\n"
    "  ldy #0\n"
    "  lda (__rc0),y\n"
    "  sta __rc16\n"
    "  iny\n"
    "  lda (__rc0),y\n"
    "  sta __rc17\n"
    "  ora __rc16\n"
    "  beq .Ludivmoddi4_done\n"
    "  ldy #7\n"
    ".Ludivmoddi4_copy:\n"
    "  lda zero_rem64,y\n"
    "  sta (__rc16),y\n"
    "  dey\n"
    "  bpl .Ludivmoddi4_copy\n"
    ".Ludivmoddi4_done:\n"
    "  lda __rc18\n"
    "  rts\n"
    "  .text\n");

u64 __udivdi3(u64 n, u64 d);
u64 __umoddi3(u64 n, u64 d);
u64 __udivmoddi4(u64 n, u64 d, u64 *rem);

// Signed: rounded towards zero, and the remainder has the dividend's sign,
// as in C and C#. The minimum value divided by -1 overflows to itself (C#
// throws before it gets here).
#define ZERO_DIVMOD(S, U, div, mod, udiv, umod)                                 \
    S div(S n, S d)                                                             \
    {                                                                           \
        U q = udiv(n < 0 ? (U)(0 - (U)n) : (U)n, d < 0 ? (U)(0 - (U)d) : (U)d);  \
        return (S)((n < 0) != (d < 0) ? (U)(0 - q) : q);                        \
    }                                                                           \
    S mod(S n, S d)                                                             \
    {                                                                           \
        U r = umod(n < 0 ? (U)(0 - (U)n) : (U)n, d < 0 ? (U)(0 - (U)d) : (U)d);  \
        return (S)(n < 0 ? (U)(0 - r) : r);                                     \
    }
ZERO_DIVMOD(i8, u8, __divqi3, __modqi3, __udivqi3, __umodqi3)
ZERO_DIVMOD(i16, u16, __divhi3, __modhi3, __udivhi3, __umodhi3)
ZERO_DIVMOD(i32, u32, __divsi3, __modsi3, __udivsi3, __umodsi3)
ZERO_DIVMOD(i64, u64, __divdi3, __moddi3, __udivdi3, __umoddi3)

// Both at once, the remainder through a pointer.
#define ZERO_SDIVMOD(S, U, divmod, udivmod)                                     \
    S divmod(S n, S d, S *rem)                                                  \
    {                                                                           \
        U r;                                                                    \
        U q = udivmod(n < 0 ? 0 - (U)n : (U)n, d < 0 ? 0 - (U)d : (U)d, &r);    \
        *rem = (S)(n < 0 ? 0 - r : r);                                          \
        return (S)((n < 0) != (d < 0) ? 0 - q : q);                             \
    }
ZERO_SDIVMOD(i32, u32, __divmodsi4, __udivmodsi4)
ZERO_SDIVMOD(i64, u64, __divmoddi4, __udivmoddi4)
u8 __udivmodqi4(u8 n, u8 d, u8 *rem) { *rem = __umodqi3(n, d); return __udivqi3(n, d); }
u16 __udivmodhi4(u16 n, u16 d, u16 *rem) { *rem = __umodhi3(n, d); return __udivhi3(n, d); }
i8 __divmodqi4(i8 n, i8 d, i8 *rem) { *rem = __modqi3(n, d); return __divqi3(n, d); }
i16 __divmodhi4(i16 n, i16 d, i16 *rem) { *rem = __modhi3(n, d); return __divhi3(n, d); }

// The low 32 bits of a * b (the same for signed and unsigned numbers), in
// assembly: a in A, X, __rc2, __rc3 and b in __rc4-__rc7. The factor with
// fewer bytes is the multiplier, taken from the bottom a byte at a time:
// for each 1 bit the multiplicand is added, and it shifts left a bit for
// the next. A byte ends with its last 1 bit, a zero byte costs a byte
// move, and the work ends with the multiplier's last nonzero byte.
__asm__(
    "  .section .text.__mulsi3,\"ax\",@progbits\n"
    "  .globl __mulsi3\n"
    "__mulsi3:\n"
    "  sta __rc8\n"                   // the multiplicand: __rc8-__rc11
    "  stx __rc9\n"
    "  lda __rc2\n"
    "  sta __rc10\n"
    "  lda __rc3\n"
    "  sta __rc11\n"
    "  lda __rc6\n"                   // b above 16 bits: a is shorter?
    "  ora __rc7\n"
    "  beq .Lmul_b_short\n"
    "  lda __rc10\n"
    "  ora __rc11\n"
    "  beq .Lmul_swap\n"
    "  bne .Lmul_start\n"
    ".Lmul_b_short:\n"                // b above 8 bits: is a a byte?
    "  lda __rc5\n"
    "  beq .Lmul_start\n"
    "  lda __rc9\n"
    "  ora __rc10\n"
    "  ora __rc11\n"
    "  bne .Lmul_start\n"
    ".Lmul_swap:\n"
    "  ldx #1\n"                      // two pairs: __rc8-__rc11 aren't
    ".Lmul_swap_byte:\n"              // one block here
    "  lda __rc4,x\n"
    "  ldy __rc8,x\n"
    "  sta __rc8,x\n"
    "  sty __rc4,x\n"
    "  lda __rc6,x\n"
    "  ldy __rc10,x\n"
    "  sta __rc10,x\n"
    "  sty __rc6,x\n"
    "  dex\n"
    "  bpl .Lmul_swap_byte\n"
    ".Lmul_start:\n"
    "  lda #0\n"                      // the product: __rc12-__rc15
    "  sta __rc12\n"
    "  sta __rc13\n"
    "  sta __rc14\n"
    "  sta __rc15\n"
    ".Lmul_byte:\n"
    "  lda __rc4\n"
    "  beq .Lmul_zero_byte\n"
    "  ldy #8\n"                      // shifts of the multiplicand left
    ".Lmul_bit:\n"
    "  lsr __rc4\n"
    "  bcc .Lmul_shift\n"
    "  clc\n"
    "  lda __rc12\n"
    "  adc __rc8\n"
    "  sta __rc12\n"
    "  lda __rc13\n"
    "  adc __rc9\n"
    "  sta __rc13\n"
    "  lda __rc14\n"
    "  adc __rc10\n"
    "  sta __rc14\n"
    "  lda __rc15\n"
    "  adc __rc11\n"
    "  sta __rc15\n"
    ".Lmul_shift:\n"
    "  asl __rc8\n"
    "  rol __rc9\n"
    "  rol __rc10\n"
    "  rol __rc11\n"
    "  dey\n"
    "  lda __rc4\n"
    "  bne .Lmul_bit\n"
    "  lda __rc5\n"                   // the byte's last 1 bit: more bytes?
    "  ora __rc6\n"
    "  ora __rc7\n"
    "  beq .Lmul_done\n"
    "  tya\n"
    "  beq .Lmul_next\n"
    ".Lmul_rest:\n"                   // the byte's remaining shifts
    "  asl __rc8\n"
    "  rol __rc9\n"
    "  rol __rc10\n"
    "  rol __rc11\n"
    "  dey\n"
    "  bne .Lmul_rest\n"
    "  beq .Lmul_next\n"
    ".Lmul_zero_byte:\n"
    "  lda __rc5\n"
    "  ora __rc6\n"
    "  ora __rc7\n"
    "  beq .Lmul_done\n"
    "  lda __rc10\n"                  // shift the multiplicand a byte
    "  sta __rc11\n"
    "  lda __rc9\n"
    "  sta __rc10\n"
    "  lda __rc8\n"
    "  sta __rc9\n"
    "  lda #0\n"
    "  sta __rc8\n"
    ".Lmul_next:\n"                   // and the multiplier the other way
    "  lda __rc5\n"
    "  sta __rc4\n"
    "  lda __rc6\n"
    "  sta __rc5\n"
    "  lda __rc7\n"
    "  sta __rc6\n"
    "  lda #0\n"
    "  sta __rc7\n"
    "  beq .Lmul_byte\n"
    ".Lmul_done:\n"
    "  lda __rc14\n"
    "  sta __rc2\n"
    "  lda __rc15\n"
    "  sta __rc3\n"
    "  lda __rc12\n"
    "  ldx __rc13\n"
    "  rts\n"
    "  .text\n");

// The other widths in C, the library's way: add a, shifting left, for each
// 1 bit of b, until b has none left.
#define ZERO_MUL(T, name)                                                       \
    T name(T a, T b)                                                            \
    {                                                                           \
        T p = 0;                                                                \
        while (b != 0) {                                                        \
            if (b & 1)                                                          \
                p += a;                                                         \
            a <<= 1;                                                            \
            b >>= 1;                                                            \
        }                                                                       \
        return p;                                                               \
    }
ZERO_MUL(u8, __mulqi3)
ZERO_MUL(u16, __mulhi3)
ZERO_MUL(u64, __muldi3)

// ---- end of integer division ----------------------------------------------------------

// ---- floating point ------------------------------------------------------------------
//
// The 6502 has none; llvm-mos computes float and double in software, slowly
// and at a few KB per program that uses them. Its C library has no math
// functions, so the ones compiled code calls by itself are here: rounding,
// remainder and square root. Sin, Pow, Log and the like (Math.*, MathF.*)
// are not: a program that uses them doesn't link (undefined symbol cs_pow).

// C#'s conversions to integers: NaN is 0, out of range is the nearest limit.
#define SATURATING(name, T, F, LOW, HIGH) \
    T name(F x) { if (x != x) return 0; if (x <= (F)(LOW)) return (LOW); if (x >= (F)(HIGH)) return (HIGH); return (T)x; }
SATURATING(zero_fptosi_sat_i32_f64, i32, double, (-2147483647L - 1), 2147483647L)
SATURATING(zero_fptosi_sat_i32_f32, i32, float, (-2147483647L - 1), 2147483647L)
SATURATING(zero_fptosi_sat_i64_f64, i64, double, (-9223372036854775807LL - 1), 9223372036854775807LL)
SATURATING(zero_fptosi_sat_i64_f32, i64, float, (-9223372036854775807LL - 1), 9223372036854775807LL)
SATURATING(zero_fptoui_sat_i32_f64, u32, double, 0UL, 4294967295UL)
SATURATING(zero_fptoui_sat_i32_f32, u32, float, 0UL, 4294967295UL)
SATURATING(zero_fptoui_sat_i64_f64, u64, double, 0ULL, 18446744073709551615ULL)
SATURATING(zero_fptoui_sat_i64_f32, u64, float, 0ULL, 18446744073709551615ULL)

double trunc(double x)
{
    union { double value; u64 bits; } u = { x };
    int exponent = (int)((u.bits >> 52) & 0x7FF) - 1023;
    if (exponent < 0)
        return x < 0 ? -0.0 : 0.0;
    if (exponent >= 52)
        return x; // no fraction bits left (or infinity, or NaN)
    u.bits &= ~((1ULL << (52 - exponent)) - 1);
    return u.value;
}

double floor(double x) { double whole = trunc(x); return whole > x ? whole - 1 : whole; }
double ceil(double x) { double whole = trunc(x); return whole < x ? whole + 1 : whole; }

// To the nearest whole number, halves to the even one.
double roundeven(double x)
{
    double below = floor(x), fraction = x - below;
    if (fraction < 0.5)
        return below;
    if (fraction > 0.5)
        return below + 1;
    return trunc(below / 2) * 2 == below ? below : below + 1;
}

double fabs(double x) { return x < 0 ? -x : x; }

// Exact while x / y fits in 53 bits, which covers the % of ordinary numbers.
double fmod(double x, double y) { return x - trunc(x / y) * y; }

// The square root, correctly rounded: the root of the 53-bit mantissa, found
// a bit at a time the way long division finds a quotient, to 54 bits (one
// more than fits, to round by).
double sqrt(double x)
{
    union { double value; u64 bits; } u = { x };
    int exponent = (int)((u.bits >> 52) & 0x7FF);
    u64 mantissa = u.bits & 0x000FFFFFFFFFFFFFULL, root = 0, rest = 0, result;
    if (x != x || x == 0 || u.bits == 0x7FF0000000000000ULL)
        return x; // NaN, either zero, infinity
    if (x < 0) {
        u.bits = 0x7FF8000000000000ULL; // NaN
        return u.value;
    }
    if (exponent == 0) { // a number too small for the usual form
        exponent = 1;
        while (!(mantissa & (1ULL << 52))) {
            mantissa <<= 1;
            exponent--;
        }
    } else {
        mantissa |= 1ULL << 52;
    }
    exponent -= 1023;
    if (exponent & 1) { // an even exponent halves exactly
        mantissa <<= 1;
        exponent--;
    }
    // The root of mantissa * 2^54, two bits of it per step from the top.
    for (int i = 0; i < 54; i++) {
        u64 trial = (root << 2) | 1;
        rest <<= 2;
        if (i <= 26)
            rest |= (mantissa >> (52 - 2 * i)) & 3;
        root <<= 1;
        if (rest >= trial) {
            rest -= trial;
            root |= 1;
        }
    }
    result = root >> 1;
    if ((root & 1) && (rest != 0 || (result & 1)))
        result++;
    u.bits = ((u64)(exponent / 2 + 1023) << 52) + (result - (1ULL << 52));
    return u.value;
}

// Rounding works on floats, as in c64/runtime.c: written as (float)trunc(x),
// the optimizer turns these into calls of themselves, and MathF.Floor,
// Ceiling, Truncate and Round never return. sqrtf is safe through double.
float truncf(float x)
{
    union { float value; u32 bits; } u = { x };
    int exponent = (int)((u.bits >> 23) & 0xFF) - 127;
    if (exponent < 0)
        return x < 0 ? -0.0f : 0.0f;
    if (exponent >= 23)
        return x; // no fraction bits left (or infinity, or NaN)
    u.bits &= ~((1UL << (23 - exponent)) - 1);
    return u.value;
}
float sqrtf(float x) { return (float)sqrt(x); }
float floorf(float x) { float whole = truncf(x); return whole > x ? whole - 1 : whole; }
float ceilf(float x) { float whole = truncf(x); return whole < x ? whole + 1 : whole; }
float roundevenf(float x)
{
    float below = floorf(x), fraction = x - below;
    if (fraction < 0.5f)
        return below;
    if (fraction > 0.5f)
        return below + 1;
    return truncf(below / 2) * 2 == below ? below : below + 1;
}
float fabsf(float x) { return x < 0 ? -x : x; }
float fmodf(float x, float y) { return (float)fmod(x, y); }

// ---- math, for lib/Math: sin, cos, exp, log, pow, ... -----------------------------------
//
// Only in a program that calls them (the build defines CX16_MATH): they are
// some 28 KB of soft floating point. cx16/test-math.c tests them on a computer.

#ifdef CX16_MATH
// math.c is compiled apart, to IR, by the build (X16Prepare in X16.cs), so that the
// big functions can be moved into banks; the rest is here.

// The imports of lib's Math that the runtime has under C's own names.
double cs_sqrt(double x) { return sqrt(x); }
double cs_fabs(double x) { return fabs(x); }
double cs_floor(double x) { return floor(x); }
double cs_ceil(double x) { return ceil(x); }
double cs_trunc(double x) { return trunc(x); }
double cs_rint(double x) { return roundeven(x); }
float cs_sqrtf(float x) { return sqrtf(x); }
float cs_fabsf(float x) { return fabsf(x); }
float cs_floorf(float x) { return floorf(x); }
float cs_ceilf(float x) { return ceilf(x); }
float cs_truncf(float x) { return truncf(x); }
float cs_rintf(float x) { return roundevenf(x); }
#endif

// ---- fibers (lib/Fibers.cs) ---------------------------------------------------------
//
// As on the C64 (c64/runtime.c), with the RAM bank as well: a fiber may switch away while
// a bank with code is in the window at $A000. A 6502 program has two stacks. llvm-mos keeps locals on a stack of its own
// in memory, whose pointer is __rc0/__rc1 in the zero page, and a fiber gets
// one of those like on any machine: its own memory. But JSR, RTS and the
// registers functions save go on the processor's stack, which is always page
// 1 ($0100-$01FF), 256 bytes for everyone. So a switch copies the part of
// page 1 in use (from the stack pointer S up to $01FF) onto the fiber's own
// stack, next to the registers a function must keep (__rc20 to __rc31), and
// copies the next fiber's part back. Interrupts are off while page 1 is
// being rewritten.
//
// The bank register is pushed onto page 1 before it is copied, and pulled after.
//
// The X16's imaginary registers aren't in a row: __rc20 to __rc29 are the KERNAL's r6 to
// r10 at $0E, __rc30 and __rc31 are at $24 (llvm-mos's cx16/imag-regs.ld).
//
// The frame a switch leaves, from the saved stack pointer up:
//   0   __rc20 to __rc31
//   12  n, the number of bytes of page 1 in use
//   13  those bytes, from S+1 to $01FF; the first two are where the switch
//       returns to
//
// A fiber's memory is [guard][pattern][shadow stack ->  <- stack][record]:
// managed code keeps its references on a shadow stack, which grows up from
// above the pattern Fibers.cs checks; the stack above grows down. Nothing
// stops either growing into the other.
//
// No memory protection, so no guard page: getpagesize reports the 6502's
// page, 256 bytes, which Fibers.cs reserves below each stack and takes for a
// small machine (stacks of 2 KB, at least 512 bytes). mprotect does nothing.
//
// ZeroFiberSwitch is assembly at the top level of this file, so the link-time
// optimizer can't look into it. That matters: llvm-mos gives a function that
// can't be running twice at once static memory for its locals instead of
// stack. To the optimizer, a function that might reach the switch might call
// back into any fiber's entry, so its locals stay on the stack, and two
// fibers waiting inside it each keep their own.

i32 cs_getpagesize(void) { return 256; }

i32 cs_mprotect(void *address, u32 length, i32 protection)
{
    (void)address; (void)length; (void)protection;
    return 0;
}

i32 cs_usleep(u32 microseconds)
{
    u32 start = jiffies(), wait = (microseconds + 16666) / 16667;
    unsigned spins = 0;
    while (jiffies() - start < wait) {
        if (in_emulator && ++spins == 3000) {           // no frames: see above
            slept += wait - (jiffies() - start);
            break;
        }
    }
    return 0;
}

void cs_ZeroFiberSwitch(void **save, void *resume);
void ZeroFiberStart(void);

// top: the stack's top; bottom: its lowest byte, where Fibers.cs's pattern
// (64 bytes) starts. Returns the stack pointer to give ZeroFiberSwitch, a
// frame whose page 1 holds only the return into ZeroFiberStart, with __rc20
// the entry, __rc22 its argument and __rc24 the shadow stack.
void *cs_ZeroFiberInit(char *top, char *bottom, void (*entry)(void *), void *argument)
{
    unsigned char *frame = (unsigned char *)top - 16;
    unsigned start = (unsigned)ZeroFiberStart - 1; // RTS adds 1
    memset(frame, 0, 16);
    *(void **)&frame[0] = (void *)entry;
    *(void **)&frame[2] = argument;
    *(void **)&frame[4] = bottom + 64;
    frame[12] = 3;
    frame[13] = RAM_BANK;
    frame[14] = (unsigned char)start;
    frame[15] = (unsigned char)(start >> 8);
    return frame;
}

__asm__(
    ".section .text.cs_ZeroFiberSwitch,\"ax\",@progbits\n"
    ".globl cs_ZeroFiberSwitch\n"
    "cs_ZeroFiberSwitch:\n"
    // __rc2/__rc3: where to store this stack's pointer; __rc4/__rc5: the
    // one to resume. __rc16 to __rc19 are free to use (the caller's).
    "    php\n"
    "    pla\n"
    "    sta __rc16\n"            // the flags, interrupts on or off
    "    sei\n"
    "    lda $00\n"
    "    pha\n"                  // the RAM bank, with page 1
    "    tsx\n"
    "    txa\n"
    "    eor #$ff\n"
    "    sta __rc18\n"            // n = $FF - S
    "    sec\n"                   // make room: 13 + n bytes
    "    lda __rc0\n"
    "    sbc #13\n"
    "    sta __rc0\n"
    "    bcs 1f\n"
    "    dec __rc1\n"
    "1:  sec\n"
    "    lda __rc0\n"
    "    sbc __rc18\n"
    "    sta __rc0\n"
    "    bcs 2f\n"
    "    dec __rc1\n"
    "2:  ldy #0\n"
    "3:  lda mos16(__rc20),y\n"
    "    sta (__rc0),y\n"
    "    iny\n"
    "    cpy #10\n"
    "    bne 3b\n"
    "    lda __rc30\n"
    "    sta (__rc0),y\n"
    "    iny\n"
    "    lda __rc31\n"
    "    sta (__rc0),y\n"
    "    iny\n"                  // Y = 12
    "    lda __rc18\n"
    "    sta (__rc0),y\n"
    "4:  cpx #$ff\n"              // page 1, from S+1 up
    "    beq 5f\n"
    "    inx\n"
    "    iny\n"
    "    lda $100,x\n"
    "    sta (__rc0),y\n"
    "    jmp 4b\n"
    "5:  ldy #0\n"                // *save = the stack pointer
    "    lda __rc0\n"
    "    sta (__rc2),y\n"
    "    iny\n"
    "    lda __rc1\n"
    "    sta (__rc2),y\n"
    "    lda __rc4\n"             // the other fiber's stack
    "    sta __rc0\n"
    "    lda __rc5\n"
    "    sta __rc1\n"
    "    ldy #0\n"
    "6:  lda (__rc0),y\n"
    "    sta mos16(__rc20),y\n"
    "    iny\n"
    "    cpy #10\n"
    "    bne 6b\n"
    "    lda (__rc0),y\n"
    "    sta __rc30\n"
    "    iny\n"
    "    lda (__rc0),y\n"
    "    sta __rc31\n"
    "    iny\n"
    "    lda (__rc0),y\n"
    "    sta __rc18\n"
    "    eor #$ff\n"
    "    tax\n"
    "    txs\n"                   // S = $FF - n
    "7:  cpx #$ff\n"
    "    beq 8f\n"
    "    inx\n"
    "    iny\n"
    "    lda (__rc0),y\n"
    "    sta $100,x\n"
    "    jmp 7b\n"
    "8:  clc\n"                   // drop the frame
    "    lda __rc0\n"
    "    adc #13\n"
    "    sta __rc0\n"
    "    bcc 9f\n"
    "    inc __rc1\n"
    "9:  clc\n"
    "    lda __rc0\n"
    "    adc __rc18\n"
    "    sta __rc0\n"
    "    bcc 10f\n"
    "    inc __rc1\n"
    "10: pla\n"
    "    sta $00\n"
    "    lda __rc16\n"
    "    pha\n"
    "    plp\n"
    "    rts\n"
    // Where a new fiber's first switch returns to: the entry is an ordinary
    // C# method, which takes its shadow stack as a hidden first argument, and
    // the argument after it. It never returns: it switches away for good.
    ".globl ZeroFiberStart\n"
    "ZeroFiberStart:\n"
    "    lda __rc24\n"
    "    sta __rc2\n"
    "    lda __rc25\n"
    "    sta __rc3\n"
    "    lda __rc22\n"
    "    sta __rc4\n"
    "    lda __rc23\n"
    "    sta __rc5\n"
    "    jmp (__rc20)\n");

// lib/FileSystem.cs asks which system this is: 11, the Commander X16.
i32 cs_ZeroSystem(void) { return 11; }
void *cs___errno_location(void) { return &file_errno; }
// FileStream buffers in C#: nothing to switch off or write out here.
i32 cs_setvbuf(i32 stream, void *buffer, i32 how, u32 size) { (void)stream; (void)buffer; (void)how; (void)size; return 0; }
i32 cs_fflush(i32 stream) { (void)stream; return 0; }

// ---- banked RAM, for lib/Banks.cs --------------------------------------------------
//
// The 8 KB window at $A000, and the register at $00 that says which bank is in
// it. Bank 0 is the KERNAL's, so lib/Banks.cs only asks for banks 1 and up.
// Each call switches the bank, moves its bytes and puts the old bank back,
// with interrupts off: a handler that runs in between must find the bank it
// left.

// The number of RAM banks, from the KERNAL's MEMTOP (called with carry set to
// read it, as on the C64; 0 stands for 256).
i32 cs_cx16_bank_count(void)
{
    static unsigned count;
    if (count == 0) {
        unsigned char banks;
        __asm__ volatile("sec\n\tjsr $FF99" : "=a"(banks) : : "x", "y", "c", "memory");
        count = banks == 0 ? 256 : banks;
    }
    return (i32)count - CODE_BANKS;     // the code's banks are not the program's
}

#define WITH_BANK(bank, body) do { \
    unsigned char saved = RAM_BANK; \
    __asm__ volatile("sei" ::: "memory"); \
    RAM_BANK = (unsigned char)((bank) + CODE_BANKS); \
    body; \
    RAM_BANK = saved; \
    __asm__ volatile("cli" ::: "memory"); \
} while (0)

FIXED_RAM void cs_cx16_bank_read(i32 bank, i32 offset, void *destination, i32 count)
{
    WITH_BANK(bank, memcpy(destination, (const void *)(0xA000u + (unsigned)offset), (size_t)count));
}

FIXED_RAM void cs_cx16_bank_write(i32 bank, i32 offset, const void *source, i32 count)
{
    WITH_BANK(bank, memcpy((void *)(0xA000u + (unsigned)offset), source, (size_t)count));
}

FIXED_RAM void cs_cx16_bank_fill(i32 bank, i32 offset, i32 value, i32 count)
{
    WITH_BANK(bank, memset((void *)(0xA000u + (unsigned)offset), (int)value, (size_t)count));
}
