/* int zn_answer(void) for a Cortex-M: BASE (shared/base.h, found through
   ZeroNativeIncludePath) plus OFFSET (../include/answer.h, found from here). */
#include "base.h"
#include "../include/answer.h"

int zn_answer(void)
{
    return BASE + OFFSET;
}

/* Called by nothing: the link leaves it out. */
int zn_unused(void)
{
    return 1;
}
