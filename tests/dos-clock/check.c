// Checks dos/runtime.c's dos_milliseconds (clock.h, cut out of it by run.sh):
// the BIOS's ticks and the timer chip's clocks as milliseconds, modulo 2^32.
// Over 40 days of ticks (the days dos_ticks carries past midnight included)
// each tick must add 54 or 55 ms, as 54.925 ms a tick does, and the count
// must equal ticks * 54.925 worked out in 64 bits.
#include <stdio.h>
typedef unsigned int u32;
typedef unsigned long long u64;
#include "clock.h"

int main(void)
{
    u32 end = 0x1800B0u * 40, bad = 0;
    u32 previous = dos_milliseconds(0, 0);
    for (u32 ticks = 1; ticks <= end; ticks++) {
        u32 now = dos_milliseconds(ticks, 0);
        u32 step = now - previous;
        u32 exact = (u32)((u64)ticks * 54925 / 1000);
        u32 late = dos_milliseconds(ticks - 1, 65535);
        if ((step != 54 && step != 55) || now != exact || now - late > 1) {
            if (bad++ < 5)
                printf("ticks %u: %u ms, %u after the tick before (exact: %u)\n", ticks, now, step, exact);
        }
        previous = now;
    }
    printf("bad %u of %u ticks\n", bad, end);
    return bad != 0;
}
