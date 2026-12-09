// The properties scripts/prove/check.sh proves for every input.
//
// Each [Prove] method returns true for every argument, or Z3 names one where
// it doesn't. Write the reference the plain way (a bit at a time, a loop
// with a constant bound): it is the specification, and the code under test
// is the clever one. Prove.Assume(c) limits the inputs.

using System;
using System.Numerics;

[AttributeUsage(AttributeTargets.Method)]
sealed class ProveAttribute : Attribute;

// The check must find a counterexample: these test the check itself.
[AttributeUsage(AttributeTargets.Method)]
sealed class ProveFailsAttribute : Attribute;

static class Prove
{
    // A precondition: the proof covers only inputs where c holds.
    public static void Assume(bool c) { }
}

static class Specs
{
    // ---- references

    static int RefPopCount(ulong v, int bits)
    {
        int count = 0;
        for (int i = 0; i < bits; i++)
            if (((v >> i) & 1) != 0)
                count++;
        return count;
    }

    static int RefLeadingZeros(ulong v, int bits)
    {
        int count = 0;
        for (int i = bits - 1; i >= 0; i--)
        {
            if (((v >> i) & 1) != 0)
                break;
            count++;
        }
        return count;
    }

    static int RefTrailingZeros(ulong v, int bits)
    {
        int count = 0;
        for (int i = 0; i < bits; i++)
        {
            if (((v >> i) & 1) != 0)
                break;
            count++;
        }
        return count;
    }

    // ---- System.Numerics.BitOperations: the software paths

    [Prove] static bool PopCount32(uint v) => BitOperations.PopCount(v) == RefPopCount(v, 32);
    [Prove] static bool PopCount64(ulong v) => BitOperations.PopCount(v) == RefPopCount(v, 64);
    [Prove] static bool PopCountNative(nuint v) => BitOperations.PopCount(v) == RefPopCount(v, sizeof(nuint) * 8);

    [Prove] static bool LeadingZeroCount32(uint v) => BitOperations.LeadingZeroCount(v) == RefLeadingZeros(v, 32);
    [Prove] static bool LeadingZeroCount64(ulong v) => BitOperations.LeadingZeroCount(v) == RefLeadingZeros(v, 64);

    [Prove] static bool TrailingZeroCount32(uint v) => BitOperations.TrailingZeroCount(v) == RefTrailingZeros(v, 32);
    [Prove] static bool TrailingZeroCount64(ulong v) => BitOperations.TrailingZeroCount(v) == RefTrailingZeros(v, 64);

    // .NET: the position of the highest set bit, 0 for 0.
    [Prove] static bool Log2_32(uint v) => BitOperations.Log2(v) == (v == 0 ? 0 : 31 - RefLeadingZeros(v, 32));
    [Prove] static bool Log2_64(ulong v) => BitOperations.Log2(v) == (v == 0 ? 0 : 63 - RefLeadingZeros(v, 64));

    [Prove] static bool IsPow2_Int(int v) => BitOperations.IsPow2(v) == (v > 0 && RefPopCount((uint)v, 32) == 1);
    [Prove] static bool IsPow2_ULong(ulong v) => BitOperations.IsPow2(v) == (RefPopCount(v, 64) == 1);

    // .NET: the smallest power of 2 not below v; 0 for 0 and above 2^31.
    [Prove]
    static bool RoundUpToPowerOf2_32(uint v)
    {
        uint r = BitOperations.RoundUpToPowerOf2(v);
        if (v == 0 || v > 1u << 31)
            return r == 0;
        return RefPopCount(r, 32) == 1 && r >= v && r / 2 < v;
    }

    [Prove]
    static bool RoundUpToPowerOf2_64(ulong v)
    {
        ulong r = BitOperations.RoundUpToPowerOf2(v);
        if (v == 0 || v > 1ul << 63)
            return r == 0;
        return RefPopCount(r, 64) == 1 && r >= v && r / 2 < v;
    }

    // Counts are taken modulo the width, so any int is a valid count.
    [Prove]
    static bool RotateLeft32(uint v, int k)
    {
        int s = k & 31;
        uint expected = 0;
        for (int i = 0; i < 32; i++)
            if (((v >> i) & 1) != 0)
                expected |= 1u << ((i + s) & 31);
        return BitOperations.RotateLeft(v, k) == expected;
    }

    [Prove]
    static bool RotateLeft64(ulong v, int k)
    {
        int s = k & 63;
        ulong expected = 0;
        for (int i = 0; i < 64; i++)
            if (((v >> i) & 1) != 0)
                expected |= 1ul << ((i + s) & 63);
        return BitOperations.RotateLeft(v, k) == expected;
    }

    // With RotateLeft proved against the reference, the round trips prove
    // RotateRight is its inverse.
    [Prove] static bool RotateRoundTrip32(uint v, int k) => BitOperations.RotateRight(BitOperations.RotateLeft(v, k), k) == v;
    [Prove] static bool RotateRoundTrip64(ulong v, int k) => BitOperations.RotateRight(BitOperations.RotateLeft(v, k), k) == v;

    // ---- The check itself: checked arithmetic and conversions

    // Checked 64-bit arithmetic works at 128 bits: -1 must stay -1 there.
    [Prove] static bool CheckedAddMinusOne(long x) { Prove.Assume(x != long.MinValue); return checked(x + -1L) == x - 1; }
    [ProveFails] static bool CheckedAddMinusOneOverflows(long x) => checked(x + -1L) == x - 1;
    [ProveFails] static bool CheckedMulOverflows(ulong x) => checked(x * 3) / 3 == x;

    [Prove] static bool CheckedNarrow(int v) { Prove.Assume(v >= 0 && v <= 255); return checked((byte)v) == v; }
    [ProveFails] static bool CheckedNarrowOverflows(int v) => checked((byte)v) == (v & 0xFF);
    [Prove] static bool CheckedWiden(int v) { Prove.Assume(v >= 0); return checked((ulong)v) == (ulong)(long)v; }
    [ProveFails] static bool CheckedWidenNegative(int v) => checked((ulong)v) != 0 || v == 0;
    [ProveFails] static bool CheckedUnsignedToInt(uint v) => checked((int)v) >= 0;

    // A planted mistake: the check must name an input.
    [ProveFails] static bool WrongPopCount(uint v) => BitOperations.PopCount(v) == RefPopCount(v & 0x7FFFFFFF, 32);
    // Debug.Assert without a message passes null for it.
    [ProveFails] static bool AssertWithoutMessage(uint v) { System.Diagnostics.Debug.Assert(v != 7); return true; }

    // ---- System.Math

    [Prove]
    static bool ClampInt(int v, int min, int max)
    {
        Prove.Assume(min <= max);
        int r = Math.Clamp(v, min, max);
        return r == (v < min ? min : v > max ? max : v);
    }

    // .NET throws OverflowException for MinValue (without the Assume, the
    // check reports that throw); every other value has its magnitude.
    [Prove] static bool AbsInt(int v) { Prove.Assume(v != int.MinValue); int r = Math.Abs(v); return r >= 0 && (r == v || r == -v); }
    [Prove] static bool AbsLong(long v) { Prove.Assume(v != long.MinValue); long r = Math.Abs(v); return r >= 0 && (r == v || r == -v); }
    [Prove] static bool AbsShort(short v) { Prove.Assume(v != short.MinValue); short r = Math.Abs(v); return r >= 0 && (r == v || r == -v); }
    [Prove] static bool AbsSByte(sbyte v) { Prove.Assume(v != sbyte.MinValue); sbyte r = Math.Abs(v); return r >= 0 && (r == v || r == -v); }
    // MinValue has no absolute value: Abs throws, as on .NET (it returned
    // MinValue before #452). These fail only by the throw.
    [ProveFails] static bool AbsIntMinValueThrows(int v) { Prove.Assume(v == int.MinValue); _ = Math.Abs(v); return true; }
    [ProveFails] static bool AbsLongMinValueThrows(long v) { Prove.Assume(v == long.MinValue); _ = Math.Abs(v); return true; }
    [ProveFails] static bool AbsShortMinValueThrows(short v) { Prove.Assume(v == short.MinValue); _ = Math.Abs(v); return true; }
    [ProveFails] static bool AbsSByteMinValueThrows(sbyte v) { Prove.Assume(v == sbyte.MinValue); _ = Math.Abs(v); return true; }
}
