// Example: queries over the scratch collections and text (lib/Seq.cs,
// lib/SeqParallel.cs): AsQuery, Where, Select and AsParallel over ScratchList,
// ScratchRefList, ScratchDict (and its Keys and Values), ScratchHashSet,
// ScratchPool (and its Handles), ScratchText and StrBuilder, inside the
// Arena.Scratch callback that frees them. Exit code = number of failed checks.
// Build: ./build.sh ScratchQueries

using System;

namespace ScratchQueriesSample;

// A struct test on chars, for ScratchText's Where.
struct IsLetterO : ISeqPredicate<char>
{
    public readonly bool Invoke(char c) => c == 'o';
}

// A struct test, as in Queries: its Invoke goes inside the query's loop.
public struct Above : ISeqPredicate<int>
{
    public int Limit;
    public bool Invoke(int x) => x > Limit;
}

public static class Program
{
    static int s_failures;
    static int s_sectionChecks;
    static int s_sectionFailures;

    static void Section(string section)
    {
        Console.WriteLine($"{(s_sectionFailures == 0 ? "PASS" : "FAIL")} {section} ({s_sectionChecks} checks)");
        s_sectionChecks = 0;
        s_sectionFailures = 0;
    }

    static void Check(string name, bool ok)
    {
        s_sectionChecks++;
        if (!ok)
        {
            s_failures++;
            s_sectionFailures++;
            Console.WriteLine($"  failed: {name}");
        }
    }

    // Keeps the compiler from computing a value at build time.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Opaque(int value) => value;

    // A ScratchList, ScratchDict and ScratchHashSet, queried as what they
    // wrap, inside the Arena.Scratch callback that frees them.
    static bool ScratchCollectionQueries() => Arena.Scratch(static (scoped ScratchScope scratch) =>
    {
        ScratchList<int> list = scratch.List<int>();
        ScratchDict<int, int> dict = scratch.Dict<int, int>();
        ScratchHashSet<int> set = scratch.HashSet<int>();
        for (int i = 1; i <= 6; i++)
        {
            list.Add(i);
            dict.Set(i, i * 10);
            set.Add(i * 100);
        }
        return list.AsQuery().Sum() == 21 && list.Where(static x => x % 2 == 0).Count() == 3
            && list.Select(3, static (k, x) => x * k).Max() == 18 && list.Where(new Above { Limit = 4 }).Count() == 2
            && list.AsParallel().Sum() == 21
            && dict.AsQuery().Count() == 6 && dict.Where(static p => p.Key > 4).Select(static p => p.Value).Sum() == 110
            && dict.Where(2, static (t, p) => p.Key <= t).Count() == 2 && dict.AsParallel().Select(static p => p.Value).Max() == 60
            && dict.Keys.Count == 6 && dict.Keys.AsQuery().Sum() == 21 && dict.Values.Where(static v => v > 40).Count() == 2
            && dict.Values.AsParallel().Max() == 60
            && set.AsQuery().Count() == 6 && set.Select(static x => x / 100).Sum() == 21 && set.Where(static x => x > 400).Count() == 2
            && set.AsParallel().Min() == 100;
    });

    // A ScratchRefList: references in scratch memory, queried as a RefList.
    static bool ScratchRefListQueries() => Arena.Scratch(static (scoped ScratchScope scratch) =>
    {
        ScratchRefList<string> poets = scratch.RefList<string>();
        poets.Add("Rumi");
        poets.Add("Hafez");
        poets.Add("Yunus");
        poets[2] = "Yunus Emre";
        string order = "";
        foreach (string poet in poets)
            order += poet[0];
        return order == "RHY" && poets.Count == 3 && poets.AsQuery().Count() == 3
            && poets.Where(static p => p.Length > 4).Count() == 2 && poets.Select(static p => p.Length).Sum() == 19
            && poets.Where('u', static (u, p) => p.Contains(u)).Count() == 2 && poets.Select(1, static (k, p) => p.Length * k).Max() == 10
            && poets.AsParallel().Where(static p => p.StartsWith("H")).Count() == 1;
    });

    // A ScratchText's chars, queried as its AsSpan() is.
    static bool ScratchTextQueries() => Arena.Scratch(static (scoped ScratchScope scratch) =>
    {
        ScratchText text = scratch.Text();
        text.Append("Hello, World");
        return text.AsQuery().Count() == 12 && text.Where(static c => char.IsUpper(c)).Count() == 2
            && text.Select(static c => (int)c).Max() == 'r' && text.Where(',', static (comma, c) => c == comma).Count() == 1
            && text.Select(1, static (k, c) => c == 'l' ? k : 0).Sum() == 3 && text.Where(new IsLetterO()).Count() == 2
            && text.AsParallel().Where(static c => c == 'o').Count() == 2;
    });

    // A ScratchPool, queried as its Pool is, inside the Arena.Scratch callback
    // that frees it.
    static bool ScratchPoolQueries() => Arena.Scratch(static (scoped ScratchScope scratch) =>
    {
        ScratchPool<int> pool = scratch.Pool<int>();
        Handle<int> gone = default;
        for (int i = 1; i <= 6; i++)
        {
            Handle<int> added = pool.Add(i * 10);
            if (i == 2)
                gone = added;
        }
        pool.Remove(gone);
        return pool.AsQuery().Sum() == 190 && pool.AsQuery().Count() == 5
            && pool.Where(static x => x > 30).Count() == 3 && pool.Select(static x => x / 10).Max() == 6
            && pool.Where(4, static (t, x) => x > t * 10).Count() == 2 && pool.Select(2, static (k, x) => x * k).Min() == 20
            && pool.Where(new Above { Limit = 45 }).Count() == 2
            && pool.Handles.AsQuery().Count() == 5 && pool.Handles.AsParallel().Count() == 5
            && pool.AsParallel().Sum() == 190 && pool.AsParallel().Min() == 10;
    });

    public static int Main()
    {
        Check("ScratchPool AsQuery, Where, Select, AsParallel", ScratchPoolQueries());
        Check("ScratchText AsQuery, Where, Select, AsParallel", ScratchTextQueries());
        Check("ScratchRefList AsQuery, Where, Select, AsParallel", ScratchRefListQueries());
        Check("ScratchList, ScratchDict, ScratchHashSet AsQuery, Where, Select, AsParallel", ScratchCollectionQueries());
        Arena tables = Arena.Create(4096);
        StrBuilder greeting = StrBuilder.Create(tables);
        greeting.Append("Hello, World");
        Check("StrBuilder AsQuery, Where, Select, AsParallel", greeting.AsQuery().Count() == 12
            && greeting.Where(static c => char.IsUpper(c)).Count() == 2 && greeting.Select(static c => (int)c).Max() == 'r'
            && greeting.Where(',', static (comma, c) => c == comma).Count() == 1
            && greeting.Select(1, static (k, c) => c == 'l' ? k : 0).Sum() == 3 && greeting.Where(new IsLetterO()).Count() == 2
            && greeting.AsParallel().Where(static c => c == 'o').Count() == 2 && default(StrBuilder).AsQuery().Count() == 0);
        Section("scratch collections and text");

        Console.WriteLine();
        if (s_failures == 0)
            Console.WriteLine("All checks passed.");
        else
            Console.WriteLine($"{s_failures} checks FAILED.");
        return s_failures;
    }
}
