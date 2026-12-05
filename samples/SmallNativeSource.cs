// Test: a routine with a native version for some targets and C# for the rest,
// picked when the program is built (docs/how-to/write-c-and-assembly.md). No
// target here has the native file, so every one runs the C#, and none links
// the import: zn_sum_bytes is defined nowhere. The SDK's test (sdk/test,
// native_source) builds the native side. It runs on every target.
// Exit code = 0, or 1 if the sums are wrong.
// Build: ./build.sh SmallNativeSource

using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace SmallNativeSourceSample;

// docs:switch
static class Bytes
{
    // True only in the builds that compile a ZeroNativeSource
    // with Feature="Samples.Bytes.NativeSum".
    [FeatureSwitchDefinition("Samples.Bytes.NativeSum")]
    static bool HasNativeSum => false;

    [DllImport("libc", EntryPoint = "zn_sum_bytes")]
    static unsafe extern int NativeSum(byte* bytes, int count);

    public static int Sum(ReadOnlySpan<byte> bytes)
    {
        if (HasNativeSum)
        {
            unsafe
            {
                // SAFETY: the routine reads count bytes of the span.
                fixed (byte* p = bytes)
                    return NativeSum(p, bytes.Length);
            }
        }
        int sum = 0;
        foreach (byte b in bytes)
            sum += b;
        return sum;
    }
}
// docs:end

public static class Program
{
    // Read when the program runs, so the sums aren't worked out while
    // it is built.
    static int s_count = 100;

    public static int Main()
    {
        byte[] counting = new byte[s_count];
        for (int i = 0; i < counting.Length; i++)
            counting[i] = (byte)i;
        int first = Bytes.Sum(counting);
        int second = Bytes.Sum("zero"u8);
        Console.Write("sum of 0..99: ");
        Console.WriteLine(first);
        Console.Write("sum of \"zero\": ");
        Console.WriteLine(second);
        return first == 4950 && second == 448 ? 0 : 1;
    }
}
