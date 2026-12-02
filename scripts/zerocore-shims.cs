// What the check scripts (scripts/*-check) need besides the zerocore files
// they compile into an ordinary .NET program: zerocore's object scopes,
// which have nothing to do under .NET's collector.
namespace System.Runtime
{
    internal static class ObjectAllocator
    {
        internal static Scope Lasting() => default;

        internal struct Scope : IDisposable
        {
            public void Dispose() { }
        }
    }
}

// zerocore's array checks for spans and copies (System/Span.cs), the .NET
// way: .NET's Span constructor and array stores check the type themselves.
namespace System
{
    internal static class ArrayTypeCheck
    {
        internal static void ForWriting<T>(T[] array) => _ = new Span<T>(array);

        internal static Span<T> Own<T>(T[] array, int start, int length) => new Span<T>(array, start, length);

        internal static void CopyInto<T>(ReadOnlySpan<T> source, T[] destination, int index)
        {
            for (int i = 0; i < source.Length; i++)
                destination[index + i] = source[i];
        }
    }
}
