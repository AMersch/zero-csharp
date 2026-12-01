// Test: Math.Sin and Math.Cos, sized for a small machine. Its output is
// compared with tests/expected on every target. (Math.Tan and Math.Atan2
// don't fit beside them in a C64 program; tests/c64-libm checks them.)
//
// A Commodore 64 (./build.sh --c64) has these from musl's math library
// (efi/libm), bit for bit as on a PC, except for arguments past about 1.6
// million, which it reduces by the double nearest 2*pi instead of exactly
// (c64/runtime.c, __rem_pio2_large): sin(1e7) there is in range, but not
// the true value. The last line checks only what holds everywhere. The
// results are printed as thousandths: printing a double costs a C64
// program another 24 KB. SmallMath.cs checks MathF's functions.
// Build: ./build.sh SmallTrig

using System;
using System.Runtime.CompilerServices;

namespace SmallTrigSample;

public static class Program
{
    // Always false: hides the values from the optimizer (see SmallIntegers.cs).
    static bool s_never;
    [MethodImpl(MethodImplOptions.NoInlining)] static double D(double value) => s_never ? 0 : value;

    static int Milli(double value) => (int)Math.Round(value * 1000);

    public static int Main()
    {
        s_never = false;
        Console.WriteLine($"sin(1) = {Milli(Math.Sin(D(1)))}, sin(-0.5) = {Milli(Math.Sin(D(-0.5)))}, sin(100) = {Milli(Math.Sin(D(100)))} (thousandths)");
        Console.WriteLine($"cos(1) = {Milli(Math.Cos(D(1)))}, cos(3) = {Milli(Math.Cos(D(3)))}, cos(1000) = {Milli(Math.Cos(D(1000)))}");
        double big = D(1e7), s = Math.Sin(big), c = Math.Cos(big), one = s * s + c * c;
        Console.WriteLine($"sin(1e7) in range: {s >= -1 && s <= 1}, sin^2 + cos^2 = 1: {one > 0.999999 && one < 1.000001}");
        return 0;
    }
}
