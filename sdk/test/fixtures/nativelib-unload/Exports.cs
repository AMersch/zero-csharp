// A native library that the .NET caller (nativelib-caller unload) loads and
// unloads again and again. Each export uses something that keeps a value per
// thread behind a thread-local key: unloading the library must delete the key.
// nu_faults makes faults in a Catch.Run, which sets a fault handler: unloading
// the library must take it away, and while it's loaded it must leave the
// caller's own faults (.NET's NullReferenceException) to .NET.
using System;
using System.Runtime.CompilerServices;
using System.Globalization;
using System.Runtime.InteropServices;

public static class Native
{
    // A call the compiler can't evaluate at build time, so Answer's static
    // constructor runs when the library is used.
    [DllImport("libc")]
    public static safe extern int abs(int value);
}

public static class Answer
{
    public static readonly int Value;

    static Answer()
    {
        Value = Native.abs(-41) + 1;
    }
}

public static class Exports
{
    [ThreadStatic] static int t_calls;

    [UnmanagedCallersOnly(EntryPoint = "nu_scratch")]
    public static int Scratch() => Arena.Scratch(scope => scope.AllocSpan<int>(4).Length);

    [UnmanagedCallersOnly(EntryPoint = "nu_thread_static")]
    public static int ThreadStatic() => ++t_calls;

    [UnmanagedCallersOnly(EntryPoint = "nu_culture")]
    public static int Culture()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        return 1;
    }

    [UnmanagedCallersOnly(EntryPoint = "nu_cctor")]
    public static int Cctor() => Answer.Value;

    static int s_sink;

    [MethodImpl(MethodImplOptions.NoInlining)] static string NoText() => null;
    [MethodImpl(MethodImplOptions.NoInlining)] static int Opaque(int value) => value;

    // 42 when a null dereference and a division by zero both came back as
    // their exceptions.
    [UnmanagedCallersOnly(EntryPoint = "nu_faults")]
    public static int Faults()
    {
        Exception nullFault = Catch.Run(static () => { s_sink = NoText().Length; });
        Exception divideFault = Catch.Run(static () => { s_sink = Opaque(7) / Opaque(0); });
        return nullFault is NullReferenceException && divideFault is DivideByZeroException ? 42 : 0;
    }
}
