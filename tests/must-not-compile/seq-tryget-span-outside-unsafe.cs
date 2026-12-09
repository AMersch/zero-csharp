// expect: CS9362
// ISeqSource.TryGetSpan can hand out a collection's own storage, which a
// lambda can free by growing the collection: calling it needs an unsafe block.
using System;

public static class Program
{
    static int Length<TSource>(TSource source) where TSource : ISeqSource<int>
        => source.TryGetSpan(out ReadOnlySpan<int> span) ? span.Length : 0;

    public static int Main() => 0;
}
