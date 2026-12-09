namespace System.Runtime.InteropServices
{
    using System.Collections.Generic;

    /// <summary>Direct access to the memory inside collections, as .NET's.</summary>
    public static class CollectionsMarshal
    {
        /// <summary>
        /// The items of <paramref name="list"/>, in its own array: empty for
        /// null. When the list grows it moves to a new array and frees this
        /// one (if it came from the heap), so the span must not be used after
        /// that; nothing checks that the list isn't changed while it's in
        /// use. The list's own AddRange and InsertRange take it as their
        /// source safely.
        /// </summary>
        [System.Runtime.CompilerServices.StorageView]
        public static Span<T> AsSpan<T>(List<T> list)
            => list == null ? default : ArrayTypeCheck.Own(list._items, 0, list._size);
    }
}
