// ZERO025: a static filled outside a static constructor. Each line that
// must warn says so in a comment; every other store must not.
using System;
using System.Runtime;

Console.WriteLine(Caches.Unit(1) + " " + Caches.Kept(0) + " " + Caches.Twice(21) + " " + Caches.Get().Name);
Caches.SetNames(new[] { "n" });
Console.WriteLine(Caches.AddAll(new[] { "a", "b" }));
Caches.Clear();

static class Caches
{
    static string[] s_units;
    static string[] s_kept;
    static readonly string[] s_fromStaticConstructor = new[] { "a" };
    [ScopeSafe("the program's own names, passed in", nameof(SetNames))]
    static string[] s_names;
    static string s_text;
    static Cache Instance { get; set; }

    public static string Unit(int i)
    {
        if (s_units == null)
            s_units = new[] { "B", "KB" }; // warns
        return s_units[i];
    }

    public static string Kept(int i)
    {
        if (s_kept == null)
            using (ObjectAllocator.Lasting())
                s_kept = new[] { "x" };
        return s_kept[i] + s_fromStaticConstructor[0];
    }

    public static void SetNames(string[] names) => s_names = names;

    public static void Clear()
    {
        s_units = null;
        s_text = "text";
        s_kept = s_names;
    }

    public static Cache Get() => Instance ??= new Cache(); // warns

    // In a lambda: the store is the method's around it.
    static string s_trail = "";
    public static string AddAll(string[] items)
    {
        Action<string> add = x => s_trail += x; // warns
        foreach (string item in items)
            add(item);
        return s_trail;
    }

    // A lambda that captures nothing: the compiler caches it in a static,
    // which the user can't move; Arena.DebugChecks finds it at run time.
    public static int Twice(int x)
    {
        Func<int, int> twice = y => y * 2;
        return twice(x);
    }
}

sealed class Cache
{
    public string Name = "cache";
}
