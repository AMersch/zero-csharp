using System;

// Whether the build turned Arena.DebugChecks and Arena.GuardPages on
// (ZeroDebugChecks, ZeroGuardPages: Debug builds do), seen after the
// program's first arena.
public static class Program
{
    public static int Main()
    {
        Arena arena = Arena.Create(256);
        Console.WriteLine($"checks {Arena.DebugChecks}, pages {Arena.GuardPages}");
        unsafe { arena.Destroy(); }
        return 0;
    }
}
