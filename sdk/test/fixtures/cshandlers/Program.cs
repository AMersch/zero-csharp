// ZERO027: an interrupt handler, or a method marked [NoAlloc] or [NoLock],
// that allocates or may wait for a lock. Each line that must warn says so
// in a comment; every other method must not.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using Hardware;

unsafe
{
    // SAFETY: static [UnmanagedCallersOnly] methods.
    Board.StartTicks(1000, &Handlers.Counts);
    Board.StartTicks(1000, &Handlers.Says);
    Board.StartTicks(1000, &Handlers.MakesArray);
    Board.StartTicks(1000, &Handlers.Prints);
    Board.StartTicks(1000, &Handlers.Locks);
    Board.StartTicks(1000, &Handlers.CallsHelper);
    Board.StartTicks(1000, &Handlers.CallsDelegate);
}
Console.WriteLine(Handlers.Marked(2) + Handlers.MarkedFine(1) + Handlers.MarkedThrows(1) + (int)Handlers.MarkedMalloc());

static class Handlers
{
    static int s_ticks;
    static int[] s_last;
    static readonly object s_gate = new object();
    static Func<int> s_work = () => 1;

    // Fine: a static field, Interlocked, Volatile, a literal or an
    // interpolated string written out (lib's Console formats into a fixed
    // buffer).
    [UnmanagedCallersOnly] public static void Counts() => Volatile.Write(ref s_ticks, Interlocked.Increment(ref s_ticks));

    [UnmanagedCallersOnly] public static void Says() => Console.WriteLine($"tick {s_ticks}");

    [UnmanagedCallersOnly] public static void MakesArray() => s_last = new int[4]; // warns

    [UnmanagedCallersOnly] public static void Prints() => Console.WriteLine(s_ticks.ToString()); // warns

    [UnmanagedCallersOnly] public static void Locks() { lock (s_gate) s_ticks++; } // warns

    [UnmanagedCallersOnly] public static void CallsHelper() => s_ticks += Helper(3); // warns

    [UnmanagedCallersOnly] public static void CallsDelegate() => s_ticks += s_work(); // warns

    static int Helper(int n) => $"{n}".Length;

    [NoAlloc] public static int Marked(int x) => Helper(x); // warns

    [NoLock] public static int MarkedFine(int x) => x + s_ticks;

    // The program's own P/Invoke of malloc allocates.
    [DllImport("c")] static unsafe extern nint malloc(nuint size);

    [NoAlloc] public static nint MarkedMalloc() { unsafe { return malloc(16); } } // warns

    // A throw's path is the whole block that ends in the throw: the
    // message's string doesn't count either.
    [NoAlloc] public static int MarkedThrows(int x) => x >= 0 ? x : throw new ArgumentOutOfRangeException(nameof(x), "bad " + x.ToString());
}
