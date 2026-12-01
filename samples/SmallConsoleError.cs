// Test: Console.Error, Console.Out, SetError and OpenStandardError, sized for
// a small machine. test.sh runs it twice: with standard error joined to
// standard output, where every line must come out in the order written
// (tests/expected/SmallConsoleError.txt), and with standard error thrown
// away, where only the "out" lines may be left. On DOS and the Commodore 64,
// which have no standard error of their own, both go to the screen. On UEFI
// they go to two files, so only the order within each is checked.
// Build: ./build.sh SmallConsoleError

using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace SmallConsoleErrorSample;

public static class Program
{
    // Always false: hides the values from the optimizer (see SmallIntegers.cs).
    static bool s_never;
    [MethodImpl(MethodImplOptions.NoInlining)] static long L(long value) => s_never ? 0 : value;
    [MethodImpl(MethodImplOptions.NoInlining)] static string S(string value) => s_never ? "" : value;

    public static int Main()
    {
        s_never = false;
        int skipped = (int)L(2);

        // docs:error
        // The program's output goes to standard output; messages about
        // how it went, to standard error, which a pipe or a > leaves on
        // the terminal.
        Console.WriteLine("out 0: the results");
        Console.Error.Write("err 0: lines skipped: ");
        Console.Error.WriteLine(skipped);
        // docs:end

        TextWriter error = Console.Error;

        // Out.Write keeps its text in Out's buffer, even past a newline;
        // standard error writes that buffer first, so the order holds.
        Out.Write("out 1: buffered by Out\n");
        error.WriteLine(S("err 1: a line"));
        Console.WriteLine("out 2: Console.WriteLine");

        // The other overloads, formatted without allocating.
        error.Write(S("err 2: "));
        error.Write((int)L(-42));
        error.Write(' ');
        error.Write((uint)L(4000000000));
        error.Write(' ');
        error.Write(L(long.MinValue));
        error.Write(' ');
        error.Write((ulong)L(-1));
        error.Write(' ');
        error.Write(L(1) == 1);
        error.WriteLine();
        error.WriteLine((int)L(7));
        error.WriteLine('c');

        // UTF-8, and a surrogate pair split over two writes is still one character.
        error.WriteLine(S("err 3: ünïcödé €"));
        string pair = S("\U0001F600");
        error.Write(S("err 4: "));
        error.Write(pair[0]);
        error.Write(pair[1]);
        error.WriteLine();

        // Longer than Out's 256-byte buffer: it goes out in pieces. A
        // constant, so it takes none of the C64's small heap.
        error.Write(S("err 5: "));
        error.Write(S(X260));
        error.WriteLine(S("|end"));

        // Console.Out writes where Console.WriteLine does.
        Console.Out.Write(S("out 3: Console.Out, "));
        Console.Out.WriteLine((int)L(3));

        // Bytes as they are, through a stream.
        Stream stream = Console.OpenStandardError();
        ReadOnlySpan<byte> bytes = "err 6: a stream\n"u8;
        stream.Write(bytes);
        TextWriter output = Console.Out;
        output.Write(S("out 4: CanRead "));
        output.Write(stream.CanRead);
        output.Write(S(", CanSeek "));
        output.Write(stream.CanSeek);
        output.Write(S(", CanWrite "));
        output.WriteLine(stream.CanWrite);

        // SetError swaps the writer.
        var counter = new Counter();
        Console.SetError(counter);
        Console.Error.Write(S("not written"));
        Console.SetError(error);
        Console.Error.Write(S("err 7: SetError's writer got "));
        Console.Error.Write(counter.Count);
        Console.Error.WriteLine(S(" chars, back to the old one"));
        return Console.Error == error ? 0 : 1;
    }

    const string X10 = "xxxxxxxxxx";
    const string X50 = X10 + X10 + X10 + X10 + X10;
    const string X260 = X50 + X50 + X50 + X50 + X50 + X10;

    // Counts what it is given.
    sealed class Counter : TextWriter
    {
        public int Count;
        public override System.Text.Encoding Encoding => System.Text.Encoding.Default;
        public override void Write(char value) => Count++;
    }
}
