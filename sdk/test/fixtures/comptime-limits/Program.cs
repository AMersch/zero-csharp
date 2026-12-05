// What stops ILC from working out a [Comptime] type's statics, found one
// build at a time by a user: each fails with ZERO017, saying what stopped it
// and what to do. The types without "Fails" in their names are worked out.
using System;

// An array element's address: ref t[i] (also &t[i], fixed).
[Comptime]
static class AddressFails
{
    public static readonly int[] Table = Make();
    static int[] Make()
    {
        var t = new int[16];
        for (int i = 0; i < t.Length; i++) { ref int r = ref t[i]; r = i; }
        return t;
    }
}

// The same through a span over the array.
[Comptime]
static class ThroughSpan
{
    public static readonly int[] Table = Make();
    static int[] Make()
    {
        var t = new int[16];
        Span<int> s = t;
        for (int i = 0; i < s.Length; i++) s[i] = i;
        return t;
    }
}

// Another type's static array: its Length is ILC's "Invalid IL".
static class Source
{
    public static readonly int[] Data = { 1, 2, 3, 4 };
    public static ReadOnlySpan<int> Span => [1, 2, 3, 4];
}
[Comptime]
static class OtherArrayFails
{
    public static readonly int Sum = Add();
    static int Add() { int s = 0; for (int i = 0; i < Source.Data.Length; i++) s += Source.Data[i]; return s; }
}

// Another type's ReadOnlySpan<T> property.
[Comptime]
static class OtherSpan
{
    public static readonly int Sum = Add();
    static int Add() { int s = 0; for (int i = 0; i < Source.Span.Length; i++) s += Source.Span[i]; return s; }
}

// 100,000 IL instructions per type, counting the static constructors of the
// types it reads: Half and Alone each fit, BothFails runs Half's again.
static class Work
{
    public static int Loop(int n) { int s = 0; for (int i = 0; i < n; i++) s += i; return s; }
}
[Comptime]
static class Half
{
    public static readonly int X = Work.Loop(6000);
}
[Comptime]
static class Alone
{
    public static readonly int Y = Work.Loop(6000);
}
[Comptime]
static class BothFails
{
    public static readonly int Y = Half.X + Work.Loop(6000);
}

// Each element read through a span is a call ILC counts (about 35
// instructions in this loop): 4,000 reads run out. The same reads from an
// array a method returns new cost a few each.
static class Ids
{
    public static ReadOnlySpan<int> Span => [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81, 82, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97, 98, 99];
    public static int[] Array() => [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81, 82, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97, 98, 99];
}
[Comptime]
static class SpanLoopFails
{
    public static readonly int Sum = Add();
    static int Add()
    {
        ReadOnlySpan<int> d = Ids.Span;
        int s = 0;
        for (int pass = 0; pass < 40; pass++)
            for (int i = 0; i < d.Length; i++) s += d[i];
        return s;
    }
}
[Comptime]
static class ArrayLoop
{
    public static readonly int Sum = Add();
    static int Add()
    {
        int[] d = Ids.Array();
        int s = 0;
        for (int pass = 0; pass < 40; pass++)
            for (int i = 0; i < d.Length; i++) s += d[i];
        return s;
    }
}

static class Program
{
    static void Main()
    {
        Console.WriteLine(AddressFails.Table[15] + ThroughSpan.Table[15]);
        Console.WriteLine(OtherArrayFails.Sum + OtherSpan.Sum);
        Console.WriteLine(Half.X + Alone.Y + BothFails.Y);
        Console.WriteLine(SpanLoopFails.Sum + ArrayLoop.Sum);
    }
}
