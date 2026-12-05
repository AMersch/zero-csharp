// Test: Unsafe.ReadUnaligned and WriteUnaligned, BinaryPrimitives and Guid at
// every address, aligned or not: 2-, 4- and 8-byte integers, float, double
// and Guid (Guid's own reads and writes, and Unsafe's copy of a 16-byte
// value) at offsets 0 to 7 of a buffer, checked byte by byte. On a Cortex-M
// an 8-byte value at an odd address faulted (LDRD/STRD) before the
// microcontrollers' Unsafe copied bytes. It runs on every target. Exit code
// = number of failed checks.
// Build: ./build.sh SmallUnaligned

using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace SmallUnalignedSample;

public static class Program
{
    static int s_checks, s_failures;

    // A seed the build can't know, so the reads and writes stay in the
    // program (s_never is never true, which the build doesn't know either).
    static bool s_never;
    [MethodImpl(MethodImplOptions.NoInlining)] static int I(int value) => s_never ? 0 : value;

    static void Check(string name, int offset, bool ok)
    {
        s_checks++;
        if (!ok)
        {
            s_failures++;
            Console.WriteLine($"  failed: {name} at offset {offset}");
        }
    }

    // The buffer holds seed, seed + 1, ...: what a value of n bytes at
    // offset reads, little-endian, from its bytes.
    static ulong Expected(byte[] buffer, int offset, int n)
    {
        ulong value = 0;
        for (int i = n - 1; i >= 0; i--)
            value = value << 8 | buffer[offset + i];
        return value;
    }

    static void Fill(byte[] buffer, int seed)
    {
        for (int i = 0; i < buffer.Length; i++)
            buffer[i] = (byte)(seed + i);
    }

    public static int Main()
    {
        int seed = I(0x31);
        byte[] buffer = new byte[32];
        byte[] output = new byte[32];
        unsafe
        {
            // SAFETY: every read and write is of at most 8 bytes at offsets
            // 0 to 7 of a 32-byte buffer (the Guid's 16 too), inside it,
            // and the Guids' writes the same in a second buffer.
            for (int offset = 0; offset < 8; offset++)
            {
                Fill(buffer, seed);
                ref byte at = ref buffer[offset];
                Check("ReadUnaligned<short>", offset, (ushort)Unsafe.ReadUnaligned<short>(in at) == Expected(buffer, offset, 2));
                Check("ReadUnaligned<int>", offset, (uint)Unsafe.ReadUnaligned<int>(in at) == Expected(buffer, offset, 4));
                Check("ReadUnaligned<long>", offset, (ulong)Unsafe.ReadUnaligned<long>(in at) == Expected(buffer, offset, 8));
                Check("ReadUnaligned<float>", offset, BitConverter.SingleToUInt32Bits(Unsafe.ReadUnaligned<float>(in at)) == Expected(buffer, offset, 4));
                Check("ReadUnaligned<double>", offset, BitConverter.DoubleToUInt64Bits(Unsafe.ReadUnaligned<double>(in at)) == Expected(buffer, offset, 8));

                ReadOnlySpan<byte> span = buffer.AsSpan(offset);
                Check("ReadInt64LittleEndian", offset, (ulong)BinaryPrimitives.ReadInt64LittleEndian(span) == Expected(buffer, offset, 8));
                Check("ReadUInt32BigEndian", offset, BinaryPrimitives.ReadUInt32BigEndian(span) == BinaryPrimitives.ReverseEndianness((uint)Expected(buffer, offset, 4)));

                // Guid's own reads and writes, and Unsafe's copy of a value
                // over 8 bytes (its out-of-line loop), at the same offset of
                // a second buffer, compared byte by byte.
                Guid guid = new Guid(span.Slice(0, 16));
                Span<byte> back = output.AsSpan(offset, 16);
                back.Clear();
                guid.TryWriteBytes(back);
                Check("Guid round trip", offset, back.SequenceEqual(span.Slice(0, 16)));
                Check("ReadUnaligned<Guid>", offset, Unsafe.ReadUnaligned<Guid>(in at) == guid);
                back.Clear();
                Unsafe.WriteUnaligned(ref output[offset], guid);
                Check("WriteUnaligned<Guid>", offset, back.SequenceEqual(span.Slice(0, 16)));

                // Writes: each value back over the same bytes, then the bytes
                // compared with what was there.
                long value = Unsafe.ReadUnaligned<long>(in at);
                Fill(buffer, 0);
                Unsafe.WriteUnaligned(ref buffer[offset], value);
                Check("WriteUnaligned<long>", offset, (ulong)Unsafe.ReadUnaligned<long>(in buffer[offset]) == (ulong)value);
                Unsafe.WriteUnaligned(ref buffer[offset], (int)value);
                Check("WriteUnaligned<int>", offset, Expected(buffer, offset, 4) == (uint)value);
                BinaryPrimitives.WriteInt64BigEndian(buffer.AsSpan(offset), value);
                Check("WriteInt64BigEndian", offset, Expected(buffer, offset, 8) == BinaryPrimitives.ReverseEndianness((ulong)value));
                Unsafe.WriteUnaligned(ref buffer[offset], BitConverter.UInt64BitsToDouble((ulong)value));
                Check("WriteUnaligned<double>", offset, Expected(buffer, offset, 8) == (ulong)value);
            }
        }

        if (s_failures == 0)
            Console.WriteLine($"PASS Unaligned ({s_checks} checks)");
        else
            Console.WriteLine($"FAIL Unaligned ({s_failures} of {s_checks} checks failed)");
        return s_failures;
    }
}
