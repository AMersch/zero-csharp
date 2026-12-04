using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

static class Native
{
    // True where a ZeroNativeSource with this Feature is built in.
    [FeatureSwitchDefinition("Fixture.NativeAnswer")]
    static bool HasNativeAnswer => false;

    [DllImport("libc", EntryPoint = "zn_answer")]
    static safe extern int NativeAnswer();

    // The assembly answers 90, the C# 42.
    public static int Answer() => HasNativeAnswer ? NativeAnswer() : 42;
}

static class Program
{
    static int Main()
    {
        Console.WriteLine($"answer: {Native.Answer()}");
        return 0;
    }
}
