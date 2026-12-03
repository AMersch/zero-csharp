// Test: the board's timer interrupt calling a C# method (lib/Board.cs), on
// the Pico 2 and the Uno R4: ./build.sh --r4 Ticks, ./run.sh --r4 Ticks. Not
// on RISC-V: QEMU's empty machine has no timer there. Exit code = number of
// failed checks.

using System;
using System.Runtime.InteropServices;
using System.Threading;
using Hardware;

namespace TicksSample;

public static class Program
{
    static int s_ticks;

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
