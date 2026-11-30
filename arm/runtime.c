// The native half of zerocore on Cortex-M microcontrollers (bare metal).
//
// The C# code is NativeAOT-LLVM's WebAssembly bitcode, compiled by clang for
// a Cortex-M, as for DOS (dos/runtime.c): 32-bit little-endian on both sides,
// so the bitcode needs no rewriting. Managed code passes its "shadow stack"
// as a hidden first argument and expects the same few native functions as on
// WebAssembly (wasm/runtime.c).
//
// The C library is Arm Toolchain for Embedded's picolibc: its startup code
// copies .data from flash, clears .bss, calls main and passes main's result
// to exit. This file is what every Cortex-M program has. The rest depends on
// where it runs, and is linked in from one of:
//
//   arm/semihost.c  in QEMU (or with a debugger attached): input, output,
//                   files, the clock and the exit code go to the host
//   arm/rp2350.c    on a real Raspberry Pi Pico 2: its clocks, a UART
//                   console and a timer
//
// Each defines zero_start, which main calls first.

#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#include <unistd.h>

// picolibc has no roundeven. rint rounds the same way: to nearest, ties to
// even, the mode a program starts in and never leaves.
double roundeven(double x) { return __builtin_rint(x); }
float roundevenf(float x) { return __builtin_rintf(x); }

static void fatal(const char *message)
{
    write(2, message, strlen(message));
    abort();
}

// ---- the terminal ---------------------------------------------------------------
//
// Console.ReadKey and KeyAvailable (lib/InKeys.cs) ask for raw mode with
// these. A board's standard input is a semihosting file or console, not a
// terminal, so ReadKey reads the next character of it. Weak, in case the C
// library has some of them.

struct pollfd {
    int fd;
    short events, revents;
};

__attribute__((weak)) int isatty(int fd)
{
    (void)fd;
    return 0;
}

__attribute__((weak)) int tcgetattr(int fd, void *termios)
{
    (void)fd;
    (void)termios;
    return -1;
}

__attribute__((weak)) int tcsetattr(int fd, int when, const void *termios)
{
    (void)fd;
    (void)when;
    (void)termios;
    return -1;
}

__attribute__((weak)) void cfmakeraw(void *termios) { (void)termios; }

// Standard input can always be read: there is a next character, or the end.
__attribute__((weak)) int poll(struct pollfd *fds, unsigned long count, int timeout)
{
    (void)timeout;
    for (unsigned long i = 0; i < count; i++)
        fds[i].revents = fds[i].events & 1;
    return (int)count;
}

// ---- threads: there are none (see dos/runtime.c) --------------------------------

#define MAX_KEYS 8
static void *key_values[MAX_KEYS];
static unsigned key_count;

int pthread_create(void *thread, void *attributes, void *(*start)(void *), void *argument)
{
    (void)thread; (void)attributes; (void)start; (void)argument;
    return 38; // ENOSYS
}

// No pipes (lib/FileAsync.cs then reads and writes files without its I/O
// thread, blocking, as there are no threads either).
int pipe(int fds[2])
{
    (void)fds;
    return -1;
}

int sched_yield(void) { return 0; }

int pthread_join(void *thread, void **result)
{
    (void)thread; (void)result;
    return 3; // ESRCH
}

int pthread_key_create(unsigned *key, void (*destructor)(void *))
{
    (void)destructor;
    if (key_count == MAX_KEYS)
        return 11; // EAGAIN
    *key = key_count++;
    return 0;
}

void *pthread_getspecific(unsigned key) { return key < key_count ? key_values[key] : 0; }

int pthread_setspecific(unsigned key, void *value)
{
    if (key >= key_count)
        return 22; // EINVAL
    key_values[key] = value;
    return 0;
}

int get_nprocs(void) { return 1; }

// ---- random bytes: none to give (lib/CryptoRandom.cs throws) -------------------

int getentropy(void *buffer, size_t length) { (void)buffer; (void)length; return -1; }

// ZeroRootCertificate, for lib/CryptoX509Chain.cs: the system's trusted root
// certificates one at a time. Only Windows keeps them where this can ask
// (win/runtime.c); elsewhere there are none here, and X509Chain reads a PEM
// bundle instead.
const void *ZeroRootCertificate(const void *previous, const unsigned char **data, int *length)
{
    (void)previous; (void)data; (void)length;
    return 0;
}

// Directories, for lib/Directory.cs: there are none to list here, so opendir
// finds nothing. (X509Chain's search for the system's root certificates looks
// for Android's directory of them and links these in.)
void *opendir(const char *path) { (void)path; return 0; }
void *readdir64(void *dir) { (void)dir; return 0; }
int closedir(void *dir) { (void)dir; return -1; }

// ---- flash is read-only ----------------------------------------------------------
//
// String literals stay in flash (zero-bitcode wasm2arm puts them in .rodata).
// Nothing may write to them, and on a real chip a write to flash is lost or
// faults. In QEMU the "flash" is RAM, though, so a write would go unnoticed.
// The memory protection unit makes it fault in both places: one region, the
// whole of flash, read-only; everything else keeps its default rights.

extern char __boot_flash[], __flash[], __flash_size[];

#define MPU_TYPE (*(volatile uint32_t *)0xE000ED90)
#define MPU_CTRL (*(volatile uint32_t *)0xE000ED94)
#define MPU_RNR (*(volatile uint32_t *)0xE000ED98)
#define MPU_RBAR (*(volatile uint32_t *)0xE000ED9C)
#define MPU_CTRL_ENABLE 1u
#define MPU_CTRL_PRIVDEFENA 4u // the default memory map where no region is

static void protect_flash(void)
{
    uint32_t start = (uint32_t)__boot_flash;
    uint32_t end = (uint32_t)__flash + (uint32_t)__flash_size; // just past it
    if (((MPU_TYPE >> 8) & 0xFF) == 0)
        return; // no MPU
    MPU_CTRL = 0;
    MPU_RNR = 0;
#if defined(__ARM_ARCH_8M_MAIN__) || defined(__ARM_ARCH_8_1M_MAIN__)
    // ARMv8-M (Cortex-M33): a region is a start and a last address, 32 bytes apart.
    // Attribute 0: normal memory, write-through, as flash is.
    *(volatile uint32_t *)0xE000EDC0 = 0xAA;                  // MPU_MAIR0
    MPU_RBAR = (start & ~31u) | (3u << 1);                      // AP = read-only
    *(volatile uint32_t *)0xE000EDA0 = ((end - 1) & ~31u) | 1u; // MPU_RLAR: attribute 0, enabled
#else
    // ARMv7-M (Cortex-M4): a region is a power of two in size, aligned to it.
    uint32_t log2 = 5;
    while (log2 < 32 && (1u << log2) < end - start)
        log2++;
    if (start & ((1u << log2) - 1))
        return;
    MPU_RBAR = start;
    // AP = 110: read-only; C: write-through; SIZE = log2 - 1; enabled.
    *(volatile uint32_t *)0xE000EDA0 = (6u << 24) | (1u << 17) | ((log2 - 1) << 1) | 1u; // MPU_RASR
#endif
    MPU_CTRL = MPU_CTRL_ENABLE | MPU_CTRL_PRIVDEFENA;
    __asm__ volatile("dsb\n\tisb" ::: "memory");
}

// ---- the hardware, for lib/Board.cs ---------------------------------------------
//
// C# reaches the chip's registers through these, not through its own pointer
// reads and writes: the compiler may combine, reorder or hoist those out of a
// loop (on the C64 a polling loop stopped reading), and here each access is
// exactly one load or store, where it's written.

uint32_t ZeroRegisterRead32(uintptr_t address) { return *(volatile uint32_t *)address; }
void ZeroRegisterWrite32(uintptr_t address, uint32_t value) { *(volatile uint32_t *)address = value; }

// Volatile.Read and Write (zerocore/System/Threading.cs): an atomic load
// that orders later accesses after it (acquire), an atomic store that orders
// earlier ones before it (release). zero-bitcode's arm-ir puts that load or
// store in place of each call, as it does Board's above, so these are only
// called by code it hasn't rewritten.
uint32_t ZeroVolatileRead8(const void *location) { return __atomic_load_n((const volatile uint8_t *)location, __ATOMIC_ACQUIRE); }
uint32_t ZeroVolatileRead16(const void *location) { return __atomic_load_n((const volatile uint16_t *)location, __ATOMIC_ACQUIRE); }
uint32_t ZeroVolatileRead32(const void *location) { return __atomic_load_n((const volatile uint32_t *)location, __ATOMIC_ACQUIRE); }
void ZeroVolatileWrite8(void *location, uint32_t value) { __atomic_store_n((volatile uint8_t *)location, (uint8_t)value, __ATOMIC_RELEASE); }
void ZeroVolatileWrite16(void *location, uint32_t value) { __atomic_store_n((volatile uint16_t *)location, (uint16_t)value, __ATOMIC_RELEASE); }
void ZeroVolatileWrite32(void *location, uint32_t value) { __atomic_store_n((volatile uint32_t *)location, value, __ATOMIC_RELEASE); }

// Interlocked.MemoryBarrier: a full barrier (arm-ir puts a fence in place of
// the call).
void ZeroMemoryBarrier(void) { __atomic_thread_fence(__ATOMIC_SEQ_CST); }

// 64 bits: no Cortex-M has a 64-bit atomic load, store or exclusive pair,
// so these hold interrupts off around a plain operation, with a barrier on
// each side (they are full fences, as Interlocked's are in .NET), and take a
// lock the other core would take too (the RP2350's second core: exclusive
// loads and stores work between its cores, as the pico-sdk's software
// spinlocks rely on). On one core it is never held by anyone else.
static uint32_t atomic64_lock;

static uint32_t interrupts_off(void)
{
    uint32_t primask;
    __asm__ volatile("mrs %0, primask\n\tcpsid i\n\tdmb" : "=r"(primask) :: "memory");
    while (__atomic_exchange_n(&atomic64_lock, 1u, __ATOMIC_ACQUIRE))
        ;
    return primask;
}

static void interrupts_restore(uint32_t primask)
{
    __atomic_store_n(&atomic64_lock, 0u, __ATOMIC_RELEASE);
    __asm__ volatile("dmb\n\tmsr primask, %0" :: "r"(primask) : "memory");
}

// Hardware.CriticalSection (lib/CriticalSection.cs): interrupts off on this
// core, returning how they were, and back. Its lock between the cores is
// its own.
uint32_t zero_irq_save(void)
{
    uint32_t primask;
    __asm__ volatile("mrs %0, primask\n\tcpsid i" : "=r"(primask) :: "memory");
    return primask;
}

void zero_irq_restore(uint32_t primask)
{
    __asm__ volatile("msr primask, %0" :: "r"(primask) : "memory");
}

uint64_t ZeroVolatileRead64(const void *location)
{
    uint32_t saved = interrupts_off();
    uint64_t value = *(const volatile uint64_t *)location;
    interrupts_restore(saved);
    return value;
}

void ZeroVolatileWrite64(void *location, uint64_t value)
{
    uint32_t saved = interrupts_off();
    *(volatile uint64_t *)location = value;
    interrupts_restore(saved);
}

uint64_t ZeroAtomicCompareExchange64(uint64_t *location, uint64_t value, uint64_t comparand)
{
    uint32_t saved = interrupts_off();
    uint64_t original = *(volatile uint64_t *)location;
    if (original == comparand)
        *(volatile uint64_t *)location = value;
    interrupts_restore(saved);
    return original;
}

uint64_t ZeroAtomicExchange64(uint64_t *location, uint64_t value)
{
    uint32_t saved = interrupts_off();
    uint64_t original = *(volatile uint64_t *)location;
    *(volatile uint64_t *)location = value;
    interrupts_restore(saved);
    return original;
}

uint64_t ZeroAtomicAdd64(uint64_t *location, uint64_t value)
{
    uint32_t saved = interrupts_off();
    uint64_t original = *(volatile uint64_t *)location;
    *(volatile uint64_t *)location = original + value;
    interrupts_restore(saved);
    return original;
}

// Interlocked's 32-bit operations (zerocore/System/Threading.cs), each
// returning what the variable held (Interlocked.Add adds the value again to
// return the new one): an exclusive load and store, retried if an interrupt
// came in between, between full barriers. arm-ir replaces calls to these too.
uint32_t ZeroAtomicCompareExchange32(uint32_t *location, uint32_t value, uint32_t comparand)
{
    __atomic_compare_exchange_n(location, &comparand, value, 0, __ATOMIC_SEQ_CST, __ATOMIC_SEQ_CST);
    return comparand;
}
uint32_t ZeroAtomicExchange32(uint32_t *location, uint32_t value)
{
    return __atomic_exchange_n(location, value, __ATOMIC_SEQ_CST);
}
uint32_t ZeroAtomicAdd32(uint32_t *location, uint32_t value)
{
    return __atomic_fetch_add(location, value, __ATOMIC_SEQ_CST);
}

void zero_wait_for_interrupt(void) { __asm__ volatile("wfi" ::: "memory"); }

// SysTick, the timer every Cortex-M has: an interrupt hz times a second,
// counted from the processor's clock (zero_cpu_hz, in semihost.c and
// rp2350.c), which calls a C# method ([UnmanagedCallersOnly]).
#define SYST_CSR (*(volatile uint32_t *)0xE000E010)
#define SYST_RVR (*(volatile uint32_t *)0xE000E014)
#define SYST_CVR (*(volatile uint32_t *)0xE000E018)

uint32_t zero_cpu_hz(void);
static void (*volatile tick_handler)(void);

// One shadow stack for every C# handler (entry_shadow_stack, below) holds
// only while none interrupts another: they all keep the same priority
// (lib/Interrupts.cs has no way to change it). A program that changes one
// anyway (NVIC_IPR) is stopped rather than have two handlers share it.
// ICSR's RETTOBASE is 0 when another exception was interrupted to run this
// one. Only programs that can have two handlers (ticks, Interrupts.Attach)
// set the pointer, and so link the check and its message.
// Not static: clang would see it can only hold check_not_nested and call
// that directly, linking it into every program.
void (*zero_nesting_check)(void);
#define nesting_check zero_nesting_check

// In a section of its own: string literals share one, which --gc-sections
// keeps whole.
__attribute__((section(".rodata.zero_nested_message")))
static const char nested_message[] =
    "zero mode: an interrupt handler in C# interrupted another; keep their priorities the same\n";

static void check_not_nested(void)
{
    if (!(*(volatile uint32_t *)0xE000ED04 & (1u << 11)))
        fatal(nested_message);
}

void arm_systick_isr(void)
{
    void (*handler)(void) = tick_handler;
    if (handler)
        handler();
}

// 0, or -1 if hz is too slow or too fast for the timer's 24 bits.
int zero_tick_start(int32_t hz, void (*handler)(void))
{
    if (hz <= 0)
        return -1;
    uint32_t reload = zero_cpu_hz() / (uint32_t)hz;
    if (reload < 2 || reload > (1u << 24))
        return -1;
    SYST_CSR = 0;
    nesting_check = check_not_nested;
    tick_handler = handler;
    SYST_RVR = reload - 1;
    SYST_CVR = 0;
    SYST_CSR = 7; // enabled, interrupting, from the processor's clock
    return 0;
}

void zero_tick_stop(void)
{
    SYST_CSR = 0;
    tick_handler = 0;
}

// The chip's own interrupts (lib/Interrupts.cs). picolibc's vector table in
// flash has only the processor's 16 exceptions, so the first handler
// attached moves the table to RAM: a copy of those 16, then one entry per
// interrupt line, which the processor jumps through straight into the C#
// method ([UnmanagedCallersOnly]; RhpReversePInvoke gives it the interrupt
// shadow stack). A program that attaches nothing doesn't have the copy:
// --gc-sections drops it with this function.
//
// ZERO_IRQ_COUNT: the chip's lines (env.sh): the RP2350 has 52, the Uno R4's
// RA4M1 32.
#ifndef ZERO_IRQ_COUNT
#define ZERO_IRQ_COUNT 52
#endif

extern char __interrupt_vector[];
#define SCB_VTOR (*(volatile uint32_t *)0xE000ED08)

// An interrupt that was enabled without a handler.
__attribute__((section(".rodata.zero_unattached_message")))
static const char unattached_message[] =
    "zero mode: an interrupt came that has no handler (Interrupts.Attach)\n";

static void irq_unattached(void)
{
    fatal(unattached_message);
}

// VTOR wants the table aligned to its size, rounded up to a power of 2.
static void (*ram_vectors[16 + ZERO_IRQ_COUNT])(void) __attribute__((aligned(512)));

static void use_ram_vectors(void)
{
    if (SCB_VTOR != (uint32_t)ram_vectors) {
        void (**flash)(void) = (void (**)(void))__interrupt_vector;
        for (int i = 0; i < 16; i++)
            ram_vectors[i] = flash[i];
        for (int i = 16; i < 16 + ZERO_IRQ_COUNT; i++)
            ram_vectors[i] = irq_unattached;
        __asm__ volatile("dsb" ::: "memory");
        SCB_VTOR = (uint32_t)ram_vectors;
        __asm__ volatile("dsb\n\tisb" ::: "memory");
    }
}

// 0, or -1 if there is no such line.
int zero_irq_attach(int32_t irq, void (*handler)(void))
{
    if (irq < 0 || irq >= ZERO_IRQ_COUNT)
        return -1;
    use_ram_vectors();
    nesting_check = check_not_nested;
    ram_vectors[16 + irq] = handler ? handler : irq_unattached;
    __asm__ volatile("dsb" ::: "memory");
    return 0;
}

// Enables a line (NVIC_ISER), with the table in RAM first: the one in flash
// ends after the processor's own 16, and a line enabled without a handler
// must reach irq_unattached, not whatever follows it. -1: no such line.
int zero_irq_enable(int32_t irq)
{
    if (irq < 0 || irq >= ZERO_IRQ_COUNT)
        return -1;
    use_ram_vectors();
    ((volatile uint32_t *)0xE000E100)[(uint32_t)irq >> 5] = 1u << (irq & 31);
    return 0;
}

// Disables a line (NVIC_ICER); done once the dsb and isb are.
void zero_irq_disable(int32_t irq)
{
    ((volatile uint32_t *)0xE000E180)[(uint32_t)irq >> 5] = 1u << (irq & 31);
    __asm__ volatile("dsb\n\tisb" ::: "memory");
}

// ---- entry -------------------------------------------------------------------

int __managed__Main(int argc, char **argv);

// Sets up the machine and may change the arguments (semihost.c, rp2350.c).
void zero_start(int *argc, char ***argv);

// picolibc's vector table (__interrupt_vector, SCB_VTOR above): where the
// processor finds each interrupt's handler (arm_systick_isr among them).

#ifdef ZERO_STACK_CHECK
static void stack_check_start(void);
#endif

int main(int argc, char **argv)
{
    // The processor looks for interrupt handlers where VTOR points, which
    // isn't necessarily here: the RP2350's boot ROM leaves it at the start of
    // RAM, and an interrupt would then jump to an address read from data.
    SCB_VTOR = (uint32_t)__interrupt_vector;
    __asm__ volatile("dsb\n\tisb" ::: "memory");
    zero_start(&argc, &argv);
    protect_flash();
#ifdef ZERO_STACK_CHECK
    stack_check_start();
#endif
    return __managed__Main(argc, argv);
}

extern char __ReadyToRunHeader[];

void *ZeroGetModuleHeader(void *shadowStack)
{
    (void)shadowStack;
    return __ReadyToRunHeader;
}

// ---- transitions between native and managed code (see wasm/runtime.c) --------

// Managed code's locals that hold references live here, not on the machine
// stack. 16 KB of the RP2350's 520 KB by default; build.sh sets less for
// smaller chips.
#ifndef SHADOW_STACK_SIZE
#define SHADOW_STACK_SIZE (16 << 10)
#endif
static char shadow_stack[SHADOW_STACK_SIZE] __attribute__((aligned(16)));

// An interrupt handler written in C# needs one of its own: it can interrupt
// managed code anywhere, and must leave that code's frames alone. Handlers
// don't interrupt each other (they all have the same priority), so one is
// enough. A quarter of the other.
static char interrupt_shadow_stack[SHADOW_STACK_SIZE / 4] __attribute__((aligned(16)));

// Where C calls into C#: from main, or from an interrupt (IPSR holds the
// number of the exception being handled, 0 for none). A fiber starts
// differently: ZeroFiberStart below passes its entry its shadow stack.
//
// The RP2350's second core has shadow stacks of its own, which
// arm/rp2350.c points this at when it starts the core (so only programs
// that start it have them); which core is running is in SIO's CPUID.
struct zero_core_stacks { void *shadow, *interrupt_shadow; };
struct zero_core_stacks *zero_core1_stacks;

// The core running: 0, or 1 once the second has been started.
int32_t zero_core_number(void)
{
    return zero_core1_stacks ? (int32_t)*(volatile uint32_t *)0xd0000000 : 0;
}

static void *entry_shadow_stack(void)
{
    uint32_t exception;
    __asm__ volatile("mrs %0, ipsr" : "=r"(exception));
    if (exception && nesting_check)
        nesting_check();
    if (zero_core1_stacks && *(volatile uint32_t *)0xd0000000 == 1)
        return exception ? zero_core1_stacks->interrupt_shadow : zero_core1_stacks->shadow;
    return exception ? interrupt_shadow_stack : shadow_stack;
}

// The program's entry point, which has a catch or fault block to register.
void *RhpReversePInvokeAndPushSparseVirtualUnwindFrame(void *frame, void *a, void *b)
{
    (void)frame; (void)a; (void)b;
    return entry_shadow_stack();
}

void RhpReversePInvokeReturnAndPopSparseVirtualUnwindFrame(void *frame) { (void)frame; }

// Any other [UnmanagedCallersOnly] method, such as an interrupt handler.
void *RhpReversePInvoke(int32_t unused)
{
    (void)unused;
    return entry_shadow_stack();
}

void RhpReversePInvokeReturn(void *frame) { (void)frame; }

#ifdef ZERO_STACK_CHECK
// ZERO_STACK_CHECK (zerocore/native/stack-check.h): the machine stack is
// picolibc's, [__stack_bottom, __stack) at the top of RAM (__stack_size in
// the board's linker script); the shadow stacks are the two above.
#define ZERO_STACK_WRITE(text, length) write(2, text, length)
#include "stack-check.h"
extern unsigned char __stack_bottom[], __stack[];

// exit, instead of picolibc's (crt0 calls it with Main's result, and so does
// Environment.Exit): picolibc's atexit would bring a writable section that
// lands in .text. Nothing here needs what its exit does besides.
void exit(int code)
{
    int close = zero_stack_check("machine stack",
        zero_stack_used_down(__stack_bottom, __stack), (unsigned long)(__stack - __stack_bottom));
    close |= zero_stack_check("shadow stack",
        zero_stack_used_up((unsigned char *)shadow_stack, (unsigned char *)shadow_stack + sizeof shadow_stack),
        sizeof shadow_stack);
    close |= zero_stack_check("interrupt shadow stack",
        zero_stack_used_up((unsigned char *)interrupt_shadow_stack,
            (unsigned char *)interrupt_shadow_stack + sizeof interrupt_shadow_stack),
        sizeof interrupt_shadow_stack);
    _exit(close ? 134 : code);
}

// Before Main: the machine stack below this function's frame (less a
// margin for the frames filling it), and all of both shadow stacks.
static void stack_check_start(void)
{
    zero_stack_fill(__stack_bottom, (unsigned char *)__builtin_frame_address(0) - 64);
    zero_stack_fill((unsigned char *)shadow_stack, (unsigned char *)shadow_stack + sizeof shadow_stack);
    zero_stack_fill((unsigned char *)interrupt_shadow_stack,
        (unsigned char *)interrupt_shadow_stack + sizeof interrupt_shadow_stack);
}
#endif

void RhpPushSparseVirtualUnwindFrame(void *frame, void *table, unsigned index)
{
    (void)frame; (void)table; (void)index;
}

void RhpPopSparseVirtualUnwindFrame(void) {}

int RhpTrapThreads;
void RhpPInvoke(void *frame) { (void)frame; }
void RhpPInvokeReturn(void *frame) { (void)frame; }

int RhpExceptionThrown;

int RhpHandleExceptionWasmCatch(void *a, void *b)
{
    (void)a; (void)b;
    fatal("zero mode: exception thrown\n");
    return 0;
}

void RhpHandleUnhandledException(void *a, void *b)
{
    (void)a; (void)b;
    fatal("zero mode: unhandled exception\n");
}

void RhpAssignRef(void **destination, void *reference) { *destination = reference; }
void RhpCheckedAssignRef(void **destination, void *reference) { *destination = reference; }
void RhpInitialDynamicInterfaceDispatch(void) { abort(); }

// ---- fibers (lib/Fibers.cs) ------------------------------------------------------
//
// Switching from one stack to another: save the registers a function must
// keep (r4-r11, s16-s31), change stacks, restore them. On ARMv8-M (the Pico
// 2's Cortex-M33) the switch also swaps MSPLIM, the lowest address sp may
// reach, so the hardware stops a fiber that runs past its stack (a UsageFault)
// as it would the main stack.
//
// A fiber's memory is [guard][pattern][shadow stack ->   <- stack][record]:
// managed code keeps its references on a shadow stack (see above), so each
// fiber needs one of its own, and gets the bottom quarter of its stack. It
// grows up, the machine stack down. Fibers.cs writes a pattern below both and
// checks it on every switch back; MSPLIM stops the machine stack at the top
// of the shadow stack. Nothing stops the shadow stack growing into the
// machine stack.
//
// There's no memory protection to make a guard page with (an MPU has too few
// regions for one per fiber), so getpagesize reports 1 KB: Fibers.cs reserves
// that much below each stack, which an overflow lands in before anything
// else, and sizes stacks for a small machine. mprotect does nothing.
//
// The frame a switch leaves, from the saved sp up (104 bytes):
//   0   s16-s31
//   64  the stack limit (MSPLIM; unused on ARMv7-M)
//   68  r4-r11
//   100 lr: where the switch returns to
// An interrupt arriving while a fiber runs uses the fiber's stack for its
// own frame and its handler's: leave room for that.

#if !defined(__ARM_FP)
#error "the fiber switch saves s16-s31: build with a hardware FPU"
#endif

int getpagesize(void) { return 1024; }

int mprotect(void *address, size_t length, int protection)
{
    (void)address; (void)length; (void)protection;
    return 0;
}

// lib/ArenaGuard.cs (Arena.GuardPages) asks for pages with mmap and for
// faults with sigaction. A microcontroller has no pages, so mmap fails,
// and GuardPages stays off.
void *mmap(void *address, size_t length, int protection, int flags, int file, long long offset)
{
    (void)address; (void)length; (void)protection; (void)flags; (void)file; (void)offset;
    return (void *)-1;
}

int sigaction(int signal, const void *action, void *previous)
{
    (void)signal; (void)action; (void)previous;
    return -1;
}

// Waiting by watching the clock; a board with a timer to wake it does
// better (arm/rp2350.c sleeps).
__attribute__((weak)) int usleep(unsigned microseconds)
{
    struct { int64_t seconds, nanoseconds; } now;
    extern int clock_gettime(int clock, void *timespec);
    clock_gettime(1, &now);
    int64_t until = now.seconds * 1000000 + now.nanoseconds / 1000 + microseconds;
    do
        clock_gettime(1, &now);
    while (now.seconds * 1000000 + now.nanoseconds / 1000 < until);
    return 0;
}

// Catch.Run (zerocore/Runtime/Catch.cs): a throw inside body jumps back
// here through ZeroCatchJump, and ZeroCatchCall returns as if body had.
// picolibc's setjmp saves what a function must keep for its caller. Managed
// code passes its shadow stack first (see wasm/runtime.c); body gets the
// caller's.
//
// An interrupt handler written in C# runs on top of the code it interrupted
// and finds that code's marks. A throw in the handler mustn't jump to one:
// the processor would be left inside the interrupt, with later ones never
// served. So a mark remembers which interrupt it was made in (IPSR: 0 for
// none), and ZeroCatchJump returns when it's called from another: the throw
// then ends the program with its message, as it does with no Catch.Run. A
// handler's own Catch.Run works.
#include <setjmp.h>

struct catch_mark
{
    jmp_buf buffer;
    uint32_t exception;
};

static uint32_t current_exception(void)
{
    uint32_t exception;
    __asm__ volatile("mrs %0, ipsr" : "=r"(exception));
    return exception;
}

void ZeroCatchCall(void *shadowStack, void **saved, void (*body)(void *, void *), void *argument)
{
    struct catch_mark mark;
    mark.exception = current_exception();
    *saved = &mark;
    if (setjmp(mark.buffer) == 0)
        body(shadowStack, argument);
}

void ZeroCatchJump(void *shadowStack, void *saved)
{
    struct catch_mark *mark = saved;
    (void)shadowStack;
    if (mark->exception == current_exception())
        longjmp(mark->buffer, 1);
}

// r0: where to store this stack's pointer; r1: the stack pointer to resume.
__attribute__((naked)) void ZeroFiberSwitch(void **save, void *resume)
{
    __asm__ volatile(
        "push    {r4-r11, lr}\n"
#if __ARM_ARCH_8M_MAIN__
        "mrs     r2, msplim\n"
#endif
        "push    {r2}\n"
        "vpush   {s16-s31}\n"
        "mov     r2, sp\n"
        "str     r2, [r0]\n"
#if __ARM_ARCH_8M_MAIN__
        // No limit while sp moves: the new stack may be below the old one's.
        "movs    r2, #0\n"
        "msr     msplim, r2\n"
#endif
        "mov     sp, r1\n"
        "vpop    {s16-s31}\n"
        "pop     {r2}\n"
#if __ARM_ARCH_8M_MAIN__
        "msr     msplim, r2\n"
#endif
        "pop     {r4-r11, pc}\n");
}

// Where a new fiber's first switch returns to: r4 its argument, r5 its entry,
// r6 its shadow stack. The entry is an ordinary C# method, which takes its
// shadow stack as a hidden first argument. It never returns: it switches
// away for good.
__attribute__((naked)) static void ZeroFiberStart(void)
{
    __asm__ volatile(
        "mov     r0, r6\n"
        "mov     r1, r4\n"
        "blx     r5\n"
        "udf     #0\n");
}

// top: the stack's top; bottom: its lowest byte, where Fibers.cs's pattern
// (64 bytes) starts. Returns the stack pointer to give ZeroFiberSwitch.
void *ZeroFiberInit(char *top, char *bottom, void (*entry)(void *), void *argument)
{
    uintptr_t stack_top = (uintptr_t)top & ~(uintptr_t)7;
    uint32_t *frame = (uint32_t *)(stack_top - 104);
    char *shadow = bottom + 64;
    uintptr_t shadow_size = ((stack_top - (uintptr_t)shadow) / 4) & ~(uintptr_t)7;
    memset(frame, 0, 104);
    frame[16] = (uint32_t)(uintptr_t)(shadow + shadow_size); // the stack limit
    frame[17] = (uint32_t)(uintptr_t)argument;               // r4
    frame[18] = (uint32_t)(uintptr_t)entry;                  // r5
    frame[19] = (uint32_t)(uintptr_t)shadow;                 // r6
    frame[25] = (uint32_t)(uintptr_t)ZeroFiberStart;         // lr (a Thumb address)
    return frame;
}

// ---- lib/FileSystem.cs ----------------------------------------------------

// Which system this is: 8, a microcontroller.
int ZeroSystem(void) { return 8; }

// File.Exists calls stat only on Linux, macOS, Windows and WebAssembly; here
// it opens the file instead. These are there for the link, and always fail.
static int file_system_errno;
int *__errno_location(void) { return &file_system_errno; }
int __xstat64(int version, const char *path, void *out) { (void)version; (void)path; (void)out; file_system_errno = 38; return -1; }
int __lxstat64(int version, const char *path, void *out) { (void)version; (void)path; (void)out; file_system_errno = 38; return -1; }
// Directories, moving and the working directory (Directory, File.Move):
// there for the link too, so a program that uses them builds here and gets
// a FileError instead of a link error (scripts/shim-coverage).
int mkdir(const char *path, uint32_t mode) { (void)path; (void)mode; file_system_errno = 38; return -1; }
int rmdir(const char *path) { (void)path; file_system_errno = 38; return -1; }
int rename(const char *from, const char *to) { (void)from; (void)to; file_system_errno = 38; return -1; }
char *getcwd(char *buffer, size_t size) { (void)buffer; (void)size; file_system_errno = 38; return 0; }
// Environment.ProcessPath asks for "/proc/self/exe": no such link here, so it
// answers null (as UEFI's efi/runtime.c does).
ssize_t readlink(const char *restrict path, char *restrict buffer, size_t size) { (void)path; (void)buffer; (void)size; return -1; }
int chdir(const char *path) { (void)path; file_system_errno = 38; return -1; }
