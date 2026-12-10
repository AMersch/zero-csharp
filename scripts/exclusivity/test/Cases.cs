// What scripts/exclusivity must report, and what it must let through:
// `check.sh --self-test` checks this file's reports against expected.txt.
// Each method is one case; the bad ones are bugs on purpose.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public interface IKey
{
    int Key(int item);
}

public ref struct Holder
{
    public Span<int> Items;
}

// The check knows the mark by its name (zerocore's is internal).
[AttributeUsage(AttributeTargets.Method)]
sealed class StorageViewAttribute : Attribute;

public static class Cases
{
    // The bug of the first version of PR #436: the span of a List's array
    // is read after a lambda that may have grown the list and freed it.
    public static int ReadAfterLambda(List<int> list, Func<int, int> key)
    {
        Span<int> items = CollectionsMarshal.AsSpan(list);
        int first = key(items[0]);
        return first + items[1];
    }

    // The same through a key struct, as Seq's key selectors are.
    public static int ReadAfterKey<TKey>(ArenaList<int> list, TKey key) where TKey : IKey
    {
        Span<int> items;
        unsafe { items = list.AsSpan(); }
        int k = key.Key(1);
        return k + items[0];
    }

    // Caller code run by a method this one calls counts too.
    public static int ReadAfterHelper(List<int> list, Func<int, int> key)
    {
        Span<int> items = CollectionsMarshal.AsSpan(list);
        int k = RunsKey(key);
        return k + items[0];
    }

    static int RunsKey(Func<int, int> key) => key(1);

    // Handing the view to code that runs the caller's: it holds it across.
    public static int PassedIntoLambda(List<int> list, Func<List<int>, int, int> sum)
        => SumWith(CollectionsMarshal.AsSpan(list), sum, list);

    static int SumWith(Span<int> items, Func<List<int>, int, int> sum, List<int> list)
    {
        int total = 0;
        for (int i = 0; i < items.Length; i++)
            total += sum(list, items[i]);
        return total;
    }

    // Out of the check's sight: a field, and an unmarked member's result.
    public static void KeptInField(List<int> list, ref Holder holder) => holder.Items = CollectionsMarshal.AsSpan(list);

    public static ReadOnlySpan<int> ReturnedUnmarked(List<int> list) => CollectionsMarshal.AsSpan(list);

    // Fine: everything read before the lambda runs; only the Length after.
    public static int ReadBefore(List<int> list, Func<int, int> key)
    {
        Span<int> items = CollectionsMarshal.AsSpan(list);
        int sum = 0;
        foreach (int item in items)
            sum += item;
        sum += key(sum);
        return sum + items.Length;
    }

    // Fine: a view taken again after the lambda is a new, fresh one.
    public static int TakenAgain(List<int> list, Func<int, int> key)
    {
        Span<int> items = CollectionsMarshal.AsSpan(list);
        int first = key(items[0]);
        items = CollectionsMarshal.AsSpan(list);
        return first + items[0];
    }

    // A ref into the storage is a view too: writing through it after the
    // lambda writes into an array the list may have freed.
    public static void RefWrittenAfterLambda(List<int> list, Func<int, int> key)
    {
        ref int first = ref CollectionsMarshal.AsSpan(list)[0];
        int k = key(first);
        first = k;
    }

    // Fine: the ref is used up before the lambda.
    public static int RefReadBefore(List<int> list, Func<int, int> key)
    {
        ref int first = ref CollectionsMarshal.AsSpan(list)[0];
        first++;
        return key(first);
    }

    // A function pointer the library fills only with its own methods (as
    // Arena's guard hooks) runs those, not code of the caller's. A public
    // one anybody can set might run anything.
    static delegate*<int> s_quiet;
    public static delegate*<int> s_anything;
    static int Quiet() => 1;
    public static void SetQuiet() => s_quiet = &Quiet;

    public static int ReadAfterOwnHook(List<int> list)
    {
        Span<int> items = CollectionsMarshal.AsSpan(list);
        int k;
        unsafe { k = s_quiet(); } // SAFETY: a test case; never run.
        return k + items[0];
    }

    public static int ReadAfterPublicHook(List<int> list)
    {
        Span<int> items = CollectionsMarshal.AsSpan(list);
        int k;
        unsafe { k = s_anything(); } // SAFETY: a test case; never run.
        return k + items[0];
    }

    // A using's Dispose runs in a finally, after the try's body: it may be
    // caller code that grows the list.
    public static int ReadAfterUsing<TDisposable>(List<int> list, TDisposable d) where TDisposable : IDisposable
    {
        Span<int> items = CollectionsMarshal.AsSpan(list);
        using (d)
        {
        }
        return items[0];
    }

    // The span waits on the stack while the hook runs.
    public static int StackAcrossHook(List<int> list)
    {
        unsafe { return Use(CollectionsMarshal.AsSpan(list), s_anything()); } // SAFETY: a test case; never run.
    }

    static int Use(Span<int> items, int k) => items[0] + k;

    // A marked member may hand out a view, but not one caller code has
    // made stale before it returns.
    [StorageView]
    public static bool OutThenKey<TKey>(List<int> list, TKey key, out Span<int> items) where TKey : IKey
    {
        items = CollectionsMarshal.AsSpan(list);
        key.Key(1);
        return true;
    }

    [StorageView]
    public static Span<int> ReturnedAfterKey<TKey>(List<int> list, TKey key) where TKey : IKey
    {
        Span<int> items = CollectionsMarshal.AsSpan(list);
        key.Key(1);
        return items;
    }

    [StorageView]
    public static bool OutFine(List<int> list, out Span<int> items)
    {
        items = CollectionsMarshal.AsSpan(list);
        return true;
    }

    // A Dictionary's value ref: adding another key may move the entries.
    public static void DictRefAfterLambda(Dictionary<int, int> counts, Func<int, int> key)
    {
        ref int count = ref CollectionsMarshal.GetValueRefOrAddDefault(counts, 1, out _);
        count += key(count);
    }
}
