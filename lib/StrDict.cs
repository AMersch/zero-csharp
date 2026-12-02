// StrDict<TValue>: hash map with string keys compared by their text, in an Arena.
// Values can be of any type: numbers, structs, strings or other references.
//
//   StrDict<int> counts = StrDict<int>.Create(keep);
//   int length = In.ReadLine(buffer);
//   ReadOnlySpan<char> word = buffer.Slice(0, length);
//   counts.TryGet(word, out int n);              // looks up a span: no allocation
//   counts.Set(word, n + 1);                     // a new key is copied into keep
//
// Keys are taken as ReadOnlySpan<char> (a string converts implicitly) and a new
// key is copied into the map's arena, so the map never depends on where its
// keys came from: a buffer that is overwritten, or a scratch arena that is
// reset. A removed key's copy stays allocated until the arena is reset.
//
// Values are stored as they are. A reference value (a string, say) points
// wherever it was allocated and must outlive the map's use of it, as in RefList.
// On .NET, whose GC moves objects and frees what it sees nothing refer to,
// values that are or hold references live in an array of the map's instead,
// which a GC handle of the map's arena keeps (Arena.KeepObject), so the map
// keeps them as a Dictionary would.
//
// Like Dict, StrDict is a handle to a header in the arena, so copies share
// contents, and default(StrDict) is "not created" (lookups miss, Set fails).
// Open addressing with linear probing, kept at most 3/4 full; keys are hashed
// with FNV-1a over their chars.

using System;
using System.Runtime.CompilerServices;
#if ZERO_DOTNET
using System.Runtime.InteropServices;
#endif

public struct StrDict<TValue>
{
    const int MinCapacity = 8;

    struct Entry
    {
        public string Key; // the map's own copy
        public TValue Value;
        public uint Hash;
        public bool Used;
    }

    struct Header
    {
        public Arena Arena;   // where the map, its keys and its tables live
        public byte* Entries; // Capacity entries; reached through At()
        public int Capacity;  // always a power of two
        public int Count;
#if ZERO_DOTNET
        public nint Values;   // with references in TValue: a handle to a TValue[Capacity]; Entry.Value stays default
#endif
    }

    Header* _header;

    /// <summary>Returns a new map in <paramref name="arena"/>, or a not-created map if it is out of memory.</summary>
    public static StrDict<TValue> Create(Arena arena, int capacity = 32)
    {
        int rounded = MinCapacity;
        while (rounded < capacity && rounded <= int.MaxValue / 2)
            rounded *= 2;

        Header* header = arena.Alloc<Header>();
        byte* entries = AllocEntries(arena, rounded);
        if (header == null || entries == null)
            return default;

        unsafe
        {
            // SAFETY: header was just allocated and zeroed.
            header->Arena = arena;
            header->Entries = entries;
            header->Capacity = rounded;
#if ZERO_DOTNET
            if (!NewValues(header, rounded))
                return default;
#endif
        }
        return new StrDict<TValue> { _header = header };
    }

    public bool IsCreated => _header != null;

    public int Count
    {
        get
        {
            if (_header == null)
                return 0;
            unsafe { return _header->Count; }
        }
    }

    /// <summary>
    /// Inserts or overwrites. A new key is copied into the map's arena. Returns
    /// false if the map isn't created or the arena is full.
    /// </summary>
    public bool Set(ReadOnlySpan<char> key, TValue value)
    {
        if (_header == null)
            return false;
        DebugCheck();

        uint hash = Hash(key);
        int index = Find(key, hash);
        unsafe
        {
            // SAFETY: _header points at a live header (see ArenaList<T>.Add); Find
            // returns an index below Capacity.
            if (index >= 0)
            {
                SetValue(_header, index, value);
                return true;
            }

            // Keep the load factor at or below 3/4.
            if ((_header->Count + 1) * 4 > _header->Capacity * 3 && !Grow())
                return false;

            string copy = Str.ToArenaString(_header->Arena, key);
            if (copy is null)
                return false;
            Insert(_header, copy, value, hash);
        }
        return true;
    }

    public bool TryGet(ReadOnlySpan<char> key, out TValue value)
    {
        if (_header != null)
        {
            DebugCheck();
            int index = Find(key, Hash(key));
            if (index >= 0)
            {
                unsafe { value = GetValue(_header, index); } // SAFETY: a live header; index < Capacity.
                return true;
            }
        }

        value = default;
        return false;
    }

    public bool ContainsKey(ReadOnlySpan<char> key) => TryGet(key, out _);

    /// <summary>Removes a key. Returns false if it wasn't there.</summary>
    public bool Remove(ReadOnlySpan<char> key)
    {
        if (_header == null)
            return false;
        DebugCheck();

        int hole = Find(key, Hash(key));
        if (hole < 0)
            return false;

        unsafe
        {
            // SAFETY: a live header; every index is masked into [0, Capacity).
            // Close the gap as Dict.Remove does (see the comment there): move back
            // each following entry whose home slot is at or before the hole.
            int mask = _header->Capacity - 1;
            int next = hole;
            while (true)
            {
                next = (next + 1) & mask;
                if (!At(_header, next).Used)
                    break;
                int home = (int)At(_header, next).Hash & mask;
                bool homeAfterHole = hole <= next ? (hole < home && home <= next) : (hole < home || home <= next);
                if (homeAfterHole)
                    continue;
                At(_header, hole) = At(_header, next);
                MoveValue(_header, hole, next);
                hole = next;
            }

            At(_header, hole) = default;
            MoveValue(_header, hole, -1);
            _header->Count--;
        }
        return true;
    }

    /// <summary>
    /// Returns an independent copy in <paramref name="target"/>, keys included, so
    /// it outlives this map's arena. Returns a not-created map if this one isn't
    /// created or the target is out of memory.
    /// </summary>
    /// <remarks>
    /// Values are copied as they are: a reference value still points at the same
    /// object, wherever that lives.
    /// </remarks>
    public StrDict<TValue> Clone(Arena target)
    {
        if (_header == null)
            return default;
        DebugCheck();

        unsafe
        {
            // SAFETY: both headers are live; the copy has the same capacity, so
            // every entry keeps its slot.
            int capacity = _header->Capacity;
            Header* header = target.Alloc<Header>();
            byte* entries = AllocEntries(target, capacity);
            if (header == null || entries == null)
                return default;

            header->Arena = target;
            header->Entries = entries;
            header->Capacity = capacity;
            header->Count = _header->Count;
#if ZERO_DOTNET
            if (!NewValues(header, capacity))
                return default;
#endif

            for (int i = 0; i < capacity; i++)
            {
                ref Entry source = ref At(_header, i);
                if (!source.Used)
                    continue;
                string key = Str.ToArenaString(target, source.Key);
                if (key is null)
                    return default;
                ref Entry copy = ref At(header, i);
                copy = source;
                copy.Key = key;
                SetValue(header, i, GetValue(_header, i));
            }
            return new StrDict<TValue> { _header = header };
        }
    }

    /// <summary>A key with its value, as foreach yields them.</summary>
    public struct Pair
    {
        public string Key; // the map's own copy: valid until the map's arena is reset
        public TValue Value;
    }

    /// <summary>The keys, as .NET's Dictionary.Keys: for foreach and queries, in foreach's order.</summary>
    public StrDictKeys<TValue> Keys => new(this);

    /// <summary>The values, as .NET's Dictionary.Values: for foreach and queries, in foreach's order.</summary>
    public StrDictValues<TValue> Values => new(this);

    /// <summary>For foreach: every key and value, in no particular order.</summary>
    /// <remarks>Don't Set or Remove during the loop: entries move, so some may be skipped or seen twice.</remarks>
    public Enumerator GetEnumerator()
    {
        if (_header != null)
            DebugCheck();
        return new Enumerator(this);
    }

    // For AsQuery and AsParallel (Seq.cs, SeqParallel.cs), which read the
    // table slot by slot: how many slots there are now, and what one holds.
    // A slot index below this count stays valid while the arena lives: the
    // table only grows, and growing leaves the old entries where they were.
    internal int SlotCount
    {
        get
        {
            if (_header == null)
                return 0;
            DebugCheck();
            unsafe { return _header->Capacity; } // SAFETY: a live header.
        }
    }

    internal bool TryGetSlot(int slot, out Pair pair)
    {
        unsafe
        {
            // SAFETY: slot is below a SlotCount read earlier, and the
            // entries only grow.
            ref Entry entry = ref At(_header, slot);
            pair = new Pair { Key = entry.Key, Value = GetValue(_header, slot) };
            return entry.Used;
        }
    }

    public struct Enumerator
    {
        readonly StrDict<TValue> _dict;
        int _index;

        internal Enumerator(StrDict<TValue> dict)
        {
            _dict = dict;
            _index = -1;
        }

        public bool MoveNext()
        {
            Header* header = _dict._header;
            if (header == null)
                return false;
            unsafe
            {
                // SAFETY: a live header; _index stays below Capacity.
                while (++_index < header->Capacity)
                {
                    if (At(header, _index).Used)
                        return true;
                }
            }
            return false;
        }

        public Pair Current
        {
            get
            {
                unsafe
                {
                    // SAFETY: MoveNext returned true, so _index names a used entry.
                    ref Entry entry = ref At(_dict._header, _index);
                    return new Pair { Key = entry.Key, Value = GetValue(_dict._header, _index) };
                }
            }
        }
    }

    // The slot holding key, or -1.
    int Find(ReadOnlySpan<char> key, uint hash)
    {
        unsafe
        {
            // SAFETY: callers checked _header != null; the load factor guarantees
            // an empty slot, so the probe ends.
            int mask = _header->Capacity - 1;
            int index = (int)hash & mask;
            while (At(_header, index).Used)
            {
                ref Entry entry = ref At(_header, index);
                if (entry.Hash == hash && entry.Key.AsSpan().SequenceEqual(key))
                    return index;
                index = (index + 1) & mask;
            }
        }
        return -1;
    }

    // Puts a key known to be absent into the first free slot of its probe.
    static unsafe void Insert(Header* header, string key, TValue value, uint hash)
    {
        unsafe
        {
            int mask = header->Capacity - 1;
            int index = (int)hash & mask;
            while (At(header, index).Used)
                index = (index + 1) & mask;

            ref Entry slot = ref At(header, index);
            slot.Key = key;
            SetValue(header, index, value);
            slot.Hash = hash;
            slot.Used = true;
            header->Count++;
        }
    }

    unsafe bool Grow()
    {
        unsafe
        {
            int oldCapacity = _header->Capacity;
            if (oldCapacity > int.MaxValue / 2)
                return false;

            int newCapacity = oldCapacity * 2;
            byte* newEntries = AllocEntries(_header->Arena, newCapacity);
            if (newEntries == null)
                return false;

            Header old = *_header;
#if ZERO_DOTNET
            if (!NewValues(_header, newCapacity))
                return false;
#endif
            _header->Entries = newEntries;
            _header->Capacity = newCapacity;
            _header->Count = 0;

            // Keys are already the map's own copies; only the table moves.
            for (int i = 0; i < oldCapacity; i++)
            {
                ref Entry entry = ref At(&old, i);
                if (entry.Used)
                    Insert(_header, entry.Key, GetValue(&old, i), entry.Hash);
            }
#if ZERO_DOTNET
            Arena.LetGo(old.Values); // the old array: the GC may take it now
#endif
        }
        return true;
    }

    // A zeroed table: every slot unused.
    static byte* AllocEntries(Arena arena, int capacity)
    {
        nuint size = (nuint)Unsafe.SizeOf<Entry>();
        nuint bytes = size * (nuint)capacity;
        if (bytes / size != (nuint)capacity)
            return null; // overflowed: possible with 32-bit pointers
        return (byte*)arena.Alloc(bytes);
    }

    // Value i of a table: in its entry, or on .NET, for a TValue with
    // references, in the map's array (see the top of the file).
    static unsafe TValue GetValue(Header* header, int index)
    {
#if ZERO_DOTNET
        if (RuntimeHelpers.IsReferenceOrContainsReferences<TValue>())
            unsafe { return ValueArray(header)[index]; } // SAFETY: the caller's live header
#endif
        unsafe { return At(header, index).Value; } // SAFETY: the caller keeps index below header->Capacity
    }

    static unsafe void SetValue(Header* header, int index, TValue value)
    {
#if ZERO_DOTNET
        if (RuntimeHelpers.IsReferenceOrContainsReferences<TValue>())
        {
            unsafe { ValueArray(header)[index] = value; } // SAFETY: the caller's live header
            return;
        }
#endif
        unsafe { At(header, index).Value = value; } // SAFETY: as in GetValue
    }

    // Moves value from to slot to (Remove's entries moved back), or clears
    // it (from -1): the entry itself the caller moves.
    static unsafe void MoveValue(Header* header, int to, int from)
    {
#if ZERO_DOTNET
        if (RuntimeHelpers.IsReferenceOrContainsReferences<TValue>())
            unsafe { ValueArray(header)[to] = from < 0 ? default! : ValueArray(header)[from]; } // SAFETY: the caller's live header
#endif
    }

#if ZERO_DOTNET
    static unsafe TValue[] ValueArray(Header* header)
    {
        unsafe { return (TValue[])GCHandle.FromIntPtr(header->Values).Target!; } // SAFETY: a handle from NewValues, freed with the arena
    }

    // The value array for a table of capacity slots, with references in
    // TValue; false if the arena is out of memory.
    static unsafe bool NewValues(Header* header, int capacity)
    {
        if (!RuntimeHelpers.IsReferenceOrContainsReferences<TValue>())
            return true;
        unsafe
        {
            // SAFETY: the caller's live header.
            nint handle = header->Arena.KeepObject(new TValue[capacity]);
            header->Values = handle;
            return handle != 0;
        }
    }
#endif

    // Entry i of a table. Entry holds references, so it can't be reached through
    // an Entry*; without a GC, a ref into arena memory is just as good.
    static unsafe ref Entry At(Header* header, int index)
    {
        unsafe
        {
            // SAFETY: the caller keeps index below header->Capacity.
            return ref Unsafe.AsRef<Entry>(header->Entries + (nuint)index * (nuint)Unsafe.SizeOf<Entry>());
        }
    }

    static uint Hash(ReadOnlySpan<char> key)
    {
        uint hash = 2166136261;
        for (int i = 0; i < key.Length; i++)
        {
            char c = key[i];
            hash = (hash ^ (byte)c) * 16777619;
            hash = (hash ^ (byte)(c >> 8)) * 16777619;
        }
        return hash;
    }

    // Under Arena.DebugChecks, stops the program if the map's memory was freed.
    void DebugCheck()
    {
        if (Arena.DebugChecks)
            unsafe { Arena.CheckLive(_header->Arena, _header->Entries, 1); } // SAFETY: callers checked _header != null.
    }
}

/// <summary>A StrDict's keys, in the order its foreach gives them: see <see cref="StrDict{TValue}.Keys"/>.</summary>
public readonly struct StrDictKeys<TValue>
{
    internal readonly StrDict<TValue> Dict;

    internal StrDictKeys(StrDict<TValue> dict) => Dict = dict;

    /// <summary>How many keys there are.</summary>
    public int Count => Dict.Count;

    /// <summary>For foreach: every key, each the map's own copy.</summary>
    public Enumerator GetEnumerator() => new(Dict.GetEnumerator());

    public struct Enumerator
    {
        StrDict<TValue>.Enumerator _pairs;

        internal Enumerator(StrDict<TValue>.Enumerator pairs) => _pairs = pairs;

        public bool MoveNext() => _pairs.MoveNext();

        public string Current => _pairs.Current.Key;
    }
}

/// <summary>A StrDict's values, in the order its foreach gives them: see <see cref="StrDict{TValue}.Values"/>.</summary>
public readonly struct StrDictValues<TValue>
{
    internal readonly StrDict<TValue> Dict;

    internal StrDictValues(StrDict<TValue> dict) => Dict = dict;

    /// <summary>How many values there are.</summary>
    public int Count => Dict.Count;

    /// <summary>For foreach: every value.</summary>
    public Enumerator GetEnumerator() => new(Dict.GetEnumerator());

    public struct Enumerator
    {
        StrDict<TValue>.Enumerator _pairs;

        internal Enumerator(StrDict<TValue>.Enumerator pairs) => _pairs = pairs;

        public bool MoveNext() => _pairs.MoveNext();

        public TValue Current => _pairs.Current.Value;
    }
}
