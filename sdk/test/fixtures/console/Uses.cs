// Console.WriteLine exists in zero mode, but Console.MoveBufferArea doesn't
// (a .NET API zerocore leaves out), so this must not compile.
public static class Uses
{
    public static void Run() => System.Console.MoveBufferArea(0, 0, 1, 1, 2, 2);
}
