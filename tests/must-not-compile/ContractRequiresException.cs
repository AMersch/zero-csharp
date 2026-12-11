// expect: CS0619
// Contract.Requires<TException> isn't [Conditional]: on .NET it ends the
// process in every build, condition true or not, unless the old Code
// Contracts rewriter ran. So zerocore refuses it: Contract.Requires (free
// in normal builds) or an explicit check and throw does the job everywhere.
using System;
using System.Diagnostics.Contracts;

public static class Program
{
    public static int Main(string[] args)
    {
        Contract.Requires<ArgumentException>(args.Length >= 0);
        return 0;
    }
}
