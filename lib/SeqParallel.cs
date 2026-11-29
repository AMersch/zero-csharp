// AsParallel: a query over a span whose Sum, Count, Min or Max runs on every
// processor at once, as PLINQ's does on .NET.
//
//   long total = orders.AsParallel()
//                      .Where(static o => o.Amount > 100)
//                      .Select(static o => (long)o.Amount)
//                      .Sum();
//
// Where and Select don't run anything: they record the operators. Sum then
// cuts the span into one chunk per processor (at most; a chunk is at least
// MinChunk items), and on each thread runs the same query, built the usual
// way (Seq.cs), over its chunk, so a query straight over a chunk still gets
// SeqSimd's vectors. The results of the chunks are then combined in order:
//
//   span:     [ chunk 0 ][ chunk 1 ][ chunk 2 ][ chunk 3 ]
//   threads:   caller     worker     worker     worker      (Parallel.For)
//   each:      Where -> Select -> Sum over its chunk
//   result:    ((r0 + r1) + r2) + r3
//
// As with PLINQ, the answer can depend on how many chunks there are where the
// order of adding matters: the rounding of a double Sum, and whether an int
// Sum overflows on the way (a running total checks per chunk, then the
// chunks' totals are added, checked). Where order doesn't matter (Count, Min,
// Max, a Sum that fits) it's the answer of the query run in one piece.
//
// The lambdas and struct operators run on several threads at once, so they
// must only read what they share. A throw in one ends the program, as a throw
// in any Parallel.For does (PLINQ would collect it in an AggregateException).
// Where there are no threads (WebAssembly, DOS, UEFI, the C64) or one
// processor, the query runs on the calling thread, in one piece.
//
// Building and running one allocates nothing: the job and the chunks' results
// live on the caller's stack, which outlives the workers, as Parallel.For's
// job does. A program that never calls AsParallel gets none of this.

using System;
using System.Runtime.CompilerServices;

/// <summary>
/// One step of a <see cref="ParallelQuery{TIn, T, TStage}"/>: builds a query
/// over items of type T from one over a chunk of the span, and hands it to the
/// terminal (Sum, Count, ...). Where and Select add one each.
/// </summary>
public interface ISeqStage<TIn, T>
{
    /// <summary>Applies this stage's operators to <paramref name="query"/> and runs <paramref name="terminal"/> on the result.</summary>
    TPartial Run<TSource, TPartial, TTerminal>(Query<TIn, TSource> query, TTerminal terminal)
        where TSource : ISeqSource<TIn>, allows ref struct
        where TPartial : unmanaged
        where TTerminal : ISeqTerminal<T, TPartial>, allows ref struct;
}

/// <summary>What a parallel query ends with: its result over one chunk, and how two chunks' results combine.</summary>
public interface ISeqTerminal<T, TPartial> where TPartial : unmanaged
{
    /// <summary>The result over one chunk's query.</summary>
    TPartial Run<TSource>(Query<T, TSource> query) where TSource : ISeqSource<T>, allows ref struct;

    /// <summary>The result of two chunks, <paramref name="left"/> before <paramref name="right"/>.</summary>
    TPartial Combine(TPartial left, TPartial right);
}

/// <summary>A query whose result is computed on several threads: see <see cref="Seq.AsParallel{T}(ReadOnlySpan{T})"/>.</summary>
public ref struct ParallelQuery<TIn, T, TStage> where TStage : ISeqStage<TIn, T>, allows ref struct
{
    readonly ReadOnlySpan<TIn> _span;
    readonly TStage _stage;

    internal ParallelQuery(ReadOnlySpan<TIn> span, TStage stage)
    {
        _span = span;
        _stage = stage;
    }

    /// <summary>The items <paramref name="predicate"/> accepts. It runs on several threads at once.</summary>
    public ParallelQuery<TIn, T, WhereStage<TIn, T, TStage>> Where(Func<T, bool> predicate)
        => new(_span, new WhereStage<TIn, T, TStage>(_stage, predicate));

    /// <summary>The items <paramref name="predicate"/>, a struct, accepts: see <see cref="ISeqPredicate{T}"/>.</summary>
    public ParallelQuery<TIn, T, WhereStructStage<TIn, T, TPredicate, TStage>> Where<TPredicate>(TPredicate predicate)
        where TPredicate : struct, ISeqPredicate<T>, allows ref struct
        => new(_span, new WhereStructStage<TIn, T, TPredicate, TStage>(_stage, predicate));

    /// <summary>Each item turned into another by <paramref name="selector"/>. It runs on several threads at once.</summary>
    public ParallelQuery<TIn, TResult, SelectStage<TIn, T, TResult, TStage>> Select<TResult>(Func<T, TResult> selector)
        => new(_span, new SelectStage<TIn, T, TResult, TStage>(_stage, selector));

    /// <summary>Each item turned into another by <paramref name="selector"/>, a struct: Select&lt;Square, long&gt;(new()).</summary>
    public ParallelQuery<TIn, TResult, SelectStructStage<TIn, T, TResult, TSelector, TStage>> Select<TSelector, TResult>(TSelector selector)
        where TSelector : struct, ISeqSelector<T, TResult>, allows ref struct
        => new(_span, new SelectStructStage<TIn, T, TResult, TSelector, TStage>(_stage, selector));

    /// <summary>The number of items.</summary>
    public int Count() => Run<int, CountTerminal<T>>(default);

    internal TPartial Run<TPartial, TTerminal>(TTerminal terminal)
        where TPartial : unmanaged
        where TTerminal : ISeqTerminal<T, TPartial>, allows ref struct
        => SeqParallel.Run<TIn, T, TStage, TPartial, TTerminal>(_span, _stage, terminal);
}

/// <summary>A min or max over one chunk, which may have had no items.</summary>
public struct SeqBest<T> where T : unmanaged
{
    /// <summary>Whether the chunk had an item.</summary>
    public bool Found;

    /// <summary>The smallest or largest item, if found.</summary>
    public T Value;
}

/// <summary>The query's start: the chunk itself.</summary>
public struct StartStage<T> : ISeqStage<T, T>
{
    public TPartial Run<TSource, TPartial, TTerminal>(Query<T, TSource> query, TTerminal terminal)
        where TSource : ISeqSource<T>, allows ref struct
        where TPartial : unmanaged
        where TTerminal : ISeqTerminal<T, TPartial>, allows ref struct
        => terminal.Run(query);
}

/// <summary>A Where in a parallel query.</summary>
public ref struct WhereStage<TIn, T, TInner> : ISeqStage<TIn, T> where TInner : ISeqStage<TIn, T>, allows ref struct
{
    readonly TInner _inner;
    readonly Func<T, bool> _predicate;

    internal WhereStage(TInner inner, Func<T, bool> predicate)
    {
        _inner = inner;
        _predicate = predicate;
    }

    public TPartial Run<TSource, TPartial, TTerminal>(Query<TIn, TSource> query, TTerminal terminal)
        where TSource : ISeqSource<TIn>, allows ref struct
        where TPartial : unmanaged
        where TTerminal : ISeqTerminal<T, TPartial>, allows ref struct
        => _inner.Run<TSource, TPartial, WhereTerminal<T, TPartial, TTerminal>>(query, new(terminal, _predicate));
}

/// <summary>A Where in a parallel query, with a struct predicate.</summary>
public ref struct WhereStructStage<TIn, T, TPredicate, TInner> : ISeqStage<TIn, T>
    where TPredicate : struct, ISeqPredicate<T>, allows ref struct
    where TInner : ISeqStage<TIn, T>, allows ref struct
{
    readonly TInner _inner;
    readonly TPredicate _predicate;

    internal WhereStructStage(TInner inner, TPredicate predicate)
    {
        _inner = inner;
        _predicate = predicate;
    }

    public TPartial Run<TSource, TPartial, TTerminal>(Query<TIn, TSource> query, TTerminal terminal)
        where TSource : ISeqSource<TIn>, allows ref struct
        where TPartial : unmanaged
        where TTerminal : ISeqTerminal<T, TPartial>, allows ref struct
        => _inner.Run<TSource, TPartial, WhereStructTerminal<T, TPredicate, TPartial, TTerminal>>(query, new(terminal, _predicate));
}

/// <summary>A Select in a parallel query.</summary>
public ref struct SelectStage<TIn, T, TResult, TInner> : ISeqStage<TIn, TResult> where TInner : ISeqStage<TIn, T>, allows ref struct
{
    readonly TInner _inner;
    readonly Func<T, TResult> _selector;

    internal SelectStage(TInner inner, Func<T, TResult> selector)
    {
        _inner = inner;
        _selector = selector;
    }

    public TPartial Run<TSource, TPartial, TTerminal>(Query<TIn, TSource> query, TTerminal terminal)
        where TSource : ISeqSource<TIn>, allows ref struct
        where TPartial : unmanaged
        where TTerminal : ISeqTerminal<TResult, TPartial>, allows ref struct
        => _inner.Run<TSource, TPartial, SelectTerminal<T, TResult, TPartial, TTerminal>>(query, new(terminal, _selector));
}

/// <summary>A Select in a parallel query, with a struct selector.</summary>
public ref struct SelectStructStage<TIn, T, TResult, TSelector, TInner> : ISeqStage<TIn, TResult>
    where TSelector : struct, ISeqSelector<T, TResult>, allows ref struct
    where TInner : ISeqStage<TIn, T>, allows ref struct
{
    readonly TInner _inner;
    readonly TSelector _selector;

    internal SelectStructStage(TInner inner, TSelector selector)
    {
        _inner = inner;
        _selector = selector;
    }

    public TPartial Run<TSource, TPartial, TTerminal>(Query<TIn, TSource> query, TTerminal terminal)
        where TSource : ISeqSource<TIn>, allows ref struct
        where TPartial : unmanaged
        where TTerminal : ISeqTerminal<TResult, TPartial>, allows ref struct
        => _inner.Run<TSource, TPartial, SelectStructTerminal<T, TResult, TSelector, TPartial, TTerminal>>(query, new(terminal, _selector));
}

// What each stage hands its inner stage: the terminal after it, with this
// stage's operator applied to the query first.

/// <summary>Where's step in a parallel query, run on a chunk.</summary>
public ref struct WhereTerminal<T, TPartial, TNext> : ISeqTerminal<T, TPartial>
    where TPartial : unmanaged
    where TNext : ISeqTerminal<T, TPartial>, allows ref struct
{
    TNext _next;
    readonly Func<T, bool> _predicate;

    internal WhereTerminal(TNext next, Func<T, bool> predicate)
    {
        _next = next;
        _predicate = predicate;
    }

    public TPartial Run<TSource>(Query<T, TSource> query) where TSource : ISeqSource<T>, allows ref struct
        => _next.Run(query.Where(_predicate));

    public TPartial Combine(TPartial left, TPartial right) => _next.Combine(left, right);
}

/// <summary>Where's step with a struct predicate, run on a chunk.</summary>
public ref struct WhereStructTerminal<T, TPredicate, TPartial, TNext> : ISeqTerminal<T, TPartial>
    where TPredicate : struct, ISeqPredicate<T>, allows ref struct
    where TPartial : unmanaged
    where TNext : ISeqTerminal<T, TPartial>, allows ref struct
{
    TNext _next;
    readonly TPredicate _predicate;

    internal WhereStructTerminal(TNext next, TPredicate predicate)
    {
        _next = next;
        _predicate = predicate;
    }

    public TPartial Run<TSource>(Query<T, TSource> query) where TSource : ISeqSource<T>, allows ref struct
        => _next.Run(query.Where(_predicate));

    public TPartial Combine(TPartial left, TPartial right) => _next.Combine(left, right);
}

/// <summary>Select's step in a parallel query, run on a chunk.</summary>
public ref struct SelectTerminal<T, TResult, TPartial, TNext> : ISeqTerminal<T, TPartial>
    where TPartial : unmanaged
    where TNext : ISeqTerminal<TResult, TPartial>, allows ref struct
{
    TNext _next;
    readonly Func<T, TResult> _selector;

    internal SelectTerminal(TNext next, Func<T, TResult> selector)
    {
        _next = next;
        _selector = selector;
    }

    public TPartial Run<TSource>(Query<T, TSource> query) where TSource : ISeqSource<T>, allows ref struct
        => _next.Run(query.Select(_selector));

    public TPartial Combine(TPartial left, TPartial right) => _next.Combine(left, right);
}

/// <summary>Select's step with a struct selector, run on a chunk.</summary>
public ref struct SelectStructTerminal<T, TResult, TSelector, TPartial, TNext> : ISeqTerminal<T, TPartial>
    where TSelector : struct, ISeqSelector<T, TResult>, allows ref struct
    where TPartial : unmanaged
    where TNext : ISeqTerminal<TResult, TPartial>, allows ref struct
{
    TNext _next;
    readonly TSelector _selector;

    internal SelectStructTerminal(TNext next, TSelector selector)
    {
        _next = next;
        _selector = selector;
    }

    public TPartial Run<TSource>(Query<T, TSource> query) where TSource : ISeqSource<T>, allows ref struct
        => _next.Run(query.Select<TSelector, TResult>(_selector));

    public TPartial Combine(TPartial left, TPartial right) => _next.Combine(left, right);
}

// The terminals: each chunk's result with the sequential operator, then
// combined as .NET combines PLINQ's partial results.

/// <summary>Count over a chunk.</summary>
public struct CountTerminal<T> : ISeqTerminal<T, int>
{
    public int Run<TSource>(Query<T, TSource> query) where TSource : ISeqSource<T>, allows ref struct => query.Count();
    public int Combine(int left, int right) => left + right; // at most the span's length
}

/// <summary>Sum of ints over a chunk.</summary>
public struct SumIntTerminal : ISeqTerminal<int, int>
{
    public int Run<TSource>(Query<int, TSource> query) where TSource : ISeqSource<int>, allows ref struct => query.Sum();
    public int Combine(int left, int right) => SeqParallel.AddChecked(left, right);
}

/// <summary>Sum of longs over a chunk.</summary>
public struct SumLongTerminal : ISeqTerminal<long, long>
{
    public long Run<TSource>(Query<long, TSource> query) where TSource : ISeqSource<long>, allows ref struct => query.Sum();
    public long Combine(long left, long right) => SeqParallel.AddChecked(left, right);
}

/// <summary>Sum of doubles over a chunk.</summary>
public struct SumDoubleTerminal : ISeqTerminal<double, double>
{
    public double Run<TSource>(Query<double, TSource> query) where TSource : ISeqSource<double>, allows ref struct => query.Sum();
    public double Combine(double left, double right) => left + right;
}

/// <summary>Min or Max of ints over a chunk.</summary>
public struct BestIntTerminal : ISeqTerminal<int, SeqBest<int>>
{
    internal bool _max;

    public SeqBest<int> Run<TSource>(Query<int, TSource> query) where TSource : ISeqSource<int>, allows ref struct
    {
        if (query.TryGetSpan(out ReadOnlySpan<int> span))
        {
            if (span.IsEmpty)
                return default;
            return new SeqBest<int> { Found = true, Value = _max ? SeqSimd.MaxInts(span) : SeqSimd.MinInts(span) };
        }
        if (!query.MoveNext())
            return default;
        int best = query.Current;
        while (query.MoveNext())
            best = _max ? Math.Max(best, query.Current) : Math.Min(best, query.Current);
        return new SeqBest<int> { Found = true, Value = best };
    }

    public SeqBest<int> Combine(SeqBest<int> left, SeqBest<int> right)
    {
        if (!left.Found)
            return right;
        if (!right.Found)
            return left;
        left.Value = _max ? Math.Max(left.Value, right.Value) : Math.Min(left.Value, right.Value);
        return left;
    }
}

/// <summary>Min or Max of longs over a chunk.</summary>
public struct BestLongTerminal : ISeqTerminal<long, SeqBest<long>>
{
    internal bool _max;

    public SeqBest<long> Run<TSource>(Query<long, TSource> query) where TSource : ISeqSource<long>, allows ref struct
    {
        if (query.TryGetSpan(out ReadOnlySpan<long> span))
        {
            if (span.IsEmpty)
                return default;
            return new SeqBest<long> { Found = true, Value = _max ? SeqSimd.MaxLongs(span) : SeqSimd.MinLongs(span) };
        }
        if (!query.MoveNext())
            return default;
        long best = query.Current;
        while (query.MoveNext())
            best = _max ? Math.Max(best, query.Current) : Math.Min(best, query.Current);
        return new SeqBest<long> { Found = true, Value = best };
    }

    public SeqBest<long> Combine(SeqBest<long> left, SeqBest<long> right)
    {
        if (!left.Found)
            return right;
        if (!right.Found)
            return left;
        left.Value = _max ? Math.Max(left.Value, right.Value) : Math.Min(left.Value, right.Value);
        return left;
    }
}

internal static class SeqParallel
{
    // The fewest items a chunk gets: below that, starting a thread costs
    // more than it saves.
    internal const int MinChunk = 2048;

    // What the threads of one Run share. Lives on the caller's stack.
    ref struct Job<TIn, TStage, TTerminal, TPartial>
        where TStage : allows ref struct
        where TTerminal : allows ref struct
        where TPartial : unmanaged
    {
        public ReadOnlySpan<TIn> Span;
        public int Chunks;
        public TStage Stage;
        public TTerminal Terminal;
        public TPartial* Results; // one per chunk
    }

    internal static TPartial Run<TIn, T, TStage, TPartial, TTerminal>(ReadOnlySpan<TIn> span, TStage stage, TTerminal terminal)
        where TStage : ISeqStage<TIn, T>, allows ref struct
        where TPartial : unmanaged
        where TTerminal : ISeqTerminal<T, TPartial>, allows ref struct
    {
        int chunks = Math.Min(Parallel.ProcessorCount, Math.Max(1, span.Length / MinChunk));
        if (chunks == 1)
            return stage.Run<SpanSource<TIn>, TPartial, TTerminal>(span.AsQuery(), terminal);
        unsafe
        {
            // SAFETY: job and results live until Parallel.For returns, which
            // is after every chunk has run; the workers only reach them
            // through the pointer For passes them.
            TPartial* results = stackalloc TPartial[chunks];
            Job<TIn, TStage, TTerminal, TPartial> job = default;
            job.Span = span;
            job.Chunks = chunks;
            job.Stage = stage;
            job.Terminal = terminal;
            job.Results = results;
            Parallel.For(0, chunks, (nint)Unsafe.AsPointer(ref job), Chunk<TIn, T, TStage, TPartial, TTerminal>.Body);
            TPartial result = results[0];
            for (int i = 1; i < chunks; i++)
                result = terminal.Combine(result, results[i]);
            return result;
        }
    }

    // The body Parallel.For runs per chunk. A static readonly field, made by
    // the static constructor on the calling thread, not a lambda cached on
    // first use (scripts/static-stores).
    static class Chunk<TIn, T, TStage, TPartial, TTerminal>
        where TStage : ISeqStage<TIn, T>, allows ref struct
        where TPartial : unmanaged
        where TTerminal : ISeqTerminal<T, TPartial>, allows ref struct
    {
        internal static readonly Action<nint, int> Body = static (job, chunk) => Run(job, chunk);

        static void Run(nint pointer, int chunk)
        {
            unsafe
            {
                // SAFETY: pointer is Run's job, alive until every chunk ran.
                ref Job<TIn, TStage, TTerminal, TPartial> job = ref Unsafe.AsRef<Job<TIn, TStage, TTerminal, TPartial>>((void*)pointer);
                int length = job.Span.Length;
                int start = (int)((long)length * chunk / job.Chunks);
                int end = (int)((long)length * (chunk + 1) / job.Chunks);
                job.Results[chunk] = job.Stage.Run<SpanSource<TIn>, TPartial, TTerminal>(job.Span.Slice(start, end - start).AsQuery(), job.Terminal);
            }
        }
    }

    internal static int AddChecked(int left, int right)
    {
        int sum = left + right;
        if (((left ^ sum) & (right ^ sum)) < 0)
            Seq.ThrowOverflow();
        return sum;
    }

    internal static long AddChecked(long left, long right)
    {
        long sum = left + right;
        if (((left ^ sum) & (right ^ sum)) < 0)
            Seq.ThrowOverflow();
        return sum;
    }
}

public static partial class Seq
{
    /// <summary>
    /// A query over <paramref name="span"/> whose Sum, Count, Min or Max runs
    /// on every processor, a chunk of the span each, as PLINQ's AsParallel.
    /// Its lambdas run on several threads at once. Where there are no threads
    /// it runs on the calling thread.
    /// </summary>
    public static ParallelQuery<T, T, StartStage<T>> AsParallel<T>(this ReadOnlySpan<T> span)
        => new(span, default);

    /// <summary>The sum of the items, added per chunk, then the chunks' sums in order; checked, as Sum.</summary>
    public static int Sum<TIn, TStage>(this ParallelQuery<TIn, int, TStage> query) where TStage : ISeqStage<TIn, int>, allows ref struct
        => query.Run<int, SumIntTerminal>(default);

    /// <summary>The sum of the items, added per chunk, then the chunks' sums in order; checked, as Sum.</summary>
    public static long Sum<TIn, TStage>(this ParallelQuery<TIn, long, TStage> query) where TStage : ISeqStage<TIn, long>, allows ref struct
        => query.Run<long, SumLongTerminal>(default);

    /// <summary>The sum of the items, added per chunk, then the chunks' sums in order (so its rounding depends on the chunks).</summary>
    public static double Sum<TIn, TStage>(this ParallelQuery<TIn, double, TStage> query) where TStage : ISeqStage<TIn, double>, allows ref struct
        => query.Run<double, SumDoubleTerminal>(default);

    /// <summary>The smallest item. Throws an InvalidOperationException if there are none.</summary>
    public static int Min<TIn, TStage>(this ParallelQuery<TIn, int, TStage> query) where TStage : ISeqStage<TIn, int>, allows ref struct
        => Found(query.Run<SeqBest<int>, BestIntTerminal>(new BestIntTerminal { _max = false }));

    /// <summary>The largest item. Throws an InvalidOperationException if there are none.</summary>
    public static int Max<TIn, TStage>(this ParallelQuery<TIn, int, TStage> query) where TStage : ISeqStage<TIn, int>, allows ref struct
        => Found(query.Run<SeqBest<int>, BestIntTerminal>(new BestIntTerminal { _max = true }));

    /// <summary>The smallest item. Throws an InvalidOperationException if there are none.</summary>
    public static long Min<TIn, TStage>(this ParallelQuery<TIn, long, TStage> query) where TStage : ISeqStage<TIn, long>, allows ref struct
        => Found(query.Run<SeqBest<long>, BestLongTerminal>(new BestLongTerminal { _max = false }));

    /// <summary>The largest item. Throws an InvalidOperationException if there are none.</summary>
    public static long Max<TIn, TStage>(this ParallelQuery<TIn, long, TStage> query) where TStage : ISeqStage<TIn, long>, allows ref struct
        => Found(query.Run<SeqBest<long>, BestLongTerminal>(new BestLongTerminal { _max = true }));

    static T Found<T>(SeqBest<T> best) where T : unmanaged
    {
        if (!best.Found)
            ThrowNoElements();
        return best.Value;
    }
}
