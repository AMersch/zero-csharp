// Example: equality, hash codes, order and printing as .NET 11 has them:
// NaN hash codes and Nullable<T>'s methods.
// Exit code = number of failed checks.
// Build: ./build.sh Equality

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace EqualitySample;

public static class Program
{
    static int s_failures;
    static int s_sectionChecks;
    static int s_sectionFailures;

    static void Section(string section)
    {
        Console.WriteLine((s_sectionFailures == 0 ? "PASS " : "FAIL ") + section + " (" + s_sectionChecks + " checks)");
        s_sectionChecks = 0;
        s_sectionFailures = 0;
    }

    static void Check(string name, bool ok)
    {
        s_sectionChecks++;
        if (!ok)
        {
            s_failures++;
            s_sectionFailures++;
            Console.WriteLine("  FAIL: " + name);
        }
    }

    // Hide values from the optimizer, which would otherwise work the checks
    // out at build time and never run the code being tested.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static double Opaque(double value) => value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static float Opaque(float value) => value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Opaque(int value) => value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static string Opaque(string value) => value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int? Opaque(int? value) => value;

    static string Show<T>(T value) => value.ToString();

    static int Main()
    {
        double positiveNaN = BitConverter.Int64BitsToDouble(Opaque(0x7FF8) * 0x1000000000000L);
        float positiveNaNf = BitConverter.Int32BitsToSingle(Opaque(0x7FC0) << 16);
        Check("every NaN hashes alike",
            double.NaN.GetHashCode() == 2146435072
            && positiveNaN.GetHashCode() == 2146435072
            && float.NaN.GetHashCode() == 2139095040
            && positiveNaNf.GetHashCode() == 2139095040);
        Check("and so do 0 and -0",
            Opaque(0.0).GetHashCode() == 0 && (-Opaque(0.0)).GetHashCode() == 0
            && (-Opaque(0f)).GetHashCode() == 0
            && Opaque(1.5).GetHashCode() == 1073217536
            && Opaque(1.5f).GetHashCode() == 1069547520);
        var byDouble = new Dictionary<double, int> { { double.NaN, 1 } };
        Check("a NaN key finds a NaN with other bits", byDouble.ContainsKey(positiveNaN));
        Section("NaN hash codes");

        int? some = Opaque((int?)5), none = Opaque((int?)null);
        Check("Nullable.ToString", some.ToString() == "5" && none.ToString() == "");
        Check("Nullable.GetHashCode",
            none.GetHashCode() == 0 && some.GetHashCode() == 5.GetHashCode());
        Check("Nullable.Equals",
            none.Equals(null) && some.Equals(5) && !some.Equals(null) && !some.Equals(5L));
        Check("and in generic code", Show(some) == "5" && Show(none) == "");
        Section("Nullable methods");

        Console.WriteLine(s_failures == 0 ? "All checks passed." : s_failures + " checks failed.");
        return s_failures;
    }
}
