// Types with [ExtendedLayout]: a CStruct, and with -p:Union=true a CUnion
// too. When the target's native compiler can't lay out one the program uses,
// the SDK names it (ZERO022). With -p:Unused=true the program uses neither,
// as code that uses them only on ZeroTarget=dotnet, and builds everywhere.
using System;
using System.Runtime.InteropServices;

[ExtendedLayout(ExtendedLayoutKind.CStruct)]
struct Point
{
    public safe byte Tag;
    public safe long Value;
}

[ExtendedLayout(ExtendedLayoutKind.CUnion)]
struct Either
{
    public safe int Number;
    public safe float Real;
}

static class Program
{
    static void Main()
    {
#if UNUSED
        Console.WriteLine("no layouts");
#else
        unsafe
        {
            // SAFETY: both pointers are into the local p.
            Point p = default;
            Console.WriteLine(sizeof(Point) + " " + (int)((byte*)&p.Value - (byte*)&p));
#if UNION
            Console.WriteLine(sizeof(Either));
#endif
        }
#endif
    }
}
