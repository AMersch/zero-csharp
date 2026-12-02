// Where List<T>, Dictionary<TKey, TValue>, HashSet<T>, Queue<T>, Stack<T> and
// BitArray keep their items.
//
// A collection notes, when it is made, where objects come from at that moment
// (its home): the heap (calloc), or an arena while a scope sends objects
// there (Arena.AllocateObjectsHere). Every array it makes later comes from
// the same place, whatever scope is open when it grows, so its arrays live
// exactly as long as it does:
//
//   heap list, grows inside an arena scope   ->  new array from the heap,
//                                                 not the arena (which would
//                                                 leave the list pointing
//                                                 into freed memory)
//   list made in an arena, grows later       ->  new array from that arena
//
// There is no garbage collector, so an array a collection outgrows would stay
// allocated for good. A collection is its arrays' only holder: one whose home
// is the heap gives back each array it replaces (when it grows, or
// TrimExcess shrinks it). In an arena, the old arrays go when the arena does.

namespace System.Collections.Generic
{
    // Where a collection's arrays come from: the allocator set when it was made.
    internal readonly unsafe struct CollectionHome
    {
        private readonly delegate*<void*, nuint, void*> _allocate;
        private readonly void* _context;

        private CollectionHome(delegate*<void*, nuint, void*> allocate, void* context)
        {
            _allocate = allocate;
            _context = context;
        }

        // Where objects made now on this thread come from.
        internal static CollectionHome Here()
        {
            System.Runtime.ObjectAllocator.Get(out delegate*<void*, nuint, void*> allocate, out void* context);
            return new CollectionHome(allocate, context);
        }

        internal bool IsHeap => _allocate == null;

        // Until Dispose, this thread's objects come from here.
        internal Scope Enter()
        {
            System.Runtime.ObjectAllocator.Get(out delegate*<void*, nuint, void*> allocate, out void* context);
            if (allocate == _allocate && context == _context)
                return default;
            System.Runtime.ObjectAllocator.Set(_allocate, _context);
            return new Scope(allocate, context);
        }

        internal ref struct Scope
        {
            private readonly delegate*<void*, nuint, void*> _allocate;
            private readonly void* _context;
            private readonly bool _restore;

            internal Scope(delegate*<void*, nuint, void*> allocate, void* context)
            {
                _allocate = allocate;
                _context = context;
                _restore = true;
            }

            // Puts back the allocator that was in effect.
            public void Dispose()
            {
                if (_restore)
                    System.Runtime.ObjectAllocator.Set(_allocate, _context);
            }
        }
    }

    internal static class CollectionMemory
    {
        // A new array of length items, from home.
        internal static T[] NewArray<T>(int length, CollectionHome home)
        {
            using (home.Enter())
                return new T[length];
        }

        // Gives back an array the collection no longer uses, if it came from the heap.
        internal static void Free(object array, CollectionHome home)
        {
            if (home.IsHeap)
                System.Runtime.ObjectAllocator.FreeFromHeap(array);
        }

        // For a method that finds its collection's arrays replaced after
        // calling code that isn't its own (a comparer, a predicate): the old
        // ones may be freed, so it can't go on. .NET's message for a
        // collection changed while it was being changed.
        internal static void ThrowConcurrentUpdate() =>
            throw new InvalidOperationException("Operations that change non-concurrent collections must have exclusive access. A concurrent update was performed on this collection and corrupted its state. The collection's state is no longer correct.");
    }
}
