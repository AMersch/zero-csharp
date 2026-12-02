// expect: calls generic methods over classes from shared code
// A generic struct over a class compared through EqualityComparer<T>.Default:
// the shared comparer calls Plain<__Canon>.Equals through a fat pointer in a
// generic dictionary, whose tag a C64's 16-bit pointers can't hold (the call
// would jump into data and hang). As Dictionary<(string, int), V> does.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

public struct Plain<T> : IEquatable<Plain<T>>
{
    public T Value;
    public bool Equals(Plain<T> other) => true;
}

public static class Program
{
    static bool s_never;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static string Opaque(string value) => s_never ? null : value;

    public static int Main()
    {
        var a = new Plain<string> { Value = Opaque("a") };
        return EqualityComparer<Plain<string>>.Default.Equals(a, new Plain<string> { Value = "b" }) ? 0 : 1;
    }
}
