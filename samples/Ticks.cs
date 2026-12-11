// Test: the board's timer interrupt calling a C# method (lib/Board.cs), on
// the Pico 2 and the Uno R4: ./build.sh --r4 Ticks, ./run.sh --r4 Ticks. Not
// on RISC-V: QEMU's empty machine has no timer there. Exit code = number of
// failed checks. Also: a static constructor that yields in a fiber (which
// holds interrupts off while it runs) lets the timer interrupt in while the
// other fibers and the scheduler run.

using System;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;
using Hardware;

namespace TicksSample;

public static class Program
{
    static int s_ticks;

    // Waits, yielding, for three ticks: none would come if the interrupts
    // its constructor holds off stayed off while it yields.
    static class WaitsForTicks
    {
        internal static readonly bool Ticked;

        static WaitsForTicks()
        {
            int start = Volatile.Read(ref s_ticks);
            for (int i = 0; i < 200000 && Volatile.Read(ref s_ticks) < start + 3; i++)
                Fiber.Yield();
            Ticked = Volatile.Read(ref s_ticks) >= start + 3;
        }
    }

    static bool s_tickedInFiber;

    [UnmanagedCallersOnly]
    static void OnTick() => Interlocked.Increment(ref s_ticks);

    public static int Main()
    {
        int failures = 0;
        bool started;
        unsafe { started = Board.StartTicks(1000, &OnTick); } // SAFETY: a static [UnmanagedCallersOnly] method.
        if (!started)
        {
            Console.WriteLine("  FAIL: the timer starts");
            return 1;
        }
        for (int i = 0; i < 1000 && Volatile.Read(ref s_ticks) < 3; i++)
            Board.WaitForInterrupt();
        Fiber.Spawn(0, static _ => s_tickedInFiber = WaitsForTicks.Ticked);
        Fiber.Spawn(0, static _ => { for (int i = 0; i < 1000; i++) Fiber.Yield(); });
        Fiber.Run();
        if (!s_tickedInFiber)
        {
            Console.WriteLine("  FAIL: ticks while a fiber's static constructor yields");
            failures++;
        }
        Board.StopTicks();
        if (Volatile.Read(ref s_ticks) < 3)
        {
            Console.WriteLine("  FAIL: the handler ran three times");
            failures++;
        }
        int seen = Volatile.Read(ref s_ticks);
        for (int i = 0; i < 100000; i++)
            Volatile.Read(ref s_ticks);
        if (Volatile.Read(ref s_ticks) != seen)
        {
            Console.WriteLine("  FAIL: no tick after StopTicks");
            failures++;
        }
        Console.WriteLine(failures == 0 ? "PASS" : "FAILED");
        return failures;
    }
}
