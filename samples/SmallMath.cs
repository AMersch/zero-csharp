// Test: MathF's functions that call C, sized for a small machine. Its output
// is compared with tests/expected on every target.
//
// A Commodore 64 (./build.sh --c64) has them from musl's math library
// (efi/libm, which its link compiles beside c64/runtime.c), the same code
// UEFI uses: tests/c64-libm checks that the 6502 gives the same bits as a
// PC. The results are printed as whole numbers (thousandths): printing a
// float costs a C64 program another 24 KB.
// Build: ./build.sh SmallMath

using System;
using System.Runtime.CompilerServices;

namespace SmallMathSample;

public static class Program
{
    // Always false: hides the values from the optimizer, which would work the
    // answers out at build time (see SmallIntegers.cs).
    static bool s_never;
    [MethodImpl(MethodImplOptions.NoInlining)] static float F(float value) => s_never ? 0 : value;

    // Thousandths, rounded half to even (MathF.Round).
    static int Milli(float value) => (int)MathF.Round(value * 1000);

    public static int Main()
    {
        s_never = false;
        Console.WriteLine($"exp(1) = {Milli(MathF.Exp(F(1)))}, exp(-2) = {Milli(MathF.Exp(F(-2)))} (thousandths)");
        Console.WriteLine($"log(10) = {Milli(MathF.Log(F(10)))}, log(0.5) = {Milli(MathF.Log(F(0.5f)))}");
        Console.WriteLine($"pow(2, 0.5) = {Milli(MathF.Pow(F(2), F(0.5f)))}, pow(-3, 3) = {Milli(MathF.Pow(F(-3), F(3)))}, pow(10, -2) = {Milli(MathF.Pow(F(10), F(-2)))}");
        Console.WriteLine($"tanh(0.5) = {Milli(MathF.Tanh(F(0.5f)))}, tanh(-3) = {Milli(MathF.Tanh(F(-3)))}");
        Console.WriteLine($"round: {(int)MathF.Round(F(2.5f))} {(int)MathF.Round(F(3.5f))} {(int)MathF.Round(F(-2.5f))} {(int)MathF.Round(F(0.4f))}");
        Console.WriteLine($"floor, ceiling, truncate of -2.5: {(int)MathF.Floor(F(-2.5f))} {(int)MathF.Ceiling(F(-2.5f))} {(int)MathF.Truncate(F(-2.5f))}");
        Console.WriteLine($"special: exp(100) is infinite {float.IsPositiveInfinity(MathF.Exp(F(100)))}, log(-1) is NaN {float.IsNaN(MathF.Log(F(-1)))}, log(0) is -infinity {float.IsNegativeInfinity(MathF.Log(F(0)))}");
        return 0;
    }
}
