// Test: a chip's interrupts handled by C# methods (lib/Interrupts.cs), on the
// microcontrollers only: ./build.sh --pico2 Interrupts, ./run.sh --pico2
// Interrupts (also --r4). Exit code = number of failed checks.
//
// No peripheral raises anything here: the program raises the lines itself
// (SetPending), as a peripheral would, so it runs in QEMU, whose boards
// aren't the real chips, as well as on them. The interrupt controller (NVIC)
// is the same Arm one everywhere.
//
//   Interrupts nested      a handler interrupting another must stop the program
//   Interrupts unattached  so must a line enabled without a handler

using System;
using System.Runtime.InteropServices;
using System.Threading;
using Hardware;

namespace InterruptsSample;

// Two lines no peripheral uses here; under 32, which every chip has.
enum Line
{
    First = 26,
    Second = 27,
}

public static class Program
{
    static int s_first, s_second, s_ticks;
    static bool s_activeInside;
    static int s_failures;

    static void Check(string what, bool ok)
    {
        if (!ok)
        {
            Console.Write("  FAIL: ");
            Console.WriteLine(what);
            s_failures++;
        }
    }

    [UnmanagedCallersOnly]
    static void OnFirst()
    {
        Volatile.Write(ref s_activeInside, Interrupts.IsActive(Line.First));
        Interlocked.Increment(ref s_first);
    }

    [UnmanagedCallersOnly]
    static void OnSecond() => Interlocked.Add(ref s_second, 100);

    [UnmanagedCallersOnly]
    static void OnTick() => Interlocked.Increment(ref s_ticks);

    // A handler that raises a line of higher priority, which then comes in
    // the middle of it.
    [UnmanagedCallersOnly]
    static void OnSecondRaisingFirst()
    {
        Interrupts.SetPending(Line.First);
        for (int i = 0; i < 1000 && Volatile.Read(ref s_first) == 0; i++) { }
    }

    // Until the handler has counted to `count`, or a while.
    static bool WaitFor(ref int counter, int count)
    {
        for (int i = 0; i < 100000; i++)
            if (Volatile.Read(ref counter) >= count)
                return true;
        return false;
    }

    static int Nested()
    {
        unsafe { Interrupts.Attach(Line.First, &OnFirst); } // SAFETY: a static [UnmanagedCallersOnly] method.
        unsafe { Interrupts.Attach(Line.Second, &OnSecondRaisingFirst); } // SAFETY: a static [UnmanagedCallersOnly] method.
        // NVIC_IPR6: a byte per line, 24 to 27; less is more urgent. First 0,
        // Second 0x80: First may interrupt Second, which Interrupts never
        // allows; the runtime has to catch it.
        Board.Write(0xE000E418, 0x80u << 24);
        Interrupts.SetPending(Line.Second);
        WaitFor(ref s_first, 1);
        Console.WriteLine("not stopped");
        return 0;
    }

    static int Unattached()
    {
        Interrupts.Enable(Line.First);
        Interrupts.SetPending(Line.First);
        WaitFor(ref s_first, 1);
        Console.WriteLine("not stopped");
        return 0;
    }

    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "nested")
            return Nested();
        if (args.Length > 0 && args[0] == "unattached")
            return Unattached();

        // Attach enables the line; a raise calls the handler.
        unsafe { Interrupts.Attach(Line.First, &OnFirst); } // SAFETY: a static [UnmanagedCallersOnly] method.
        Check("Attach enables the line", Interrupts.IsEnabled(Line.First));
        Interrupts.SetPending(Line.First);
        Check("a raised line calls its handler", WaitFor(ref s_first, 1) && s_first == 1);
        Check("IsActive inside the handler, not after", Volatile.Read(ref s_activeInside) && !Interrupts.IsActive(Line.First));
        Check("handled: no longer pending", !Interrupts.IsPending(Line.First));

        // Disabled, a raise waits; enabled again, it is handled.
        Interrupts.Disable(Line.First);
        Interrupts.SetPending(Line.First);
        Check("disabled: the raise stays pending", Interrupts.IsPending(Line.First) && Volatile.Read(ref s_first) == 1);
        Interrupts.Enable(Line.First);
        Check("enabled again: handled", WaitFor(ref s_first, 2) && !Interrupts.IsPending(Line.First));

        // ClearPending forgets a raise.
        Interrupts.Disable(Line.First);
        Interrupts.SetPending(Line.First);
        Interrupts.ClearPending(Line.First);
        Interrupts.Enable(Line.First);
        Check("ClearPending: never handled", !WaitFor(ref s_first, 3) && !Interrupts.IsPending(Line.First));

        // Each line its own handler.
        unsafe { Interrupts.Attach(Line.Second, &OnSecond); } // SAFETY: a static [UnmanagedCallersOnly] method.
        Interrupts.SetPending(Line.Second);
        Interrupts.SetPending(Line.First);
        Check("two lines, two handlers", WaitFor(ref s_second, 100) && WaitFor(ref s_first, 3) && s_second == 100);

        // The processor's own exceptions still work from the table in RAM.
        unsafe { Board.StartTicks(1000, &OnTick); } // SAFETY: as above.
        for (int i = 0; i < 100 && Volatile.Read(ref s_ticks) < 3; i++)
            Board.WaitForInterrupt();
        Check("the SysTick timer, after the move to RAM", Volatile.Read(ref s_ticks) >= 3);
        Board.StopTicks();

        // Detach: disabled, and the handler gone.
        Interrupts.Detach(Line.Second);
        Check("Detach disables", !Interrupts.IsEnabled(Line.Second));
        Interrupts.Detach(Line.First);

        Console.WriteLine(s_failures == 0 ? "PASS" : "FAILED");
        return s_failures;
    }
}
