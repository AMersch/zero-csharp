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

[AttributeUsage(AttributeTargets.Method)]
sealed class AllocatesOnceAttribute : Attribute { }

public class Base { public int Id() => 1; }

enum Line { First }

struct Pair
{
    public int A, B;
    public Pair(int a, int b) { A = a; B = b; }
}

public static class Cases
{
    static object s_gate; // (no initializer: no static constructor of Cases)
    static int s_count;

    // ---- Precision: what looks like an allocation and isn't ----

    // Fine: `default(T) is int` boxes only to test, which is folded away.
    [NoAlloc] public static int TestsType<T>() => default(T) is int ? 1 : 0;

    // Bad: the box is kept and used.
    [NoAlloc] public static int KeepsBox<T>(T value) where T : struct => value is IComparable c ? c.CompareTo(null) : 0;

    // Fine: boxing a T that is always a class is the reference itself.
    [NoAlloc] public static int CallsOnClass<T>(T value) where T : Base => value.Id();

    // Fine: the message is built over several blocks, all of them on the
    // way to the throw.
    [NoAlloc] public static void ThrowsWithMessage(int x)
    {
        if (x == 0)
            return;
        string m = "bad " + x.ToString();
        throw new InvalidOperationException(x > 5 ? m : "small");
    }

    // Allocates on its first use only: a cache, and a static constructor.
    static object s_cache;
    [AllocatesOnce] static object Cached() => s_cache ??= new object();
    [NoAlloc] public static int UsesCache() => Cached() != null ? 1 : 0;

    [NoAlloc] public static object MakesObject() => new object();

    [NoAlloc] public static int MakesArrayInHelper() => Helper().Length;
    static int[] Helper() => new int[4];

    [NoAlloc] public static object Boxes(int x) => x;

    [NoLock] public static void TakesLock() { lock (s_gate) s_count++; }

    [NoAlloc] public static int CallsDelegate(Func<int> f) => f();

    // Fine: a struct, Interlocked, Volatile. (A span's bounds check is
    // not: its failure makes an exception, issue #450.)
    [NoAlloc, NoLock]
    public static int Fine(int x)
    {
        var pair = new Pair(x, 2);
        Interlocked.Increment(ref s_count);
        return pair.A + pair.B + Volatile.Read(ref s_count);
    }

    // An interrupt handler: checked as if marked with both.
    public static void Attach()
    {
        unsafe { Interrupts.Attach(Line.First, &OnLine); } // SAFETY: a test case; never run.
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    static void OnLine() => s_gate = new object();

    // Attached, and marked with only one of the two: still checked for both.
    public static void AttachMarked()
    {
        unsafe { Interrupts.Attach(Line.First, &OnMarked); } // SAFETY: a test case; never run.
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly, NoAlloc]
    static void OnMarked() { lock (s_gate) s_count++; }

    // Catch.Run calls a delegate: what it runs can't be seen.
    [NoAlloc] public static bool CatchesThrow() => Catch.Run(Throws) is null;

    static void Throws() => throw new InvalidOperationException();

    // A static constructor runs at the first use of its type.
    [NoAlloc] public static int ReadsTable() => Table.Entries.Length;

    // A throw's path may allocate, but not wait: the program would hang
    // instead of ending.
    [NoLock] public static void FailsLocked(int x)
    {
        if (x < 0)
            FailLocked();
    }

    static void FailLocked()
    {
        lock (s_gate)
            s_count++;
        throw new InvalidOperationException();
    }

    [System.Runtime.InteropServices.DllImport("libc")]
    static safe extern int usleep(uint microseconds);

    [NoLock] public static int Sleeps() => usleep(10);

    static int s_spin;

    [NoLock] public static void Spins()
    {
        while (Interlocked.CompareExchange(ref s_spin, 1, 0) != 0)
        {
        }
        Volatile.Write(ref s_spin, 0);
    }
}

// A throw's path doesn't count as allocating, but its allocation counts
// as a wait (malloc may hold a lock the interrupted code took).
static class Throwing
{
    [NoAlloc] public static int ThrowsAllocFine(int x) => x >= 0 ? x : throw new ArgumentOutOfRangeException(nameof(x));

    [NoLock] public static int ThrowsMayWait(int x) => x >= 0 ? x : throw new ArgumentOutOfRangeException(nameof(x));

    // The whole block that ends in the throw is its path: the message's
    // string too, not only the exception.
    [NoAlloc] public static int ThrowsWithMessageFine(int x) => x >= 0 ? x : throw new ArgumentOutOfRangeException(nameof(x), "bad " + x.ToString());
}

static class Table
{
    public static readonly int[] Entries = MakeEntries();
    static int[] MakeEntries() => new int[64];
}
