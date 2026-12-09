// [ThreadStatic] fields the fibers of a thread can't share on .NET, where
// each fiber is a thread: ZERO024 names each (sdk/test/run.sh,
// dotnet_target_errors). Carried ones get no warning.
using System;

static class Program
{
    static int Main()
    {
        Hidden.Touch();
        Cache<int>.Touch();
        Plain.t_x = 1;
        Guarded.Touch();
        Console.WriteLine(Carried.Count);
        return 0;
    }
}

// Not partial, and the field's type is private to it: nothing outside the
// class can name the type, so no code can copy the field.
static class Hidden
{
    sealed class Secret { }

    [ThreadStatic] static Secret t_secret;
    [ThreadStatic] static Point t_point; // a struct: not carried either

    public static void Touch()
    {
        t_secret = new Secret();
        t_point = new Point { X = 1 };
    }
}

struct Point { public int X; }

// Not partial, but of a type others can name: carried, no warning.
static class Carried
{
    [ThreadStatic] public static int Count;
    [ThreadStatic] public static dynamic t_any;
}

// A struct's field is copied only in a part of the struct: .NET's
// [UnsafeAccessorType] takes no struct.
struct Plain
{
    [ThreadStatic] public static int t_x;
}

// Partial, but readonly: only a static constructor may assign it, so it is
// reached through [UnsafeAccessor], which can't name the private type.
partial class Guarded
{
    sealed class Secret { }

    [ThreadStatic] static readonly Secret t_guarded;

    public static void Touch() => System.GC.KeepAlive(t_guarded);
}

// Generic: each instantiation has its own field, which no code can name.
static class Cache<T>
{
    [ThreadStatic] static T[] t_items;

    public static void Touch() => t_items = new T[1];
}
