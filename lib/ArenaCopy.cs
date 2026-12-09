// Arena.CopyOut: a copy of everything a value reaches in an arena, made
// somewhere else, so the arena can be emptied.
//
// Immutable data makes a new version on every change: an F# record updated
// with `with`, a list with an item added in front, a persistent map. The old
// version is left behind, and with no collector nothing frees it, so an arena
// that holds such a value for long grows for as long as the program runs.
//
// A copying collector's answer works here too: copy what is still reachable
// into a fresh arena, then empty the old one.
//
//   before                          after CopyOut, then old.Reset()
//
//   old arena                       old arena (empty)
//   [model v1][list][v2][garbage]   [                               ]
//   [model v3][list][closure] ...
//                                   fresh arena
//   static data (shared)            [model v3][list]
//   ["title"]                         -> ["title"] still in static data
//
// Only what lives in this arena is copied. Anything else the graph points to
// (string literals, static data, objects in other arenas or on the heap) is
// shared, because it outlives the arena anyway; the copy doesn't look inside
// it. An object reached twice is
// copied once, so shared structure stays shared (fifty undo boards that share
// most of their cards copy as one set of cards) and cycles are fine.
//
// It works for any type without code for it: the compiler writes for every
// type with references where they are (zerocore/Runtime/MethodTable.cs), as
// .NET's collector needs, and zero mode has that too. On .NET (ZERO_DOTNET)
// objects aren't in arenas, the collector frees what nothing reaches, and
// CopyOut returns the value itself.

#if !ZERO_DOTNET
using System;
using Internal.Runtime;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#endif

public partial struct Arena
{
    /// <summary>
    /// A copy of <paramref name="root"/> and of every object it reaches that
    /// lives in this arena, allocated where objects are going now: open
    /// AllocateObjectsHere() on another arena first. Objects outside this
    /// arena are shared, not copied; an object reached twice is copied once.
    /// The original is left as it was, so after the copy this arena can be
    /// emptied with Reset() while the copy lives on.
    /// An object outside the arena is shared as it is, references and all:
    /// one that points back into the arena (a heap object given an arena
    /// object later) still points there after the copy, so keep the value's
    /// objects in the arena, root included. A root outside the arena that
    /// reaches the arena's objects is refused (FailFast).
    /// Only object references are followed: a pointer or handle into the
    /// arena's raw memory (a field of pointer type, or lib's ArenaList and
    /// the like, which keep their items there) is copied as a number and
    /// goes stale once the arena is emptied; DebugChecks catches a later
    /// use of a stale arena block. .NET's collections (List, Dictionary,
    /// HashSet, Queue, Stack, BitArray) are objects and are copied, and the
    /// copies grow in the arena they were copied to.
    /// <code>
    /// using (fresh.AllocateObjectsHere()) // SAFETY: see AllocateObjectsHere
    ///     model = old.CopyOut(model);
    /// old.Reset();
    /// </code>
    /// On .NET, where objects aren't in arenas, it returns
    /// <paramref name="root"/>.
    /// </summary>
    public T CopyOut<T>(T root) where T : class
    {
#if ZERO_DOTNET
        return root;
#else
        if (root == null)
            return null;
        unsafe
        {
            if (_state == null)
                Environment.FailFast("Arena.CopyOut: the arena was not created");
            if (CurrentAllocator().Context == _state)
                Environment.FailFast("Arena.CopyOut: objects are being allocated in this arena; open AllocateObjectsHere on another one first");

            // SAFETY: root is a live object; GraphCopy reads objects through
            // their method tables' sizes and reference maps, and writes only
            // into the copies it allocates.
            GraphCopy copy = new GraphCopy(this);
            nint address = Unsafe.As<T, nint>(ref root);
            // A root made outside the arena (on the heap, before the scope
            // opened) is copied as it is, which is nothing: if it reaches the
            // arena's objects, directly or through other outside objects (a
            // heap List's array), it would keep pointing into the arena once
            // it is emptied. So such a root is walked, outside objects and
            // all, and refused if anything in it points in.
            if (!IsLive((void*)address) && copy.OutsideReachesSource(address))
            {
                copy.Dispose();
                Environment.FailFast("Arena.CopyOut: the value lives outside the arena but holds objects from it; make it in the arena too");
            }
            nint result = copy.Translate(address);
            copy.Run();
            copy.Dispose();
            return Unsafe.As<nint, T>(ref result);
        }
#endif
    }

#if !ZERO_DOTNET
    // The copy's bookkeeping, in memory of its own (not in either arena):
    // which objects are copied already, and the copies whose references
    // still point into the old arena. A list, not recursion, so a list of a
    // million items doesn't need a million frames of stack.
    struct GraphCopy
    {
        readonly Arena _source;
        nint* _from;      // open addressing: _from[i] == 0 is empty
        nint* _to;
        nuint _mask;      // capacity - 1, a power of two
        nuint _count;
        nint* _pending;   // copies whose fields to translate
        nuint _pendingCount, _pendingCapacity;

        public GraphCopy(Arena source)
        {
            unsafe
            {
                // SAFETY: the tables are this copy's own, sized as allocated.
                _source = source;
                _mask = 63;
                _count = 0;
                _from = (nint*)NativeMemory.AllocZeroed((_mask + 1) * (nuint)sizeof(nint));
                _to = (nint*)NativeMemory.Alloc((_mask + 1) * (nuint)sizeof(nint));
                _pendingCapacity = 64;
                _pendingCount = 0;
                _pending = (nint*)NativeMemory.Alloc(_pendingCapacity * (nuint)sizeof(nint));
            }
        }

        public void Dispose()
        {
            unsafe
            {
                // SAFETY: the tables were allocated by the constructor and Grow.
                NativeMemory.Free(_from);
                NativeMemory.Free(_to);
                NativeMemory.Free(_pending);
            }
        }

        // Fibonacci hashing of the address; objects are 4-byte aligned at
        // least, so the low bits say little.
        readonly nuint Slot(nint address)
            => (nuint)(((ulong)address >> 2) * 0x9E3779B97F4A7C15UL >> 32) & _mask;

        // The copy of the object at address: made now if it is in the source
        // arena and not copied yet, the object itself if it isn't there.
        public nint Translate(nint address)
        {
            unsafe
            {
                // SAFETY: addresses are live objects or zero; the tables are this copy's own.
                if (address == 0 || !_source.IsLive((void*)address))
                    return address;
                nuint slot = Slot(address);
                while (_from[slot] != 0)
                {
                    if (_from[slot] == address)
                        return _to[slot];
                    slot = (slot + 1) & _mask;
                }

                nint copy = CopyObject(address, (nint)_source._state);
                Remember(address, copy);
                if (((MethodTable*)*(nint*)copy)->HasPointers)
                    Push(copy);
                return copy;
            }
        }

        // Whether address is in the table.
        bool Seen(nint address)
        {
            unsafe
            {
                // SAFETY: the tables are this copy's own, sized as allocated.
                for (nuint slot = Slot(address); _from[slot] != 0; slot = (slot + 1) & _mask)
                    if (_from[slot] == address)
                        return true;
                return false;
            }
        }

        // Puts from -> to in the table (from is not in it yet).
        void Remember(nint from, nint to)
        {
            unsafe
            {
                // SAFETY: the tables are this copy's own, sized as allocated;
                // at most half full, so a free slot is always found.
                nuint slot = Slot(from);
                while (_from[slot] != 0)
                    slot = (slot + 1) & _mask;
                _from[slot] = from;
                _to[slot] = to;
                if (++_count * 2 > _mask)
                    Grow();
            }
        }

        // An object whose fields are still to be walked.
        void Push(nint address)
        {
            unsafe
            {
                // SAFETY: the stack is this copy's own, sized as allocated.
                if (_pendingCount == _pendingCapacity)
                {
                    _pendingCapacity *= 2;
                    _pending = (nint*)NativeMemory.Realloc(_pending, _pendingCapacity * (nuint)sizeof(nint));
                }
                _pending[_pendingCount++] = address;
            }
        }

        // The copies' references, until none points into the source.
        public void Run()
        {
            while (_pendingCount > 0)
            {
                nint copy;
                // SAFETY: _pendingCount counts the entries written.
                unsafe { copy = _pending[--_pendingCount]; }
                Fields(copy, translate: true);
            }
        }

        // Whether the object at address, outside the source, or any outside
        // object it reaches, points into the source (CopyOut's check of a
        // root outside it). Nothing is copied: the table only marks what was
        // seen, so each object is looked at once and cycles end.
        public bool OutsideReachesSource(nint address)
        {
            Remember(address, address);
            Push(address);
            while (_pendingCount > 0)
            {
                nint next;
                // SAFETY: _pendingCount counts the entries written.
                unsafe { next = _pending[--_pendingCount]; }
                if (Fields(next, translate: false))
                    return true;
            }
            return false;
        }

        // Each reference field of the object at address: translated to its
        // copy, or only looked at, to say whether one points into the source.
        bool Fields(nint address, bool translate)
        {
            unsafe
            {
                // SAFETY: address is a whole live object (one of the copies, or
                // CopyOut's root); the reference map is the compiler's for its
                // type, and only its reference fields are written.
                MethodTable* type = *(MethodTable**)address;
                if (!type->HasPointers)
                    return false;
                nuint size = SizeOf(address, type);
                nint count = type->GCSeriesCount;
                if (count > 0)
                {
                    for (int series = 0; series < (int)count; series++)
                    {
                        nint* field = (nint*)(address + type->GCSeriesOffset(series));
                        nint* end = (nint*)((byte*)field + type->GCSeriesSize(series) + (nint)size);
                        for (; field < end; field++)
                            if (Field(field, translate))
                                return true;
                    }
                    return false;
                }

                // Structs in an array: the pattern from the first element's
                // place to the end of the object (which ends a pointer before
                // size: size counts a header slot zero mode doesn't have).
                nint* at = (nint*)(address + type->GCSeriesOffset(0));
                nint* stop = (nint*)(address + (nint)size - sizeof(nint));
                while (at < stop)
                {
                    for (int pair = 0; pair < (int)-count && at < stop; pair++)
                    {
                        nint* run = at + type->GCPatternPointers(pair);
                        for (; at < run; at++)
                            if (Field(at, translate))
                                return true;
                        at = (nint*)((byte*)at + type->GCPatternSkip(pair));
                    }
                }
                return false;
            }
        }

        unsafe bool Field(nint* field, bool translate)
        {
            unsafe
            {
                // SAFETY: field is a reference field of a whole live object.
                if (translate)
                {
                    *field = Translate(*field);
                    return false;
                }
                nint value = *field;
                if (value == 0)
                    return false;
                if (_source.IsLive((void*)value))
                    return true;
                if (!Seen(value))
                {
                    Remember(value, value);
                    Push(value);
                }
                return false;
            }
        }

        void Grow()
        {
            unsafe
            {
                // SAFETY: the tables are this copy's own, sized as allocated.
                nint* oldFrom = _from, oldTo = _to;
                nuint oldCapacity = _mask + 1;
                _mask = oldCapacity * 2 - 1;
                _from = (nint*)NativeMemory.AllocZeroed((_mask + 1) * (nuint)sizeof(nint));
                _to = (nint*)NativeMemory.Alloc((_mask + 1) * (nuint)sizeof(nint));
                for (nuint i = 0; i < oldCapacity; i++)
                {
                    if (oldFrom[i] == 0)
                        continue;
                    nuint slot = Slot(oldFrom[i]);
                    while (_from[slot] != 0)
                        slot = (slot + 1) & _mask;
                    _from[slot] = oldFrom[i];
                    _to[slot] = oldTo[i];
                }
                NativeMemory.Free(oldFrom);
                NativeMemory.Free(oldTo);
            }
        }

        // The object's size as the allocator counted it: BaseSize, which
        // includes a header slot zero mode puts at the end, plus the elements
        // of an array or a string.
        static unsafe nuint SizeOf(nint address, MethodTable* type)
        {
            unsafe
            {
                // SAFETY: address is a live object of type.
                nuint size = type->BaseSize;
                uint component = type->ComponentSize;
                if (component != 0)
                    size += (nuint)(uint)*(int*)(address + sizeof(nint)) * component;
                return size;
            }
        }

        // A new object of the same type, allocated as the compiler would have
        // (so a boxed long stays aligned on 32-bit targets), with the same
        // bytes after the method table pointer: fields, or length and elements.
        //
        // A collection's home (where its arrays come from) moves with it:
        // left pointing at the source, it would grow into an arena about to
        // be emptied.
        static nint CopyObject(nint address, nint source)
        {
            unsafe
            {
                // SAFETY: address is a live object; the copy is allocated as large and filled after its method table.
                MethodTable* type = *(MethodTable**)address;
                object made = type->ComponentSize != 0
                    ? RuntimeExports.RhpNewArray(type, *(int*)(address + sizeof(nint)))
                    : sizeof(nint) == 4 && type->RequiresAlign8 && type->IsValueType
                        ? RuntimeExports.RhpNewFastMisalign(type)
                        : RuntimeExports.RhpNewFast(type);
                nint copy = Unsafe.As<object, nint>(ref made);
                nuint bytes = SizeOf(address, type) - 2 * (nuint)sizeof(nint);
                NativeMemory.Copy((void*)(address + sizeof(nint)), (void*)(copy + sizeof(nint)), bytes);
                if (made is System.Collections.Generic.IHasCollectionHome collection)
                    collection.MoveHomeFrom(source);
                return copy;
            }
        }
    }
#endif
}
