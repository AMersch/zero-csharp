using System.Runtime.CompilerServices;
using System.Threading;

namespace System.Runtime
{
    // Opt-in diagnostics only: no managed allocation, including while reporting.
    // Headers let collections subtract arrays they explicitly free. The site
    // table is bounded; sites past its limit share an "other sites" bucket.
    internal static unsafe class AllocationReport
    {
#if WASM
        internal static bool Enabled => false;
#else
        [System.Diagnostics.CodeAnalysis.FeatureSwitchDefinition("Zero.Diagnostics.AllocationReport")]
        internal static bool Enabled => false;
#endif

        private const int Capacity = 1024;
        // A site is the first Depth frames in the program, of Walk asked
        // for. The first several are zerocore's own way to the memory (this
        // class, RuntimeExports, RhpNewArray, String.FastAllocateString,
        // String.Concat, a collection's growth), the same for every caller:
        // with too few frames, two loops that concatenate strings would be
        // one site. Their names are left out when the report is named.
        private const int Depth = 16;
        private const int Walk = 32;
        private const int Top = 20;

        private struct Site
        {
            public fixed ulong Frames[Depth];
            public ulong Bytes;
            public ulong Count;
            public bool Used;
        }

        // sizeof(Header) preserves the 8-byte alignment objects require.
        private struct Header
        {
            public Site* Site;
            public nuint Size;
        }

        private static Site* s_sites;
        private static int s_lock;
        private static bool s_reported;
        private static ulong s_unattributedBytes;
        private static ulong s_unattributedCount;

        private static void Enter()
        {
            while (Interlocked.CompareExchange(ref s_lock, 1, 0) != 0) { }
        }

        private static void Leave() => Volatile.Write(ref s_lock, 0);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void* Allocate(nuint size)
        {
            if (size > unchecked((nuint)(-1)) - (nuint)sizeof(Header))
                return null;
            Header* memory = (Header*)Platform.calloc(1, size + (nuint)sizeof(Header));
            if (memory == null)
                return null;
            memory->Size = size;

            ulong* offsets = stackalloc ulong[Depth];
            for (int i = 0; i < Depth; i++)
                offsets[i] = 0;
#if !WASM
            void** frames = stackalloc void*[Walk];
            int count = Platform.ZeroBacktrace(frames, Walk);
            byte* start = Platform.ZeroImageStart();
            byte* end = Platform.ZeroImageEnd();
            int kept = 0;
            for (int i = 0; i < count && kept < Depth; i++)
            {
                byte* address = (byte*)frames[i];
                if (address >= start && address < end)
                    offsets[kept++] = (ulong)(address - start);
            }
#endif
            uint hash = 0;
            for (int i = 0; i < Depth; i++)
                hash = (hash ^ (uint)offsets[i] ^ (uint)(offsets[i] >> 32)) * 16777619;

            Enter();
            if (s_sites == null)
                s_sites = (Site*)Platform.calloc(Capacity + 1, (nuint)sizeof(Site));
            // Diagnostics must not turn a successful allocation into a failure.
            // A null Site header also makes freeing it safe if the table failed.
            if (s_sites != null)
            {
                Site* site = s_sites + Capacity;
                for (int probe = 0; probe < Capacity; probe++)
                {
                    Site* candidate = s_sites + ((hash + (uint)probe) & (Capacity - 1));
                    bool match = true;
                    if (candidate->Used)
                    {
                        for (int i = 0; i < Depth; i++)
                            if (candidate->Frames[i] != offsets[i])
                                match = false;
                    }
                    else
                    {
                        candidate->Used = true;
                        for (int i = 0; i < Depth; i++)
                            candidate->Frames[i] = offsets[i];
                    }
                    if (match)
                    {
                        site = candidate;
                        break;
                    }
                }
                site->Bytes += (ulong)size;
                site->Count++;
                memory->Site = site;
            }
            else
            {
                s_unattributedBytes += (ulong)size;
                s_unattributedCount++;
            }
            Leave();
            return memory + 1;
        }

        internal static void Free(void* pointer)
        {
            Header* memory = (Header*)pointer - 1;
            Enter();
            if (memory->Site != null)
            {
                memory->Site->Bytes -= (ulong)memory->Size;
                memory->Site->Count--;
            }
            else
            {
                s_unattributedBytes -= (ulong)memory->Size;
                s_unattributedCount--;
            }
            Leave();
            Platform.free(memory);
        }

        internal static void Write()
        {
            Enter();
            if (s_reported)
            {
                Leave();
                return;
            }
            s_reported = true;
            ulong bytes = s_unattributedBytes, count = s_unattributedCount;
            int sites = 0;
            for (int i = 0; s_sites != null && i <= Capacity; i++)
            {
                bytes += s_sites[i].Bytes;
                count += s_sites[i].Count;
                if (i < Capacity && s_sites[i].Count != 0)
                    sites++;
            }
            Text("never freed: "u8);
            Totals(bytes, count);
            Text("\n"u8);

            // Keep the table intact: other threads may still be allocating or
            // freeing while the process exits. Only the small ranking is local.
            int* selected = stackalloc int[Top];
            byte* line = stackalloc byte[3 + Depth * 20];
            int shown = 0;
            for (; shown < Top; shown++)
            {
                int best = -1;
                for (int i = 0; s_sites != null && i < Capacity; i++)
                {
                    if (s_sites[i].Count == 0)
                        continue;
                    bool seen = false;
                    for (int j = 0; j < shown; j++)
                        if (selected[j] == i)
                            seen = true;
                    if (!seen && (best < 0 || s_sites[i].Bytes > s_sites[best].Bytes))
                        best = i;
                }
                if (best < 0)
                    break;
                selected[shown] = best;
                Site* site = s_sites + best;
                Text("  "u8);
                Totals(site->Bytes, site->Count);
                if (site->Frames[0] == 0)
                {
                    Text(" (unknown call site)\n"u8);
                    continue;
                }
                Text("\n"u8);
                int length = 0;
                line[length++] = (byte)'a';
                line[length++] = (byte)'t';
                for (int i = 0; i < Depth && site->Frames[i] != 0; i++)
                {
                    line[length++] = (byte)' ';
                    line[length++] = (byte)'+';
                    line[length++] = (byte)'0';
                    line[length++] = (byte)'x';
                    ulong offset = site->Frames[i];
                    int digits = 1;
                    while (digits < 16 && (offset >> (digits * 4)) != 0)
                        digits++;
                    for (int d = digits - 1; d >= 0; d--)
                    {
                        int nibble = (int)(offset >> (d * 4)) & 15;
                        line[length++] = (byte)(nibble < 10 ? '0' + nibble : 'a' + nibble - 10);
                    }
                }
                line[length++] = (byte)'\n';
                Platform.write(2, line, (nuint)length);
#if !WASM
                Environment.CopyTrace(line, length);
#endif
            }
            Site* other = s_sites == null ? null : s_sites + Capacity;
            if (other != null && other->Count != 0)
            {
                Text("  "u8);
                Totals(other->Bytes, other->Count);
                Text(" (other sites)\n"u8);
            }
            if (s_unattributedCount != 0)
            {
                Text("  "u8);
                Totals(s_unattributedBytes, s_unattributedCount);
                Text(" (site table unavailable)\n"u8);
            }
            if (sites > shown)
                Text("  (top 20 sites; totals include all sites)\n"u8);
            Leave();
        }

        private static void Totals(ulong bytes, ulong count)
        {
            Number(bytes);
            Text(" bytes in "u8);
            Number(count);
            Text(" allocations"u8);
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
