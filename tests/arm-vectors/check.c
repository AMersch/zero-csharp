// Checks arm/runtime.c's interrupt table with two cores (vectors.h, cut out
// of it by run.sh), on this machine: the Pico 2's cores each have a VTOR and
// share the table in RAM, and QEMU's board has one core. Core 1 starts with
// the table in flash, as zero_core1_launch hands it over before anything
// was attached; then each core attaches a line. Both handlers must stay.
#include <stdint.h>
#include <stdio.h>

static uint32_t vtor[2];
static int core;
#define SCB_VTOR (vtor[core])
#define ZERO_IRQ_COUNT 52
char __interrupt_vector[(16 + ZERO_IRQ_COUNT) * sizeof(void *)];
static void fatal(const char *message) { printf("fatal: %s", message); }
static void (*nesting_check)(void);
static void check_not_nested(void) { }
static int zero_handlers_started;
static void zero_handlers_start(void) { zero_handlers_started = 1; }
#include "vectors.h"

static void on_a(void) { }
static void on_b(void) { }

static int run(int first, int second)
{
    vtor[0] = vtor[1] = (uint32_t)(uintptr_t)__interrupt_vector;
    ram_vectors_state = 0;
    core = first;
    zero_irq_attach(3, on_a);
    core = second;
    zero_irq_attach(5, on_b);
    int ok = ram_vectors[16 + 3] == on_a && ram_vectors[16 + 5] == on_b
        && vtor[0] == (uint32_t)(uintptr_t)ram_vectors && vtor[1] == vtor[0];
    printf("core %d attaches, then core %d: %s\n", first, second, ok ? "both handlers kept" : "a handler was lost");
    return ok;
}

int main(void)
{
    int ok = run(0, 1);
    ok &= run(1, 0);
    return !ok;
}
