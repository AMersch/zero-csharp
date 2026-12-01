// The RP2350's second core: a C# method running at the same time as the
// main program, on its own core. Only for programs built with ./build.sh
// --pico2, run on the chip (QEMU's board has one core).
//
//   unsafe { Multicore.LaunchCore1(&Core1Main); }
//   [UnmanagedCallersOnly]
//   static void Core1Main() { while (true) { ...; s_ring.TryWrite(x); } }
//
// Core 1 runs with an interrupt handler's rules, for now: no allocating, no
// printing, no arena the main program uses, no fibers; the heap and the
// console were written for one core. Allocating or printing on core 1 stops
// the program, saying so (arm/rp2350.c). Have core 1 do the work and core 0
// the printing. It shares data with core 0 through static fields with
// Volatile and Interlocked (atomic between the cores), a RingBuffer, or a
// CriticalSection. Its stacks are fixed: 8 KB of machine stack, 8 KB of
// shadow stack. If the method returns, the core sleeps. A throw in it ends
// the program, and the end of the program, from either core, stops both.
//
// Interrupts.Attach on core 1 attaches to core 1's own interrupt controller
// (each core has one; the vector table is shared). Fiber.Sleep on core 1,
// while core 0 runs no fibers, sleeps core 1 (TIMER0's alarm 2; core 0 uses
// alarm 3).

using System;
using System.Runtime.InteropServices;

namespace Rp2350;

/// <summary>The RP2350's second core.</summary>
public static class Multicore
{
    [DllImport("libc")] static unsafe extern int zero_core1_launch(delegate* unmanaged<void> entry);
    [DllImport("libc")] static safe extern int zero_core_number();

    /// <summary>
    /// Starts core 1 running <paramref name="entry"/>, a static method marked
    /// [UnmanagedCallersOnly] with no parameters; returns once the core has
    /// taken it. Once per program.
    /// </summary>
    public static unsafe void LaunchCore1(delegate* unmanaged<void> entry)
    {
        if (entry == null)
            throw new ArgumentNullException(nameof(entry));
        int result;
        // SAFETY: the caller passes a static [UnmanagedCallersOnly] method,
        // which lives as long as the program.
        unsafe { result = zero_core1_launch(entry); }
        if (result == -2)
            throw new PlatformNotSupportedException("This board has one core (QEMU's stands in for the RP2350's two).");
        if (result != 0)
            throw new InvalidOperationException("Core 1 has already been started.");
    }

    /// <summary>The core running the caller: 0 or 1.</summary>
    public static int CurrentCore => zero_core_number();
}
