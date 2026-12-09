// What the harnesses that compile zerocore's Math.cs (scripts/numerics-fuzz,
// scripts/tensor-fuzz) need besides it: its imports from the C math library,
// the .NET way, and the Number helper Math.Round calls.
namespace ZeroTest
{
    // zerocore's imports from the C math library, the .NET way.
    internal static class Platform
    {
        internal static double fabs(double x) => System.Math.Abs(x);
        internal static double sqrt(double x) => System.Math.Sqrt(x);
        internal static double floor(double x) => System.Math.Floor(x);
        internal static double ceil(double x) => System.Math.Ceiling(x);
        internal static double trunc(double x) => System.Math.Truncate(x);
        internal static double rint(double x) => System.Math.Round(x);
        internal static double exp(double x) => System.Math.Exp(x);
        internal static double log(double x) => System.Math.Log(x);
        internal static double log2(double x) => System.Math.Log2(x);
        internal static double log10(double x) => System.Math.Log10(x);
        internal static double sin(double x) => System.Math.Sin(x);
        internal static double cos(double x) => System.Math.Cos(x);
        internal static double tan(double x) => System.Math.Tan(x);
        internal static double pow(double x, double y) => System.Math.Pow(x, y);
        internal static double atan2(double y, double x) => System.Math.Atan2(y, x);
        internal static float fabsf(float x) => System.MathF.Abs(x);
        internal static float sqrtf(float x) => System.MathF.Sqrt(x);
        internal static float floorf(float x) => System.MathF.Floor(x);
        internal static float ceilf(float x) => System.MathF.Ceiling(x);
        internal static float truncf(float x) => System.MathF.Truncate(x);
        internal static float rintf(float x) => System.MathF.Round(x);
        internal static float expf(float x) => System.MathF.Exp(x);
        internal static float logf(float x) => System.MathF.Log(x);
        internal static float sinf(float x) => System.MathF.Sin(x);
        internal static float cosf(float x) => System.MathF.Cos(x);
        internal static float tanhf(float x) => System.MathF.Tanh(x);
        internal static float powf(float x, float y) => System.MathF.Pow(x, y);
    }

    // Math.Round with digits rounds through Number.Parsing.cs, which isn't
    // copied here: .NET's own stands in (scripts/decimal-fuzz checks zerocore's).
    internal static class Number
    {
        internal struct FloatFormat { public int Precision; }
        internal static FloatFormat DoubleFormat => new FloatFormat { Precision = 53 };
        internal static FloatFormat SingleFormat => new FloatFormat { Precision = 24 };
        internal static ulong RoundToDigits(ulong bits, int digits, int mode, FloatFormat format) => format.Precision == 53
            ? System.BitConverter.DoubleToUInt64Bits(System.Math.Round(System.BitConverter.UInt64BitsToDouble(bits), digits, (System.MidpointRounding)mode))
            : System.BitConverter.SingleToUInt32Bits(System.MathF.Round(System.BitConverter.UInt32BitsToSingle((uint)bits), digits, (System.MidpointRounding)mode));
    }
}

// zerocore's mark for structs whose Equals(object) keeps nothing
// (System/Object.cs); nothing reads it under .NET.
namespace System
{
    internal interface IKeepsNoArgument
    {
    }
}

// Math.Abs and Math.Clamp throw through zerocore's ThrowHelpers: here, the
// exception .NET throws, as with a Catch.Run around (see zerocore-shims.cs,
// which harnesses that compile more of zerocore take instead of this file).
namespace Internal.Runtime.CompilerHelpers
{
    internal enum RuntimeFailure
    {
        Overflow,
        Argument,
        ArgumentOutOfRange,
    }

    internal static class ThrowHelpers
    {
        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        internal static void Fail(RuntimeFailure failure, string line) => throw failure switch
        {
            RuntimeFailure.Overflow => new System.OverflowException(line),
            RuntimeFailure.ArgumentOutOfRange => new System.ArgumentOutOfRangeException(null, line),
            _ => new System.ArgumentException(line),
        };

        internal static void ThrowOverflowException() => Fail(RuntimeFailure.Overflow, "OverflowException");
    }
}
