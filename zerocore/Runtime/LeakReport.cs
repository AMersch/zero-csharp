using System.Runtime.CompilerServices;
using System.Threading;

namespace System.Runtime
{
    // What a program made and never gave back, reported when Main returns:
    // arenas never destroyed, object scopes never disposed (lib/Arena.cs) and
    // NativeMemory blocks never freed. A list of what is alive, with where
    // each was made (the return addresses of the calls it was made in).
    //
    // Only places that made more than one of a kind still alive are reported:
    // a program's one arena, or a buffer it keeps until it ends, is alive when
    // Main returns on purpose, and the C library hands all of it back then.
    // What a loop or a function called again and again makes and drops piles
    // up: that is the leak. One lost arena from a function called once goes
    // unreported.
    //
    // The switch: off, nothing here is linked (the callers' tests are a
    // constant false). The SDK turns it on in Debug builds (ZeroLeakReport),
    // build.sh with ZERO_LEAK_REPORT=1 or for the Leaks sample. Targets
    // without a stack walk (-d WASM: WebAssembly, the C64, DOS, the
    // microcontrollers) don't have it. Bookkeeping comes from the C library,
    // not from arenas or objects, and never makes an allocation fail: if the
    // list can't grow, tracking stops and the report says so.
    internal static unsafe class LeakReport
    {
#if WASM
        internal static bool Enabled => false;
#else
        [System.Diagnostics.CodeAnalysis.FeatureSwitchDefinition("Zero.LeakReport")]
        internal static bool Enabled => false;
#endif

        internal const int Arena = 0, Scope = 1, Native = 2;

        // Return addresses kept per entry, innermost first: the walk's import
        // stub when unoptimized, Add's own, the library's way in (3 at most),
        // then the program's, for the report: the place and two callers. No
        // more, as on x64 and Windows each frame costs a lookup in the
        // unwind tables (Platform.ZeroFrameWalk).
        private const int Depth = 8;

        // An arena's name is copied when it is listed: the string may be
        // freed before Main returns (one made in a scope).
        private const int NameCapacity = 40;

        private struct Entry
        {
            public nint Key;      // 0: free
            public nuint Size;    // bytes, for NativeMemory
            public fixed byte Name[NameCapacity]; // an arena's name, ASCII ('?' for the rest)
            public int NameLength;  // -1: none
            public int Kind;
            public int FrameCount;
            public int KeyFrames; // the frames that say where it was made
            public fixed long Frames[Depth];
        }

        private static Entry* s_entries;
        private static int s_capacity;  // a power of two, or 0
        private static int s_count;
        private static int s_lock;
        private static bool s_incomplete;
        private static int s_installed;
        private static delegate*<void> s_nextAtMainReturn;

        private static void Enter()
        {
            while (Interlocked.CompareExchange(ref s_lock, 1, 0) != 0) { }
        }

        private static void Leave() => Volatile.Write(ref s_lock, 0);

        private static int Slot(nint key, int capacity)
        {
            ulong h = (ulong)key * 0x9E3779B97F4A7C15UL;
            return (int)(h >> 40) & (capacity - 1);
        }

        // key made here: an arena's state, a scope's record, a block.
        // libraryFrames: the calls from the program's code to here, not
        // counting Add (Arena.Create's 1: Create itself). The callers keep
        // them out of line ([MethodImpl(NoInlining)]), so the count is the
        // same in every build, -O0 too. Entries are the same place when
        // those frames and the program's frame that called the library
        // match; the frames further out don't count, so a helper called
        // from several places is one place. (A loop the compiler unrolled
        // in that frame, calling the library itself, is several.)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Add(void* key, int kind, nuint size, string name, int libraryFrames)
        {
#if !WASM
            if (key == null)
                return;
            if (s_installed == 0 && Interlocked.CompareExchange(ref s_installed, 1, 0) == 0)
                s_nextAtMainReturn = Environment.AddAtMainReturn(&AtMainReturn);
            void** frames = stackalloc void*[Depth];
            int count = Platform.ZeroFrameWalk(frames, Depth);
            // No stack walk (UEFI's finds none; glibc's when its unwinder
            // won't load): no place to tell entries apart by, so none listed.
            if (count <= 0)
                return;
            if (count > Depth)
                count = Depth;
            // Add's own frame first: unoptimized (-O0), the walk's import
            // stub is a frame of its own before it. Add's is the one a few
            // bytes past Add's start.
            nint start = (nint)(delegate*<void*, int, nuint, string, int, void>)&Add;
            int skip = 0;
            for (int i = 0; i < count && i < 3; i++)
                if ((nuint)((nint)frames[i] - start) < 0x1000)
                {
                    skip = i;
                    break;
                }
            frames += skip;
            count -= skip;
            Entry entry = default;
            entry.Key = (nint)key;
            entry.Size = size;
            entry.NameLength = -1;
            if (name != null)
            {
                int length = name.Length < NameCapacity ? name.Length : NameCapacity;
                for (int i = 0; i < length; i++)
                {
                    char c = name[i];
                    entry.Name[i] = c >= 0x20 && c < 0x7F ? (byte)c : (byte)'?';
                }
                entry.NameLength = length;
            }
            entry.Kind = kind;
            entry.FrameCount = count;
            entry.KeyFrames = 1 + libraryFrames + 1;
            if (entry.KeyFrames > entry.FrameCount)
                entry.KeyFrames = entry.FrameCount;
            for (int i = 0; i < entry.FrameCount; i++)
                entry.Frames[i] = (long)frames[i];
            Enter();
            Insert(&entry);
            Leave();
#endif
        }

        // key is given back: no longer reported. One never added is ignored.
        internal static void Remove(void* key)
        {
            if (key == null)
                return;
            Enter();
            Take((nint)key, null);
            Leave();
        }

        // A block realloc moved: same place of making, new address and size.
        internal static void Move(void* from, void* to, nuint size)
        {
            Entry entry;
            Enter();
            if (Take((nint)from, &entry))
            {
                entry.Key = (nint)to;
                entry.Size = size;
                Insert(&entry);
            }
            Leave();
        }

        private static void Insert(Entry* entry)
        {
            if (s_incomplete)
                return;
            if ((s_count + 1) * 2 > s_capacity && !Grow())
            {
                s_incomplete = true;
                return;
            }
            int i = Slot(entry->Key, s_capacity);
            while (s_entries[i].Key != 0 && s_entries[i].Key != entry->Key)
                i = (i + 1) & (s_capacity - 1);
            if (s_entries[i].Key == 0)
                s_count++;
            s_entries[i] = *entry;
        }

        private static bool Grow()
        {
            int capacity = s_capacity == 0 ? 64 : s_capacity * 2;
            Entry* entries = (Entry*)Platform.calloc((nuint)capacity, (nuint)sizeof(Entry));
            if (entries == null)
                return false;
            for (int j = 0; j < s_capacity; j++)
            {
                if (s_entries[j].Key == 0)
                    continue;
                int i = Slot(s_entries[j].Key, capacity);
                while (entries[i].Key != 0)
                    i = (i + 1) & (capacity - 1);
                entries[i] = s_entries[j];
            }
            if (s_entries != null)
                Platform.free(s_entries);
            s_entries = entries;
            s_capacity = capacity;
            return true;
        }

        // Takes key's entry out (into taken, if not null); false if none.
        // Linear probing: the entries after it that belong at or before
        // its slot move back into the gap.
        private static bool Take(nint key, Entry* taken)
        {
            if (s_capacity == 0)
                return false;
            int mask = s_capacity - 1;
            int i = Slot(key, s_capacity);
            while (s_entries[i].Key != key)
            {
                if (s_entries[i].Key == 0)
                    return false;
                i = (i + 1) & mask;
            }
            if (taken != null)
                *taken = s_entries[i];
            s_count--;
            int gap = i;
            for (int j = (i + 1) & mask; s_entries[j].Key != 0; j = (j + 1) & mask)
            {
                int home = Slot(s_entries[j].Key, s_capacity);
                // j's entry may fill the gap if its home isn't in (gap, j].
                bool between = gap <= j ? home > gap && home <= j : home > gap || home <= j;
                if (!between)
                {
                    s_entries[gap] = s_entries[j];
                    gap = j;
                }
            }
            s_entries[gap].Key = 0;
            return true;
        }

        private static void AtMainReturn()
        {
            Write();
            // SAFETY: the check this one replaced, a static method.
            if (s_nextAtMainReturn != null)
                s_nextAtMainReturn();
        }

        // A group: entries of one kind made at the same place.
        private struct Group
        {
            public int First;   // an entry's index
            public int Count;
            public nuint Bytes;
        }

        private static bool SamePlace(Entry* a, Entry* b)
        {
            if (a->Kind != b->Kind || a->KeyFrames != b->KeyFrames)
                return false;
            for (int i = 0; i < a->KeyFrames; i++)
                if (a->Frames[i] != b->Frames[i])
                    return false;
            return true;
        }

        private static void Write()
        {
#if !WASM
            Enter();
            Group* groups = s_count == 0 ? null : (Group*)Platform.calloc((nuint)s_count, (nuint)sizeof(Group));
            int groupCount = 0;
            if (groups != null)
            {
                for (int i = 0; i < s_capacity; i++)
                {
                    Entry* entry = s_entries + i;
                    if (entry->Key == 0)
                        continue;
                    int g = 0;
                    while (g < groupCount && !SamePlace(s_entries + groups[g].First, entry))
                        g++;
                    if (g == groupCount)
                        groups[groupCount++].First = i;
                    groups[g].Count++;
                    groups[g].Bytes += entry->Size;
                }
                // The same order every run (the table's isn't: it follows
                // addresses): by kind, then most first.
                for (int i = 1; i < groupCount; i++)
                {
                    Group moving = groups[i];
                    int j = i - 1;
                    while (j >= 0 && Before(&moving, groups + j))
                    {
                        groups[j + 1] = groups[j];
                        j--;
                    }
                    groups[j + 1] = moving;
                }
                for (int g = 0; g < groupCount; g++)
                    if (groups[g].Count > 1)
                        WriteGroup(groups + g);
                Platform.free(groups);
            }
            if (s_incomplete || (s_count != 0 && groups == null))
                Text("leak report: out of memory for its list, so it may have missed some\n"u8);
            Leave();
#endif
        }

        private static bool Before(Group* a, Group* b)
        {
            int ka = s_entries[a->First].Kind, kb = s_entries[b->First].Kind;
            if (ka != kb)
                return ka < kb;
            if (a->Count != b->Count)
                return a->Count > b->Count;
            return a->Bytes > b->Bytes;
        }

        private static void WriteGroup(Group* group)
        {
#if !WASM
            Entry* entry = s_entries + group->First;
            Text("leak: "u8);
            Number((ulong)group->Count);
            if (entry->Kind == Arena)
            {
                Text(" arenas never destroyed"u8);
                if (entry->NameLength >= 0)
                {
                    Text(" (\""u8);
                    Platform.write(2, entry->Name, (nuint)entry->NameLength);
                    Text("\")"u8);
                }
                Text(", made at:\n"u8);
            }
            else if (entry->Kind == Scope)
                Text(" object scopes never disposed, opened at:\n"u8);
            else
            {
                Text(" NativeMemory blocks never freed ("u8);
                Number(group->Bytes);
                Text(" bytes), allocated at:\n"u8);
            }
            void** frames = stackalloc void*[Depth];
            for (int i = 0; i < entry->FrameCount; i++)
                frames[i] = (void*)entry->Frames[i];
            Environment.WriteFrames(frames, entry->FrameCount, true);
#endif
        }

        private static void Number(ulong number)
        {
            byte* buffer = stackalloc byte[20];
            int at = 20;
            do
            {
                buffer[--at] = (byte)('0' + number % 10);
                number /= 10;
            }
            while (number != 0);
            Platform.write(2, buffer + at, (nuint)(20 - at));
        }

        private static void Text(ReadOnlySpan<byte> text)
        {
            fixed (byte* p = text)
                Platform.write(2, p, (nuint)text.Length);
        }
    }
}
