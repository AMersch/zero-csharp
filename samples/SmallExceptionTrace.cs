// Test: opt-in traces for Catch.Run, including exceptions made before the
// first Run and on an allocator different from the throw's. Exit code =
// number of failed checks.
//
// Where there is no walker (DOS, the microcontrollers, the C64, UEFI) or
// tracing is off (ExceptionTraceOff is this sample built with
// Zero.Diagnostics.CrashTrace=false), StackTrace must stay null. There
// TraceSupported is false at build time on the small targets, so the checks
// that need a trace fold away and the program fits a C64.
// Build: ./build.sh SmallExceptionTrace
// Run: ./run.sh SmallExceptionTrace trace (prints the first trace, which
// run.sh names: test.sh looks for ThrowDeep in it)

using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace SmallExceptionTraceSample;

public sealed class Failure : Exception
{
    public int Value;
    public Failure(int value) : base("trace") => Value = value;
}

public sealed class Turn
{
    public Failure Thrown;
    public Exception Caught;
}

public static class Program
{
    static int s_failed;
    static readonly Failure s_beforeRun = new Failure(42);

    // zerocore's switch: on unless the build turns it off.
    [FeatureSwitchDefinition("Zero.Diagnostics.CrashTrace")]
    static bool TraceEnabled => true;

    static bool TraceSupported => TraceEnabled
        && (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()
            || OperatingSystem.IsWindows() || OperatingSystem.IsAndroid());

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok)
            s_failed++;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void ThrowDeep(Failure exception, int depth)
    {
        if (depth == 0)
            throw exception;
        ThrowDeep(exception, depth - 1);
        exception.Value = -1;
    }

    static bool ValidTrace(Exception exception)
    {
        string trace = exception.StackTrace;
#if ZERO_DOTNET
        return trace != null && trace.Contains(nameof(ThrowDeep));
#else
        if (!TraceSupported)
            return trace == null;
        if (trace == null || !trace.StartsWith("at +0x"))
            return false;
        int at = 2;
        int frames = 0;
        while (at < trace.Length)
        {
            if (at + 4 >= trace.Length || trace[at++] != ' '
                || trace[at++] != '+' || trace[at++] != '0'
                || trace[at++] != 'x')
                return false;
            int digits = 0;
            while (at < trace.Length && trace[at] != ' ')
            {
                char c = trace[at++];
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f'))
                    return false;
                digits++;
            }
            if (digits == 0 || digits > 16)
                return false;
            frames++;
        }
        return frames >= 3 && frames <= 32;
#endif
    }

    // With tracing on, an exception carries room for 32 offsets and a count
    // after its fields (64-bit native builds; the bitcode targets have no
    // walker and never add it). With tracing off, nothing is added.
    static bool BufferOnlyWhenOn()
    {
#if ZERO_DOTNET
        return true;
#else
        long before = GC.GetTotalAllocatedBytes();
        Failure probe = new Failure(1);
        long size = GC.GetTotalAllocatedBytes() - before;
        bool buffer = size >= 33 * IntPtr.Size;
        return probe.Value == 1
            && buffer == (TraceEnabled && IntPtr.Size == 8);
#endif
    }

    // A heap exception thrown under an object scope must not retain anything
    // that Catch.Run frees when it restores that scope.
    static bool ScopedThrow()
    {
        Arena arena = Arena.Create(4096);
        Failure other = new Failure(7);
        var state = (Exception: other, Memory: arena);
        Exception caught = Catch.Run(ref state,
            static (ref (Failure Exception, Arena Memory) s) =>
            {
                unsafe
                {
                    using (s.Memory.AllocateObjectsHere())
                        ThrowDeep(s.Exception, 2);
                }
            });
        unsafe { arena.Destroy(); }
        return caught == other && other.Value == 7 && ValidTrace(caught);
    }

    static bool ArenaException()
    {
        Arena arena = Arena.Create(4096);
        Failure other;
        unsafe
        {
            using (arena.AllocateObjectsHere())
                other = new Failure(9);
        }
        Exception caught = Catch.Run(ref other,
            static (ref Failure e) => ThrowDeep(e, 1));
        bool ok = caught == other && other.Value == 9 && ValidTrace(caught);
        unsafe { arena.Destroy(); }
        return ok;
    }

    static bool DeepTrace()
    {
        Failure other = new Failure(10);
        Exception caught = Catch.Run(ref other,
            static (ref Failure e) => ThrowDeep(e, 40));
        return ValidTrace(caught);
    }

    static bool FiberTraces()
    {
        Turn[] turns = [
            new Turn { Thrown = new Failure(1) },
            new Turn { Thrown = new Failure(2) }
        ];
        for (int i = 0; i < turns.Length; i++)
            Fiber.Spawn(turns[i], static turn =>
            {
                turn.Caught = Catch.Run(ref turn, static (ref Turn t) =>
                {
                    Fiber.Yield();
                    ThrowDeep(t.Thrown, 2);
                });
            }, stackSize: Fiber.MinStackSize);
        Fiber.Run();
        return turns[0].Caught == turns[0].Thrown
            && turns[1].Caught == turns[1].Thrown
            && ValidTrace(turns[0].Caught) && ValidTrace(turns[1].Caught);
    }

    static bool ThreadTraces()
    {
        Turn[] turns = [new Turn(), new Turn()];
        Parallel.For(0, turns.Length, turns, static (items, i) =>
        {
            Failure e = new Failure(i);
            items[i].Caught = Catch.Run(ref e,
                static (ref Failure inner) => ThrowDeep(inner, 2));
        });
        return ValidTrace(turns[0].Caught) && ValidTrace(turns[1].Caught);
    }

    public static int Main(string[] args)
    {
        Check("no trace before throwing", s_beforeRun.StackTrace == null);
        Check("a trace buffer only with tracing on", BufferOnlyWhenOn());
        Failure failure = s_beforeRun;
        CatchAction<Failure> body = static (ref Failure e) => ThrowDeep(e, 3);
        Catch.Run(ref failure, static (ref Failure e) => { });
        long before = GC.GetTotalAllocatedBytes();
        Exception caught = Catch.Run(ref failure, body);
#if ZERO_DOTNET
        Check("capture does not allocate", caught == failure);
#else
        Check("capture does not allocate",
            GC.GetTotalAllocatedBytes() == before);
#endif
        Check("the throw's trace and subclass fields",
            caught == failure && failure.Value == 42 && ValidTrace(caught));
        string first = caught.StackTrace;
        Check("repeated reads keep the trace", caught.StackTrace == first);
        if (args.Length != 0 && args[0] == "trace" && first != null)
            Console.WriteLine(first);

        // The checks below need a walker; where there is none (or tracing
        // is off) the throws themselves are SmallCatches' to test.
        Check("trace survives the throw's object scope",
            !TraceSupported || ScopedThrow());
        Check("an arena exception owns its trace",
            !TraceSupported || ArenaException());

        caught = Catch.Run(ref failure, static (ref Failure e) =>
        {
            throw Catch.Run(ref e,
                static (ref Failure inner) => ThrowDeep(inner, 1));
        });
#if ZERO_DOTNET
        // .NET's explicit throw e resets its trace; only throw; preserves it.
        Check("throwing again keeps the first trace", caught == failure);
#else
        Check("throwing again keeps the first trace",
            caught == failure && caught.StackTrace == first);
#endif

        Exception nullThrown = Catch.Run(static () => throw null);
        Check("throw null records a trace",
            nullThrown is NullReferenceException
            && (nullThrown.StackTrace != null) == TraceSupported);
        Check("deep traces are bounded", !TraceSupported || DeepTrace());
        Check("each fiber captures its own trace",
            !TraceSupported || FiberTraces());
        Check("native threads capture independently",
            !TraceSupported || IntPtr.Size != 8 || ThreadTraces());
        return s_failed;
    }
}
