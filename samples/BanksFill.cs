// Test: one Banks.Fill with constant arguments, on the Commander X16. The link
// optimizes the program and cx16/runtime.c as one, and with a single call it
// builds the runtime's function into the caller: when that is code in a RAM
// bank, switching the bank switches the running code away (FIXED_RAM in
// cx16/runtime.c). ./test.sh --cx16 also runs this with its code in banks,
// where it hung once. Keep it to one call. Exit code = number of failed checks.
// Build: ./build.sh --cx16 BanksFill

using System;

namespace BanksFillSample;

public static class Program
{
    public static int Main()
    {
        bool filled = Banks.Fill(0, 400, 0xEE) && Banks.Peek(0) == 0xEE && Banks.Peek(399) == 0xEE;
        Console.WriteLine(filled ? "All checks passed." : "The fill FAILED.");
        return filled ? 0 : 1;
    }
}
