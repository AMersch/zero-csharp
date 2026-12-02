namespace System.Runtime.InteropServices
{
    using System.Collections.Generic;

    /// <summary>Direct access to the memory inside collections, as .NET's.</summary>
    public static class CollectionsMarshal
    {
        /// <summary>
        /// The items of <paramref name="list"/>, in its own array: empty for
        /// null. The span stops being the list's items when the list grows,
        /// and nothing checks that the list isn't changed while it's in use.
        /// </summary>
        public static Span<T> AsSpan<T>(List<T> list)
            => list == null ? default : ArrayTypeCheck.Own(list._items, 0, list._size);
    }
}
