// Test: integers from UTF-8 bytes, int.Parse(ReadOnlySpan<byte>) and the
// rest, as .NET 8 and later read them, sized for a small machine. On its own,
// apart from SmallParsing.cs, so each shows what it costs a Commodore 64
// (./build.sh --c64); so are the styles other than the default, from chars
// as well. Every expected value is what .NET 11 gives. It runs on
// every target.
// Exit code = number of failed checks.
// Build: ./build.sh SmallUtf8Parsing
//
// The Small samples print with Console.Write pieces, not $"...": formatting
// a line costs a small machine several KB, and these are about what fits.

using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace SmallUtf8ParsingSample;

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

    // Text as UTF-8 bytes the optimizer can't see through. (Always false:
    // see SmallIntegers.cs. ASCII only: a byte a char.)
    static bool s_never;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static byte[] U(string text)
    {
        var bytes = new byte[s_never ? 0 : text.Length];
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)text[i];
        return bytes;
    }

    [MethodImpl(MethodImplOptions.NoInlining)] static string T(string text) => s_never ? "" : text;

    public static int Main()
    {
        s_never = false;

        Check("ushort", ushort.Parse(U("65535")) == ushort.MaxValue);
        Check("ushort too large", !ushort.TryParse(U("65536"), out ushort u16) && u16 == 0);
        Check("whitespace and a sign", int.Parse(U(" -17 ")) == -17);
        Check("not a number", !int.TryParse(U("4x"), out int value) && value == 0);
        Check("not UTF-8", !int.TryParse(new byte[] { 0x34, (byte)(s_never ? 0 : 0xFF) }, out value));
        Check("leading zeros", int.Parse(U("000000000042")) == 42);
        Check("10 digits", uint.Parse(U("4294967295")) == uint.MaxValue && !int.TryParse(U("2147483648"), out value));
        Check("long", long.Parse(U("-9223372036854775808")) == long.MinValue);
        Check("ulong", ulong.Parse(U("18446744073709551615")) == ulong.MaxValue
            && !ulong.TryParse(U("18446744073709551616"), out _));
        End("integers");

        Check("hex", int.Parse(U("7fffFFFF"), NumberStyles.HexNumber) == int.MaxValue);
        Check("thousands", int.Parse(U("1,234"), NumberStyles.Number, null) == 1234);
        Check("hex from chars", int.Parse(T("7fffFFFF"), NumberStyles.HexNumber) == int.MaxValue);
        Check("hex is the bits", short.Parse(T("FFFF"), NumberStyles.HexNumber) == -1);
        Check("thousands from chars", int.Parse(T("1,234"), NumberStyles.Number) == 1234);
        End("styles");

        Console.WriteLine(s_failures == 0 ? "All checks passed." : "Some checks failed.");
        return s_failures;
    }
}
