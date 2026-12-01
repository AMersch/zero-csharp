// Test: text to System.Guid in .NET's five formats, sized for a small machine
// (SmallGuids.cs does the rest). Every Parse reaches every format, with
// .NET's leniencies; scripts/guid-check compares them with .NET's on millions
// of strings. Every expected value is what .NET 11 gives. It runs on every
// target.
// Exit code = number of failed checks.
// Build: ./build.sh SmallGuidParsing
//
// The Small samples print with Console.Write pieces, not $"...": formatting
// a line costs a small machine several KB, and these are about what fits.

using System;
using System.Runtime.CompilerServices;

namespace SmallGuidParsingSample;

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

    public static int Main()
    {
        s_never = false;

        Guid g = new Guid(unchecked((int)0xCA761232), unchecked((short)0xED42), 0x11CE, 0xBA, 0xCD, 0x00, 0xAA, 0x00, 0x57, 0xB2, 0x23);
        Check("D", Guid.Parse(T("CA761232-ED42-11CE-BACD-00AA0057B223")) == g);
        Check("N", Guid.Parse(T("ca761232ed4211cebacd00aa0057b223")) == g);
        Check("B, trimmed", Guid.Parse(T(" {ca761232-ed42-11ce-bacd-00aa0057b223}\t")) == g);
        Check("X with spaces, short groups", Guid.Parse(T("{ 0xca761232, 0xed42, 0x11ce, {0xba, 0xcd, 0x0, 0xaa, 0x00000, 0x57, 0xb2, 0x23}}")) == g);
        Check("X without 0x", !Guid.TryParse(T("{0xca761232,0xed42,0x11ce,{0xba,0xcd,0,0xaa,0x00,0x57,0xb2,0x23}}"), out _));
        Check("0x inside D", Guid.Parse(T("0x761232-ed42-11ce-bacd-00aa0057b223")) == new Guid(0x761232, unchecked((short)0xED42), 0x11CE, 0xBA, 0xCD, 0x00, 0xAA, 0x00, 0x57, 0xB2, 0x23));
        Check("too short", !Guid.TryParse(T("ca761232-ed42-11ce-bacd-00aa0057b22"), out Guid bad) && bad == Guid.Empty);
        Check("ParseExact", Guid.ParseExact(T("ca761232ed4211cebacd00aa0057b223"), T("N")) == g);
        Check("UTF-8", Guid.Parse("ca761232-ed42-11ce-bacd-00aa0057b223"u8) == g);
        End("parse");

        Console.WriteLine(s_failures == 0 ? "All checks passed." : "Some checks failed.");
        return s_failures;
    }
}
