// ZERO027 in a library, built for the host: its marked methods are checked
// where it is built, as a program checks only its own code. Each line that
// must warn says so in a comment; every other method must not.
using System.Threading;

public static class Helpers
{
    static int s_count;
    static int[] s_last;

    [NoAlloc, NoLock] public static int Counts() => Interlocked.Increment(ref s_count);

    [NoAlloc] public static void Keeps() => s_last = new int[4]; // warns

    [NoLock] public static int Waits() { lock (typeof(Helpers)) return s_count; } // warns

    // Not marked: not checked.
    public static int[] Makes() => new int[8];
}
