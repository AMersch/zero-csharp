// Test: a program that sets Arena.DebugChecks or Arena.GuardPages before its
// first arena keeps what it set, also when built with the switches that
// otherwise turn them on at the first arena (ZeroDebugChecks and
// ZeroGuardPages in an SDK project, on in Debug builds; ZERO_GUARDS=1 for
// build.sh). Prints the same with and without them; the SDK's tests check
// that they turn the checks on (sdk/test/run.sh, debug_guards).
//
// Build: ./build.sh BuildGuards
using System;

namespace BuildGuardsSample;

public static class Program
{
    public static int Main()
    {
        Arena.DebugChecks = false;
        Arena.GuardPages = false;
        Arena first = Arena.Create(256, "first");
        Console.WriteLine($"set off before the first arena: checks {Arena.DebugChecks}, pages {Arena.GuardPages}");
        Arena.DebugChecks = true;
        Arena second = Arena.Create(256, "second");
        Console.WriteLine($"checks set on after it: checks {Arena.DebugChecks}");
        Arena.DebugChecks = false;
        unsafe
        {
            second.Destroy();
            first.Destroy();
        }
        return 0;
    }
}
