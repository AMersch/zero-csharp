// Test: System.Guid's formatting, bytes and order, sized for a small machine;
// parsing is in SmallGuidParsing.cs, as on a Commodore 64 the two don't fit
// in one program beside a test, and new random ones (Guid.NewGuid,
// CreateVersion7) in CryptoRandom.cs, for the targets with a source of random
// bytes. scripts/guid-check compares every member with .NET's on millions of
// values. Every expected value is what .NET 11 gives. It runs on every target.
// Exit code = number of failed checks.
// Build: ./build.sh SmallGuids
//
// The Small samples print with Console.Write pieces, not $"...": formatting
// a line costs a small machine several KB, and these are about what fits.

using System;
using System.Runtime.CompilerServices;

namespace SmallGuidsSample;

public static class Program
{
    static int s_failures;
    static int s_sectionChecks;
    static int s_sectionFailures;

    static void End(string section)
    {
        Console.Write(s_sectionFailures == 0 ? "PASS " : "FAIL ");
        Console.Write(section);
        Console.Write(" (");
        Console.Write(s_sectionChecks);
        Console.WriteLine(" checks)");
        s_failures += s_sectionFailures;
        s_sectionChecks = 0;
        s_sectionFailures = 0;
    }

    static void Check(string name, bool ok)
    {
        s_sectionChecks++;
        if (!ok)
        {
            s_sectionFailures++;
            Console.Write("  failed: ");
            Console.WriteLine(name);
        }
    }

    // Text the optimizer can't see through. (Always false: see SmallIntegers.cs.)
    static bool s_never;
    [MethodImpl(MethodImplOptions.NoInlining)] static string T(string text) => s_never ? "" : text;

    static bool Bytes(byte[] bytes, string hex) => Convert.ToHexString(bytes) == hex;

    // A Guid from its 32 hex digits, in the order they print.
    static Guid G(string hex) => new Guid(Convert.FromHexString(T(hex)), true);

    public static int Main()
    {
        s_never = false;

        Guid g = G("CA761232ED4211CEBACD00AA0057B223");
        Check("D", g.ToString() == "ca761232-ed42-11ce-bacd-00aa0057b223");
        Check("N", g.ToString(T("N")) == "ca761232ed4211cebacd00aa0057b223");
        Check("B", g.ToString(T("B")) == "{ca761232-ed42-11ce-bacd-00aa0057b223}");
        Check("P", g.ToString(T("p")) == "(ca761232-ed42-11ce-bacd-00aa0057b223)");
        Check("X", g.ToString(T("X")) == "{0xca761232,0xed42,0x11ce,{0xba,0xcd,0x00,0xaa,0x00,0x57,0xb2,0x23}}");
        Span<char> chars = stackalloc char[40];
        Check("TryFormat", g.TryFormat(chars, out int written, T("N")) && written == 32 && chars[31] == '3');
        Span<byte> utf8 = stackalloc byte[38];
        Check("TryFormat UTF-8", g.TryFormat(utf8, out written, T("B")) && written == 38 && utf8[37] == '}');
        Check("TryFormat too small", !g.TryFormat(utf8.Slice(0, 37), out written, T("B")) && written == 0);
        End("format");

        Check("bytes", Bytes(g.ToByteArray(), "321276CA42EDCE11BACD00AA0057B223"));
        Check("big-endian bytes", Bytes(g.ToByteArray(true), "CA761232ED4211CEBACD00AA0057B223"));
        Check("from bytes", new Guid(g.ToByteArray()) == g);
        Check("from fields", new Guid(unchecked((int)0xCA761232), unchecked((short)0xED42), 0x11CE, 0xBA, 0xCD, 0x00, 0xAA, 0x00, 0x57, 0xB2, 0x23) == g);
        Check("Version, Variant", g.Version == 1 && g.Variant == 11);
        Check("GetHashCode", g.GetHashCode() == 1376413130);
        Check("Empty", Guid.Empty == default && Guid.Empty.ToString(T("N")) == "00000000000000000000000000000000");
        Check("AllBitsSet", Guid.AllBitsSet.ToString() == "ffffffff-ffff-ffff-ffff-ffffffffffff");
        Guid high = G("80000000000000000000000000000000");
        Guid low = G("7FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF");
        Check("unsigned order", high > low && low < high && high.CompareTo(low) == 1 && low.CompareTo(high) == -1);
        // By field, not by byte: 0x0100 in the first field is more than 0xff.
        Check("field order", G("00000100000000000000000000000000") > G("000000FFFFFF00000000000000000000"));
        Check("equality", g.Equals(G("CA761232ED4211CEBACD00AA0057B223")) && g != low && g.CompareTo(g) == 0);
        End("bytes and order");

        Console.WriteLine(s_failures == 0 ? "All checks passed." : "Some checks failed.");
        return s_failures;
    }
}
