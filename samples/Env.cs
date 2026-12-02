// Example: System.Environment (zerocore/System/Environment.cs): environment
// variables, the processor count, a millisecond clock, NewLine and Exit.
// With an argument, prints that environment variable's value instead;
// with "--exit N", ends with exit code N.
// Exit code = number of failed checks, through Environment.Exit.
// Build: ./build.sh Env

using System;
using System.Threading;

namespace EnvSample;

public static class Program
{
    static int s_failures;

    static void Check(string name, bool ok)
    {
        if (!ok)
        {
            s_failures++;
            Console.WriteLine($"  FAIL: {name}");
        }
    }

    sealed class Reads
    {
        public string Long, Short; // two variables' values, read before
        public string LongName, ShortName;
        public int Rounds, Wrong;
    }

    // Threads reading two variables over and over must each get the value
    // they asked for. (Windows' getenv once kept the value in one buffer for
    // every thread: a value of one could be read with another's in it.)
    // Where there are no threads it's one thread taking turns.
    static bool NoTornValues()
    {
        var reads = new Reads
        {
            LongName = "PATH",
            ShortName = OperatingSystem.IsWindows() ? "SystemRoot" : "HOME",
            Rounds = Parallel.ProcessorCount > 1 ? 3000 : 20,
        };
        reads.Long = Environment.GetEnvironmentVariable(reads.LongName);
        reads.Short = Environment.GetEnvironmentVariable(reads.ShortName);
        Parallel.For(0, 8, reads, static (r, part) =>
        {
            string name = part % 2 == 0 ? r.LongName : r.ShortName;
            string expected = part % 2 == 0 ? r.Long : r.Short;
            // The values go into an arena, emptied after each read.
            Arena arena = Arena.Create(4096);
            Arena.ObjectScope objects;
            // SAFETY: no value read outlives the round it was read in.
            unsafe { objects = arena.AllocateObjectsHere(); }
            using (objects)
            {
                Arena.Mark mark = arena.Save();
                for (int i = 0; i < r.Rounds; i++)
                {
                    if (Environment.GetEnvironmentVariable(name) != expected)
                        Interlocked.Increment(ref r.Wrong);
                    unsafe { arena.Restore(mark); } // SAFETY: see above.
                }
            }
            unsafe { arena.Destroy(); } // SAFETY: see above.
        });
        if (reads.Wrong != 0)
            Console.WriteLine($"  {reads.Wrong} of {8 * reads.Rounds} reads gave another value");
        return reads.Wrong == 0;
    }

    public static int Main(string[] args)
    {
        // "Env --exit 7": ends with that code, after a line with no newline.
        if (args.Length == 2 && args[0] == "--exit"
            && Str.TryParse(args[1].AsSpan(), out int code))
        {
            Console.Write($"exiting with {code}");
            Environment.Exit(code);
        }
        if (args.Length > 0)
        {
            // docs:variable
            string value = Environment.GetEnvironmentVariable(args[0]);
            if (value == null)
                Console.WriteLine($"{args[0]} isn't set");
            else
                Console.WriteLine($"{args[0]}={value}");
            // docs:end
            return 0;
        }

        Check("an unset variable is null",
            Environment.GetEnvironmentVariable("ZERO_CSHARP_UNSET") == null);
        Check("an empty name is null",
            Environment.GetEnvironmentVariable("") == null);
        Check("NewLine", Environment.NewLine == "\n");
        Check("ProcessorCount", Environment.ProcessorCount >= 1);

        Check("threads reading variables at once each get their own", NoTornValues());

        long start = Environment.TickCount64;
        long later = start;
        for (int i = 0; i < 1_000_000 && later == start; i++)
            later = Environment.TickCount64;
        Check("TickCount64 goes forward", later >= start);
        Console.WriteLine("checked Environment");

        // docs:exit
        // No newline: Out holds the text, and Exit writes it before it ends.
        Out.Write(s_failures == 0 ? "PASS" : "FAIL");
        Environment.Exit(s_failures);
        // docs:end
        return 99; // not reached
    }
}
