// Seq: LINQ-style query operators (Where, Select, Sum, Count, ...) over spans,
// built so that a query allocates nothing while it runs.
//
// .NET's LINQ allocates an iterator object per operator and a closure per
// capturing lambda. Without a garbage collector that memory is never given
// back, so a query in a loop would grow the program without limit. Here:
//
// - Each operator returns a ref struct that wraps the one before it, so a
//   whole query is one value on the stack. Nothing is allocated to build it
//   or to run it, and `foreach` runs it directly.
// - Lambdas that capture nothing are allocated once, the first time they run,
//   and then reused by the compiler. Mark them `static` so a capture by
//   mistake is a compile error.
// - A lambda that needs a value from outside takes it as a state argument
//   instead of capturing it: Where(min, static (min, x) => x > min).
//
// - Where speed matters, the test or conversion can be a struct instead of
//   a lambda (ISeqPredicate, ISeqSelector): its Invoke is called directly,
//   and with every MoveNext inlined the whole query compiles to one loop, as
//   fast as one written by hand. Its fields hold what a lambda would capture.
//
// Queries start from a span (arrays included), a string's chars, a List<T>, a
// Dictionary (or its Keys or Values), a HashSet, a Queue, a Stack, a BitArray,
// an ArenaList<T> (AsQuery) or Seq.Range. The generic .NET collections are
// read as .NET reads them: changing one while a query runs throws, as foreach
// over it does. A BitArray is read by index (its enumerator would box each
// bit).
//
// A query starts from AsQuery(). On a span (and so an array), a string and
// .NET's collections, Where, Select and AsParallel are left to .NET's LINQ and
// PLINQ: these would win over Enumerable's (a closer type, or C# 14's array to
// span conversion), and code using System.Linq on .NET would then get a Query,
// with no OrderBy or ToList(), and stop compiling. Query syntax works too:
// `from x in numbers.AsQuery() where x > 2 select x`.
// ToList(arena) is the way to keep results.
//
// Like .NET's, the operators take shortcuts where the source allows: Count of
// a span, list or range (Skip and Take included) is known without reading the
// items, Skip over them jumps instead of reading, and ToList sizes its list
// once. A lambda never runs fewer times than on .NET: Select still runs its
// selector for every item Count counts, and Where runs for every item, but
// Select doesn't run for items that Skip jumps over, as on .NET. Sum of ints
// and longs throws an OverflowException when it doesn't fit, as on .NET.
// Straight over a span or a list, Sum, Min and Max use vector instructions
// (SeqSimd.cs), Sum in the same lanes as .NET, so it overflows where .NET's
// does: a running total that overflows inside one lane, not across them.
//
// GroupBy has to collect every item before it can answer, so it takes an
// arena, like ToList, and builds the groups there: a list of (key, items)
// pairs, in the order the keys first appear. It's freed with the arena. Keys
// are compared by their bytes, as in Dict. Query syntax's `group ... by` can't
// pass an arena, so call GroupBy as a method.
//
// A query reads its span as it runs, so the span must stay valid until it
// ends, and a query can't be stored in a field (it's a ref struct).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

/// <summary>A source of items for a <see cref="Query{T, TSource}"/>, read one at a time.</summary>
public interface ISeqSource<T>
{
    /// <summary>Moves to the next item; false at the end.</summary>
    bool MoveNext();

    /// <summary>The item MoveNext moved to.</summary>
    T Current { get; }

    /// <summary>
    /// The number of items left, if the source knows it without reading them
    /// or running a lambda (a span, a list, a range, and Skip or Take on
    /// those); false if it doesn't.
    /// </summary>
    bool TryGetCount(out int count);

    /// <summary>
    /// Moves past the next <paramref name="count"/> items (or to the end)
    /// without reading them, if the source can do that without running a
    /// lambda; false, having moved nowhere, if it can't.
    /// </summary>
    bool TrySkip(int count);

    /// <summary>
    /// The items left, as a span, if the source is one: a span or a list,
    /// the sources whose Sum .NET adds in vector lanes (see SeqSimd); false
    /// for any other, Skip and Take included, as on .NET.
    /// </summary>
    bool TryGetSpan(out ReadOnlySpan<T> span);
}

/// <summary>
/// A test for <see cref="Query{T, TSource}.Where{TPredicate}(TPredicate)"/>,
/// written as a struct instead of a lambda so the compiler can put it inside
/// the query's loop. Its fields hold what a lambda would capture.
/// </summary>
public interface ISeqPredicate<T>
{
    /// <summary>Whether the query keeps <paramref name="item"/>.</summary>
    bool Invoke(T item);
}

/// <summary>
/// A conversion for <see cref="Query{T, TSource}.Select{TSelector, TResult}(TSelector)"/>,
/// written as a struct instead of a lambda so the compiler can put it inside
/// the query's loop. Its fields hold what a lambda would capture.
/// </summary>
public interface ISeqSelector<T, TResult>
{
    /// <summary>What <paramref name="item"/> becomes.</summary>
    TResult Invoke(T item);
}

/// <summary>A query: a chain of operators over a source. Build one with <see cref="Seq"/>.</summary>
public ref struct Query<T, TSource> where TSource : ISeqSource<T>, allows ref struct
{
    TSource _source;

    internal Query(TSource source)
    {
        _source = source;
    }

    // The source, for AsParallel on a query straight from AsQuery (SeqParallel.cs).
    internal readonly TSource Source => _source;

    /// <summary>The items <paramref name="predicate"/> accepts.</summary>
    public Query<T, WhereSource<T, TSource>> Where(Func<T, bool> predicate)
        => new(new WhereSource<T, TSource>(_source, predicate));

    /// <summary>The items <paramref name="predicate"/> accepts, with <paramref name="state"/> passed to it instead of captured.</summary>
    public Query<T, WhereSource<T, TState, TSource>> Where<TState>(TState state, Func<TState, T, bool> predicate)
        => new(new WhereSource<T, TState, TSource>(_source, state, predicate));

    /// <summary>Each item turned into another by <paramref name="selector"/>.</summary>
    public Query<TResult, SelectSource<T, TResult, TSource>> Select<TResult>(Func<T, TResult> selector)
        => new(new SelectSource<T, TResult, TSource>(_source, selector));

    /// <summary>Each item turned into another by <paramref name="selector"/>, with <paramref name="state"/> passed to it instead of captured.</summary>
    public Query<TResult, SelectSource<T, TResult, TState, TSource>> Select<TState, TResult>(TState state, Func<TState, T, TResult> selector)
        => new(new SelectSource<T, TResult, TState, TSource>(_source, state, selector));

    /// <summary>The items <paramref name="predicate"/> accepts, with a struct instead of a lambda: see <see cref="ISeqPredicate{T}"/>.</summary>
    public Query<T, WhereStructSource<T, TPredicate, TSource>> Where<TPredicate>(TPredicate predicate)
        where TPredicate : struct, ISeqPredicate<T>, allows ref struct
        => new(new WhereStructSource<T, TPredicate, TSource>(_source, predicate));

    /// <summary>
    /// Each item turned into another by <paramref name="selector"/>, a struct
    /// instead of a lambda: see <see cref="ISeqSelector{T, TResult}"/>. C#
    /// can't infer TResult from the struct, so name both: Select&lt;Square, long&gt;(new()).
    /// </summary>
    public Query<TResult, SelectStructSource<T, TResult, TSelector, TSource>> Select<TSelector, TResult>(TSelector selector)
        where TSelector : struct, ISeqSelector<T, TResult>, allows ref struct
        => new(new SelectStructSource<T, TResult, TSelector, TSource>(_source, selector));

    /// <summary>The first <paramref name="count"/> items.</summary>
    public Query<T, TakeSource<T, TSource>> Take(int count)
        => new(new TakeSource<T, TSource>(_source, count));

    /// <summary>All but the first <paramref name="count"/> items.</summary>
    public Query<T, SkipSource<T, TSource>> Skip(int count)
        => new(new SkipSource<T, TSource>(_source, count));

    /// <summary>The number of items.</summary>
    public int Count()
    {
        // A span, list or range answers at once. Select doesn't: .NET runs
        // its selector for every item even when counting.
        if (_source.TryGetCount(out int count))
            return count;
        count = 0;
        while (_source.MoveNext())
            count++;
        return count;
    }

    /// <summary>The number of items, if it's known without reading them or running a lambda: see <see cref="ISeqSource{T}.TryGetCount"/>.</summary>
    public bool TryGetCount(out int count) => _source.TryGetCount(out count);

    internal bool TryGetSpan(out ReadOnlySpan<T> span) => _source.TryGetSpan(out span);

    /// <summary>Whether there is at least one item.</summary>
    public bool Any() => _source.MoveNext();

    /// <summary>Whether <paramref name="predicate"/> accepts at least one item.</summary>
    public bool Any(Func<T, bool> predicate)
    {
        while (_source.MoveNext())
        {
            if (predicate(_source.Current))
                return true;
        }
        return false;
    }

    /// <summary>Whether <paramref name="predicate"/> accepts every item (true when there are none).</summary>
    public bool All(Func<T, bool> predicate)
    {
        while (_source.MoveNext())
        {
            if (!predicate(_source.Current))
                return false;
        }
        return true;
    }

    /// <summary>The first item, if there is one.</summary>
    public bool TryFirst(out T item)
    {
        if (_source.MoveNext())
        {
            item = _source.Current;
            return true;
        }
        item = default;
        return false;
    }

    /// <summary>Combines the items, starting from <paramref name="seed"/>: Aggregate(0, static (sum, x) => sum + x).</summary>
    public TAccumulate Aggregate<TAccumulate>(TAccumulate seed, Func<TAccumulate, T, TAccumulate> combine)
    {
        TAccumulate result = seed;
        while (_source.MoveNext())
            result = combine(result, _source.Current);
        return result;
    }

    /// <summary>Runs the query in a foreach loop.</summary>
    public Query<T, TSource> GetEnumerator() => this;

    /// <summary>For foreach.</summary>
    public bool MoveNext() => _source.MoveNext();

    /// <summary>For foreach.</summary>
    public T Current => _source.Current;
}

/// <summary>Starting points for queries, and the operators that need a particular item type.</summary>
public static partial class Seq
{
    /// <summary>A query over <paramref name="span"/>.</summary>
    public static Query<T, SpanSource<T>> AsQuery<T>(this ReadOnlySpan<T> span)
        => new(new SpanSource<T>(span));

    // No Where or Select on a span: they'd catch arrays (C# 14 converts an
    // array to a span for an extension) ahead of .NET's Enumerable, so a
    // query over a span or an array starts from AsQuery() (see the top).

    /// <summary>A query over the items of <paramref name="list"/>, read with Get, so adding to the list while the query runs is safe.</summary>
    public static Query<T, ArenaListSource<T>> AsQuery<T>(this ArenaList<T> list) where T : unmanaged
        => new(new ArenaListSource<T>(list));

    /// <summary>
    /// A query over the items of <paramref name="list"/>, read with its
    /// enumerator: as on .NET, changing the list while the query runs throws
    /// an InvalidOperationException.
    /// </summary>
    public static Query<T, ListSource<T>> AsQuery<T>(this List<T> list)
        => new(new ListSource<T>(list));

    // The other collections: read with their enumerators (CollectionSource),
    // with the same Where and Select shortcuts as a span or a List.

    /// <summary>A query over the pairs of <paramref name="dictionary"/>, read with its enumerator: changing it while the query runs throws, as on .NET.</summary>
    public static Query<KeyValuePair<TKey, TValue>, CollectionSource<KeyValuePair<TKey, TValue>, Dictionary<TKey, TValue>, Dictionary<TKey, TValue>.Enumerator>> AsQuery<TKey, TValue>(this Dictionary<TKey, TValue> dictionary)
    {
        if (dictionary == null)
            throw new ArgumentNullException("source");
        return new(new CollectionSource<KeyValuePair<TKey, TValue>, Dictionary<TKey, TValue>, Dictionary<TKey, TValue>.Enumerator>(dictionary, dictionary.GetEnumerator()));
    }

    /// <summary>A query over the keys in <paramref name="keys"/>, read with its enumerator: changing it while the query runs throws, as on .NET.</summary>
    public static Query<TKey, CollectionSource<TKey, Dictionary<TKey, TValue>.KeyCollection, Dictionary<TKey, TValue>.KeyCollection.Enumerator>> AsQuery<TKey, TValue>(this Dictionary<TKey, TValue>.KeyCollection keys)
    {
        if (keys == null)
            throw new ArgumentNullException("source");
        return new(new CollectionSource<TKey, Dictionary<TKey, TValue>.KeyCollection, Dictionary<TKey, TValue>.KeyCollection.Enumerator>(keys, keys.GetEnumerator()));
    }

    /// <summary>A query over the values in <paramref name="values"/>, read with its enumerator: changing it while the query runs throws, as on .NET.</summary>
    public static Query<TValue, CollectionSource<TValue, Dictionary<TKey, TValue>.ValueCollection, Dictionary<TKey, TValue>.ValueCollection.Enumerator>> AsQuery<TKey, TValue>(this Dictionary<TKey, TValue>.ValueCollection values)
    {
        if (values == null)
            throw new ArgumentNullException("source");
        return new(new CollectionSource<TValue, Dictionary<TKey, TValue>.ValueCollection, Dictionary<TKey, TValue>.ValueCollection.Enumerator>(values, values.GetEnumerator()));
    }

    /// <summary>A query over the items of <paramref name="set"/>, read with its enumerator: changing it while the query runs throws, as on .NET.</summary>
    public static Query<T, CollectionSource<T, HashSet<T>, HashSet<T>.Enumerator>> AsQuery<T>(this HashSet<T> set)
    {
        if (set == null)
            throw new ArgumentNullException("source");
        return new(new CollectionSource<T, HashSet<T>, HashSet<T>.Enumerator>(set, set.GetEnumerator()));
    }

    /// <summary>A query over the items of <paramref name="queue"/>, read with its enumerator: changing it while the query runs throws, as on .NET.</summary>
    public static Query<T, CollectionSource<T, Queue<T>, Queue<T>.Enumerator>> AsQuery<T>(this Queue<T> queue)
    {
        if (queue == null)
            throw new ArgumentNullException("source");
        return new(new CollectionSource<T, Queue<T>, Queue<T>.Enumerator>(queue, queue.GetEnumerator()));
    }

    /// <summary>A query over the items of <paramref name="stack"/>, read with its enumerator: changing it while the query runs throws, as on .NET.</summary>
    public static Query<T, CollectionSource<T, Stack<T>, Stack<T>.Enumerator>> AsQuery<T>(this Stack<T> stack)
    {
        if (stack == null)
            throw new ArgumentNullException("source");
        return new(new CollectionSource<T, Stack<T>, Stack<T>.Enumerator>(stack, stack.GetEnumerator()));
    }

    /// <summary>
    /// A query over the bits of <paramref name="bits"/>, read by index (its
    /// enumerator would box each bit). .NET's LINQ reads them through
    /// bits.Cast&lt;bool&gt;(), with the same results.
    /// </summary>
    public static Query<bool, BitArraySource> AsQuery(this BitArray bits)
    {
        if (bits == null)
            throw new ArgumentNullException("source");
        return new(new BitArraySource(bits, 0, int.MaxValue));
    }

    /// <summary>The bits of <paramref name="bits"/> that <paramref name="predicate"/> accepts.</summary>
    public static Query<bool, WhereSource<bool, BitArraySource>> Where(this BitArray bits, Func<bool, bool> predicate)
        => bits.AsQuery().Where(predicate);

    /// <summary>The bits of <paramref name="bits"/> that <paramref name="predicate"/> accepts, with <paramref name="state"/> passed to it.</summary>
    public static Query<bool, WhereSource<bool, TState, BitArraySource>> Where<TState>(this BitArray bits, TState state, Func<TState, bool, bool> predicate)
        => bits.AsQuery().Where(state, predicate);

    /// <summary>Each bit of <paramref name="bits"/> turned into another value by <paramref name="selector"/>.</summary>
    public static Query<TResult, SelectSource<bool, TResult, BitArraySource>> Select<TResult>(this BitArray bits, Func<bool, TResult> selector)
        => bits.AsQuery().Select(selector);

    /// <summary>Each bit of <paramref name="bits"/> turned into another value by <paramref name="selector"/>, with <paramref name="state"/> passed to it.</summary>
    public static Query<TResult, SelectSource<bool, TResult, TState, BitArraySource>> Select<TState, TResult>(this BitArray bits, TState state, Func<TState, bool, TResult> selector)
        => bits.AsQuery().Select(state, selector);

    /// <summary>The bits of <paramref name="bits"/> that <paramref name="predicate"/>, a struct, accepts.</summary>
    public static Query<bool, WhereStructSource<bool, TPredicate, BitArraySource>> Where<TPredicate>(this BitArray bits, TPredicate predicate)
        where TPredicate : struct, ISeqPredicate<bool>, allows ref struct
        => bits.AsQuery().Where(predicate);

    // A string's chars, over its span, so a query straight over it gets
    // vectors. A null string throws, as .NET's LINQ does.

    /// <summary>A query over the chars of <paramref name="text"/>.</summary>
    public static Query<char, SpanSource<char>> AsQuery(this string text)
        => NotNullText(text).AsSpan().AsQuery();

    internal static string NotNullText(string text)
    {
        if (text == null)
            throw new ArgumentNullException("source");
        return text;
    }

    /// <summary>The <paramref name="count"/> numbers from <paramref name="start"/> up.</summary>
    public static Query<int, RangeSource> Range(int start, int count)
    {
        // As .NET: no negative count, and no numbers past int.MaxValue.
        if (count < 0 || (long)start + count - 1 > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(count));
        return new(new RangeSource(start, count));
    }

    /// <summary>The sum of the items. Throws an OverflowException if it doesn't fit in an int, as .NET's Sum does.</summary>
    public static int Sum<TSource>(this Query<int, TSource> query) where TSource : ISeqSource<int>, allows ref struct
    {
        // Straight over a span, in vector lanes as on .NET (SeqSimd).
        if (query.TryGetSpan(out ReadOnlySpan<int> span))
            return SeqSimd.SumInts(span);
        int sum = 0;
        foreach (int item in query)
        {
            int next = sum + item;
            // Overflow: both inputs have the same sign and the result doesn't.
            if (((sum ^ next) & (item ^ next)) < 0)
                ThrowOverflow();
            sum = next;
        }
        return sum;
    }

    /// <summary>The sum of the items. Throws an OverflowException if it doesn't fit in a long, as .NET's Sum does.</summary>
    public static long Sum<TSource>(this Query<long, TSource> query) where TSource : ISeqSource<long>, allows ref struct
    {
        if (query.TryGetSpan(out ReadOnlySpan<long> span))
            return SeqSimd.SumLongs(span);
        long sum = 0;
        foreach (long item in query)
        {
            long next = sum + item;
            if (((sum ^ next) & (item ^ next)) < 0)
                ThrowOverflow();
            sum = next;
        }
        return sum;
    }

    // The items left in a source whose position is `at` (one before the
    // next item; it starts one before the first) and which ends before `end`.
    internal static int Left(int end, int at) => at >= end - 1 ? 0 : end - 1 - at;

    // A throw, not `checked`: zerocore ends the program on a checked
    // overflow, but a throw can be caught by Catch.Run, as on .NET.
    internal static void ThrowOverflow() => throw new OverflowException("Arithmetic operation resulted in an overflow.");

    internal static void ThrowNoElements() => throw new InvalidOperationException("Sequence contains no elements.");

    /// <summary>The sum of the items.</summary>
    public static double Sum<TSource>(this Query<double, TSource> query) where TSource : ISeqSource<double>, allows ref struct
    {
        double sum = 0;
        foreach (double item in query)
            sum += item;
        return sum;
    }

    /// <summary>The smallest item. Throws an InvalidOperationException if there are none, as .NET's Min does.</summary>
    public static int Min<TSource>(this Query<int, TSource> query) where TSource : ISeqSource<int>, allows ref struct
    {
        if (query.TryGetSpan(out ReadOnlySpan<int> span))
            return SeqSimd.MinInts(span);
        if (!query.MoveNext())
            ThrowNoElements();
        int min = query.Current;
        while (query.MoveNext())
            min = Math.Min(min, query.Current);
        return min;
    }

    /// <summary>The largest item. Throws an InvalidOperationException if there are none, as .NET's Max does.</summary>
    public static int Max<TSource>(this Query<int, TSource> query) where TSource : ISeqSource<int>, allows ref struct
    {
        if (query.TryGetSpan(out ReadOnlySpan<int> span))
            return SeqSimd.MaxInts(span);
        if (!query.MoveNext())
            ThrowNoElements();
        int max = query.Current;
        while (query.MoveNext())
            max = Math.Max(max, query.Current);
        return max;
    }

    /// <summary>The smallest item. Throws an InvalidOperationException if there are none, as .NET's Min does.</summary>
    public static long Min<TSource>(this Query<long, TSource> query) where TSource : ISeqSource<long>, allows ref struct
    {
        if (query.TryGetSpan(out ReadOnlySpan<long> span))
            return SeqSimd.MinLongs(span);
        if (!query.MoveNext())
            ThrowNoElements();
        long min = query.Current;
        while (query.MoveNext())
            min = Math.Min(min, query.Current);
        return min;
    }

    /// <summary>The largest item. Throws an InvalidOperationException if there are none, as .NET's Max does.</summary>
    public static long Max<TSource>(this Query<long, TSource> query) where TSource : ISeqSource<long>, allows ref struct
    {
        if (query.TryGetSpan(out ReadOnlySpan<long> span))
            return SeqSimd.MaxLongs(span);
        if (!query.MoveNext())
            ThrowNoElements();
        long max = query.Current;
        while (query.MoveNext())
            max = Math.Max(max, query.Current);
        return max;
    }

    /// <summary>
    /// The smallest item; NaN if any item is NaN, as on .NET, which orders
    /// NaN below every number. Throws an InvalidOperationException if there are none.
    /// </summary>
    public static double Min<TSource>(this Query<double, TSource> query) where TSource : ISeqSource<double>, allows ref struct
    {
        if (!query.MoveNext())
            ThrowNoElements();
        double min = query.Current;
        if (double.IsNaN(min))
            return min;
        while (query.MoveNext())
        {
            double x = query.Current;
            if (x < min)
                min = x;
            else if (double.IsNaN(x))
                return x;
        }
        return min;
    }

    /// <summary>
    /// The largest item, leaving out NaN unless every item is NaN, as on
    /// .NET. Throws an InvalidOperationException if there are none.
    /// </summary>
    public static double Max<TSource>(this Query<double, TSource> query) where TSource : ISeqSource<double>, allows ref struct
    {
        if (!query.MoveNext())
            ThrowNoElements();
        double max = query.Current;
        while (double.IsNaN(max))
        {
            if (!query.MoveNext())
                return max;
            max = query.Current;
        }
        while (query.MoveNext())
        {
            double x = query.Current;
            if (x > max)
                max = x;
        }
        return max;
    }

    /// <summary>
    /// The items grouped by the key <paramref name="keySelector"/> gives each,
    /// as a list in <paramref name="arena"/> with one <see cref="Group{TKey, T}"/>
    /// per key, in the order the keys first appear. A not-created list if the
    /// arena is out of memory.
    /// </summary>
    public static ArenaList<Group<TKey, T>> GroupBy<T, TKey, TSource>(this Query<T, TSource> query, Arena arena, Func<T, TKey> keySelector)
        where T : unmanaged where TKey : unmanaged where TSource : ISeqSource<T>, allows ref struct
    {
        ArenaList<Group<TKey, T>> groups = ArenaList<Group<TKey, T>>.Create(arena);
        Dict<TKey, int> indexOf = Dict<TKey, int>.Create(arena);
        foreach (T item in query)
        {
            TKey key = keySelector(item);
            if (!indexOf.TryGet(key, out int index))
            {
                index = groups.Count;
                Group<TKey, T> group = new() { Key = key, Items = ArenaList<T>.Create(arena, 4) };
                if (!groups.Add(group) || !indexOf.Set(key, index))
                    return default;
            }
            if (!groups.Get(index).Items.Add(item))
                return default;
        }
        return groups;
    }

    /// <summary>The items of <paramref name="span"/> grouped by key; see the other GroupBy.</summary>
    public static ArenaList<Group<TKey, T>> GroupBy<T, TKey>(this ReadOnlySpan<T> span, Arena arena, Func<T, TKey> keySelector)
        where T : unmanaged where TKey : unmanaged
        => span.AsQuery().GroupBy(arena, keySelector);

    /// <summary>The items in a new list in <paramref name="arena"/> (a not-created list if it is out of memory).</summary>
    public static ArenaList<T> ToList<T, TSource>(this Query<T, TSource> query, Arena arena) where T : unmanaged where TSource : ISeqSource<T>, allows ref struct
    {
        // When the count is known, the list is made the right size at once.
        ArenaList<T> list = query.TryGetCount(out int count) && count > 0
            ? ArenaList<T>.Create(arena, count)
            : ArenaList<T>.Create(arena);
        foreach (T item in query)
        {
            if (!list.Add(item))
                return default;
        }
        return list;
    }
}

/// <summary>One group from GroupBy: a key, and the items that have it, in their original order.</summary>
public struct Group<TKey, T> where TKey : unmanaged where T : unmanaged
{
    /// <summary>The key these items share.</summary>
    public TKey Key;

    /// <summary>The items, in the arena GroupBy was given.</summary>
    public ArenaList<T> Items;
}

/// <summary>The items of an ArenaList, in order, read with Get.</summary>
public struct ArenaListSource<T> : ISeqSource<T> where T : unmanaged
{
    readonly ArenaList<T> _list;
    int _index;

    internal ArenaListSource(ArenaList<T> list)
    {
        _list = list;
        _index = -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext() => ++_index < _list.Count;
    public T Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _list.Get(_index);
    }

    public bool TryGetSpan(out ReadOnlySpan<T> span)
    {
        int left = Seq.Left(_list.Count, _index);
        // SAFETY: the span is read at once by the operator that asked for
        // it (Sum, Min or Max), which runs no code of the caller's, so
        // nothing can add to the list or reset its arena meanwhile.
        unsafe { span = _list.AsSpan().Slice(_list.Count - left, left); }
        return true;
    }

    public bool TryGetCount(out int count)
    {
        count = Seq.Left(_list.Count, _index);
        return true;
    }

    public bool TrySkip(int count)
    {
        _index += Math.Min(count, Seq.Left(_list.Count, _index));
        return true;
    }
}

/// <summary>
/// The items of a List, in order, read with the list's enumerator, so a
/// change to the list stops the query with .NET's InvalidOperationException.
/// </summary>
public struct ListSource<T> : ISeqSource<T>
{
    readonly List<T> _list;
    List<T>.Enumerator _items;
    int _read;

    internal List<T> List => _list; // for AsParallel

    internal ListSource(List<T> list)
    {
        if (list == null)
            throw new ArgumentNullException("source");
        _list = list;
        _items = list.GetEnumerator();
        _read = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        if (!_items.MoveNext())
            return false;
        _read++;
        return true;
    }

    public T Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _items.Current;
    }

    // As .NET's Sum, Min and Max over a List: its array, not checked for
    // changes, since they run none of the caller's code while they read.
    public bool TryGetSpan(out ReadOnlySpan<T> span)
    {
        ReadOnlySpan<T> all = CollectionsMarshal.AsSpan(_list);
        span = all.Slice(Math.Min(_read, all.Length));
        return true;
    }

    public bool TryGetCount(out int count)
    {
        count = Math.Max(_list.Count - _read, 0);
        return true;
    }

    // Past the items through the enumerator, keeping its check for changes,
    // but running no lambda on them: Skip over a Select doesn't run the
    // selector for the items it skips, as on .NET.
    public bool TrySkip(int count)
    {
        while (count-- > 0 && _items.MoveNext())
            _read++;
        return true;
    }
}

/// <summary>
/// The items of a collection that can only be enumerated (a Dictionary, its
/// Keys or Values, a HashSet, a Queue, a Stack), read with its enumerator, so
/// a change to it stops the query with .NET's InvalidOperationException.
/// </summary>
public struct CollectionSource<T, TCollection, TEnumerator> : ISeqSource<T>
    where TCollection : class, IReadOnlyCollection<T>
    where TEnumerator : struct, IEnumerator<T>
{
    readonly TCollection _collection;
    TEnumerator _items;
    int _read;

    internal TCollection Collection => _collection; // for AsParallel
    internal TEnumerator Items => _items;

    internal CollectionSource(TCollection collection, TEnumerator items)
    {
        _collection = collection;
        _items = items;
        _read = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        if (!_items.MoveNext())
            return false;
        _read++;
        return true;
    }

    public T Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _items.Current;
    }

    public bool TryGetSpan(out ReadOnlySpan<T> span)
    {
        span = default;
        return false;
    }

    // The collection's Count, as .NET's Count() of one.
    public bool TryGetCount(out int count)
    {
        count = Math.Max(_collection.Count - _read, 0);
        return true;
    }

    // As on .NET, Skip over a Select of one of these runs the selector for
    // the items it skips (unlike over a List), so Skip moves item by item.
    public bool TrySkip(int count) => false;
}

/// <summary>
/// The bits of a BitArray, in order, read with Get. Each read checks the
/// index against the array's Length then, so a bit set meanwhile is read as
/// it is, and a shorter array ends the query early.
/// </summary>
public struct BitArraySource : ISeqSource<bool>
{
    readonly BitArray _bits;
    readonly int _end; // int.MaxValue: up to the array's Length

    internal BitArray Bits => _bits; // for AsParallel
    int _index;

    internal BitArraySource(BitArray bits, int start, int end)
    {
        _bits = bits;
        _index = start - 1;
        _end = end;
    }

    int End => Math.Min(_end, _bits.Length);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext() => ++_index < End;

    public bool Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _bits.Get(_index);
    }

    public bool TryGetSpan(out ReadOnlySpan<bool> span)
    {
        span = default;
        return false;
    }

    // The array's Count, as .NET's Count() of bits.Cast<bool>().
    public bool TryGetCount(out int count)
    {
        count = Math.Max(End - (_index + 1), 0);
        return true;
    }

    // As .NET 11's bits.Cast<bool>(): Skip over a Select doesn't run the
    // selector for the bits it skips.
    public bool TrySkip(int count)
    {
        _index += Math.Min(count, Math.Max(End - (_index + 1), 0));
        return true;
    }
}

/// <summary>The items of a span, in order.</summary>
public ref struct SpanSource<T> : ISeqSource<T>
{
    readonly ReadOnlySpan<T> _span;
    int _index;

    internal SpanSource(ReadOnlySpan<T> span)
    {
        _span = span;
        _index = -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext() => ++_index < _span.Length;
    public T Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _span[_index];
    }

    public bool TryGetSpan(out ReadOnlySpan<T> span)
    {
        int left = Seq.Left(_span.Length, _index);
        span = _span.Slice(_span.Length - left, left);
        return true;
    }

    public bool TryGetCount(out int count)
    {
        count = Seq.Left(_span.Length, _index);
        return true;
    }

    public bool TrySkip(int count)
    {
        _index += Math.Min(count, Seq.Left(_span.Length, _index));
        return true;
    }
}

/// <summary>Consecutive numbers.</summary>
public struct RangeSource : ISeqSource<int>
{
    int _current;
    int _left; // numbers not yet moved to

    // Range has checked that start + count - 1 fits in an int; counting
    // down, not up to an end, works up to int.MaxValue itself.
    internal RangeSource(int start, int count)
    {
        _current = unchecked(start - 1);
        _left = count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        if (_left <= 0)
            return false;
        _left--;
        _current = unchecked(_current + 1);
        return true;
    }

    public int Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _current;
    }

    public bool TryGetSpan(out ReadOnlySpan<int> span)
    {
        span = default;
        return false;
    }

    public bool TryGetCount(out int count)
    {
        count = _left;
        return true;
    }

    public bool TrySkip(int count)
    {
        int skip = Math.Min(count, _left);
        _left -= skip;
        _current = unchecked(_current + skip);
        return true;
    }
}

/// <summary>Where's source.</summary>
public ref struct WhereSource<T, TSource> : ISeqSource<T> where TSource : ISeqSource<T>, allows ref struct
{
    TSource _source;
    readonly Func<T, bool> _predicate;

    internal WhereSource(TSource source, Func<T, bool> predicate)
    {
        _source = source;
        _predicate = predicate;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        while (_source.MoveNext())
        {
            if (_predicate(_source.Current))
                return true;
        }
        return false;
    }

    public T Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _source.Current;
    }

    // Which items are left depends on the predicate, which has to run.
    public bool TryGetSpan(out ReadOnlySpan<T> span)
    {
        span = default;
        return false;
    }

    public bool TryGetCount(out int count)
    {
        count = 0;
        return false;
    }

    public bool TrySkip(int count) => false;
}

/// <summary>Where's source, with state.</summary>
public ref struct WhereSource<T, TState, TSource> : ISeqSource<T> where TSource : ISeqSource<T>, allows ref struct
{
    TSource _source;
    readonly TState _state;
    readonly Func<TState, T, bool> _predicate;

    internal WhereSource(TSource source, TState state, Func<TState, T, bool> predicate)
    {
        _source = source;
        _state = state;
        _predicate = predicate;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        while (_source.MoveNext())
        {
            if (_predicate(_state, _source.Current))
                return true;
        }
        return false;
    }

    public T Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _source.Current;
    }

    // Which items are left depends on the predicate, which has to run.
    public bool TryGetSpan(out ReadOnlySpan<T> span)
    {
        span = default;
        return false;
    }

    public bool TryGetCount(out int count)
    {
        count = 0;
        return false;
    }

    public bool TrySkip(int count) => false;
}

/// <summary>Select's source.</summary>
public ref struct SelectSource<T, TResult, TSource> : ISeqSource<TResult> where TSource : ISeqSource<T>, allows ref struct
{
    TSource _source;
    readonly Func<T, TResult> _selector;
    TResult _current;

    internal SelectSource(TSource source, Func<T, TResult> selector)
    {
        _source = source;
        _selector = selector;
        _current = default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        if (!_source.MoveNext())
            return false;
        _current = _selector(_source.Current);
        return true;
    }

    public TResult Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _current;
    }

    // .NET runs the selector for every item even to count them.
    public bool TryGetSpan(out ReadOnlySpan<TResult> span)
    {
        span = default;
        return false;
    }

    public bool TryGetCount(out int count)
    {
        count = 0;
        return false;
    }

    // .NET skips over a Select without running the selector for the skipped
    // items, when what's under it can skip (an array, a list, a range).
    public bool TrySkip(int count) => _source.TrySkip(count);
}

/// <summary>Select's source, with state.</summary>
public ref struct SelectSource<T, TResult, TState, TSource> : ISeqSource<TResult> where TSource : ISeqSource<T>, allows ref struct
{
    TSource _source;
    readonly TState _state;
    readonly Func<TState, T, TResult> _selector;
    TResult _current;

    internal SelectSource(TSource source, TState state, Func<TState, T, TResult> selector)
    {
        _source = source;
        _state = state;
        _selector = selector;
        _current = default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        if (!_source.MoveNext())
            return false;
        _current = _selector(_state, _source.Current);
        return true;
    }

    public TResult Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _current;
    }

    // .NET runs the selector for every item even to count them.
    public bool TryGetSpan(out ReadOnlySpan<TResult> span)
    {
        span = default;
        return false;
    }

    public bool TryGetCount(out int count)
    {
        count = 0;
        return false;
    }

    // .NET skips over a Select without running the selector for the skipped
    // items, when what's under it can skip (an array, a list, a range).
    public bool TrySkip(int count) => _source.TrySkip(count);
}

/// <summary>Where's source, with a struct predicate.</summary>
public ref struct WhereStructSource<T, TPredicate, TSource> : ISeqSource<T>
    where TPredicate : struct, ISeqPredicate<T>, allows ref struct
    where TSource : ISeqSource<T>, allows ref struct
{
    TSource _source;
    TPredicate _predicate; // not readonly: a call on a readonly field would copy it each time

    internal WhereStructSource(TSource source, TPredicate predicate)
    {
        _source = source;
        _predicate = predicate;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        while (_source.MoveNext())
        {
            if (_predicate.Invoke(_source.Current))
                return true;
        }
        return false;
    }

    public T Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _source.Current;
    }

    public bool TryGetSpan(out ReadOnlySpan<T> span)
    {
        span = default;
        return false;
    }

    public bool TryGetCount(out int count)
    {
        count = 0;
        return false;
    }

    public bool TrySkip(int count) => false;
}

/// <summary>Select's source, with a struct selector.</summary>
public ref struct SelectStructSource<T, TResult, TSelector, TSource> : ISeqSource<TResult>
    where TSelector : struct, ISeqSelector<T, TResult>, allows ref struct
    where TSource : ISeqSource<T>, allows ref struct
{
    TSource _source;
    TSelector _selector; // not readonly, as in WhereStructSource
    TResult _current;

    internal SelectStructSource(TSource source, TSelector selector)
    {
        _source = source;
        _selector = selector;
        _current = default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        if (!_source.MoveNext())
            return false;
        _current = _selector.Invoke(_source.Current);
        return true;
    }

    public TResult Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _current;
    }

    // As SelectSource: the selector runs for every item counted, not for
    // the items Skip jumps over.
    public bool TryGetSpan(out ReadOnlySpan<TResult> span)
    {
        span = default;
        return false;
    }

    public bool TryGetCount(out int count)
    {
        count = 0;
        return false;
    }

    public bool TrySkip(int count) => _source.TrySkip(count);
}

/// <summary>Take's source.</summary>
public ref struct TakeSource<T, TSource> : ISeqSource<T> where TSource : ISeqSource<T>, allows ref struct
{
    TSource _source;
    int _left;

    internal TakeSource(TSource source, int count)
    {
        _source = source;
        _left = count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        if (_left <= 0)
            return false;
        _left--;
        return _source.MoveNext();
    }

    public T Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _source.Current;
    }

    public bool TryGetSpan(out ReadOnlySpan<T> span)
    {
        span = default;
        return false;
    }

    public bool TryGetCount(out int count)
    {
        if (!_source.TryGetCount(out count))
            return false;
        if (count > _left)
            count = _left < 0 ? 0 : _left;
        return true;
    }

    public bool TrySkip(int count)
    {
        if (_left <= 0)
            return true;
        if (!_source.TrySkip(Math.Min(count, _left)))
            return false;
        _left = count >= _left ? 0 : _left - count;
        return true;
    }
}

/// <summary>Skip's source.</summary>
public ref struct SkipSource<T, TSource> : ISeqSource<T> where TSource : ISeqSource<T>, allows ref struct
{
    TSource _source;
    int _skip;

    internal SkipSource(TSource source, int count)
    {
        _source = source;
        _skip = count < 0 ? 0 : count; // as .NET: a negative count skips none
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool MoveNext()
    {
        // Over a span, list or range (Select included), in one step.
        if (_skip > 0 && _source.TrySkip(_skip))
            _skip = 0;
        while (_skip > 0)
        {
            _skip--;
            if (!_source.MoveNext())
                return false;
        }
        return _source.MoveNext();
    }

    public T Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _source.Current;
    }

    public bool TryGetSpan(out ReadOnlySpan<T> span)
    {
        span = default;
        return false;
    }

    public bool TryGetCount(out int count)
    {
        if (!_source.TryGetCount(out count))
            return false;
        count = count > _skip ? count - _skip : 0;
        return true;
    }

    public bool TrySkip(int count)
    {
        if (_skip > 0)
        {
            if (!_source.TrySkip(_skip))
                return false;
            _skip = 0;
        }
        return _source.TrySkip(count);
    }
}
