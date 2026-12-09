// What scripts/no-alloc must report, and what it must let through:
// `check.sh --self-test` checks this file's reports against expected.txt.
// Each method is one case; the bad ones are bugs on purpose.

using System;
using System.Threading;
using Hardware;

[AttributeUsage(AttributeTargets.Method)]
sealed class NoAllocAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Method)]
sealed class NoLockAttribute : Attribute { }

enum Line { First }

struct Pair
{
    public int A, B;
    public Pair(int a, int b) { A = a; B = b; }
}

public static class Cases
{
    static object s_gate = new object();
    static int s_count;

    [NoAlloc] public static object MakesObject() => new object();

    [NoAlloc] public static int MakesArrayInHelper() => Helper().Length;
    static int[] Helper() => new int[4];

    [NoAlloc] public static object Boxes(int x) => x;

    [NoLock] public static void TakesLock() { lock (s_gate) s_count++; }

    [NoAlloc] public static int CallsDelegate(Func<int> f) => f();

    // Fine: a struct, a throw's path, Interlocked, Volatile, stackalloc.
    [NoAlloc, NoLock]
    public static int Fine(int x)
    {
        var pair = new Pair(x, 2);
        if (x < 0)
            throw new ArgumentOutOfRangeException(nameof(x));
        Interlocked.Increment(ref s_count);
        Span<int> room = stackalloc int[4];
        room[0] = Volatile.Read(ref s_count);
        return pair.A + pair.B + room[0];
    }

    // An interrupt handler: checked as if marked with both.
    public static void Attach()
    {
        unsafe { Interrupts.Attach(Line.First, &OnLine); } // SAFETY: a test case; never run.
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    static void OnLine() => s_gate = new object();
}
