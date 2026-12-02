// Example: equality, hash codes, order and printing as .NET 11 has them:
// NaN hash codes, Nullable<T>'s methods and tuples.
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

        string a = new string('a', Opaque(3)), b = new string('a', Opaque(3));
        var byTuple = new Dictionary<(string, int), int> { { (a, 1), 5 } };
        Check("a tuple key with an equal string at another address",
            byTuple.ContainsKey((b, 1)) && new HashSet<(string, int)> { (a, 1) }.Contains((b, 1)));
        Check("tuple equality and hash",
            EqualityComparer<(string, int)>.Default.Equals((a, 1), (b, 1))
            && (a, 1).GetHashCode() == (b, 1).GetHashCode()
            && (a, 1).Equals((object)(b, 1)) && !(a, 1).Equals((object)1));
        Check("tuples print as in .NET",
            (1, Opaque(2)).ToString() == "(1, 2)"
            && (1, "x", (string)null).ToString() == "(1, x, )"
            && (1, 2, 3, 4, 5, 6, 7, 8, Opaque(9)).ToString() == "(1, 2, 3, 4, 5, 6, 7, 8, 9)"
            && new ValueTuple<int>(Opaque(1)).ToString() == "(1)");
        var eight = (1, 2, 3, 4, 5, 6, 7, a);
        Check("eight items and more", eight.Equals((1, 2, 3, 4, 5, 6, 7, b)) && !eight.Equals((1, 2, 3, 4, 5, 6, 7, "b")));
        Check("tuples order item by item",
            (1, Opaque(2)).CompareTo((1, 3)) < 0
            && Comparer<(int, string)>.Default.Compare((1, "b"), (1, Opaque("a"))) > 0);
        var pairs = new List<(int, string)> { (2, "b"), (1, "z"), (2, "a") };
        pairs.Sort();
        Check("and sort", pairs[0] == (1, "z") && pairs[1] == (2, "a") && pairs[2] == (2, "b"));
        Section("tuples");

        Console.WriteLine(s_failures == 0 ? "All checks passed." : s_failures + " checks failed.");
        return s_failures;
    }
}
