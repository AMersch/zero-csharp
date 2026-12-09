// One program, built as a zero-mode native program and, with
// -p:ZeroTarget=dotnet, as a .NET one: but for the first line, both must
// print the same (sdk/test/run.sh, dotnet_target).
using System;
using System.IO;
using System.Threading.Tasks;

static class Program
{
    static int s_counter; // no lock: one fiber runs at a time, on .NET too

    static async Task<int> Main()
    {
#if ZERO_DOTNET
        Console.WriteLine("on .NET");
#else
        Console.WriteLine("on zero");
#endif
        // Task.Run starts a fiber: these take turns, and never run at once.
        var tasks = new Task[8];
        for (int i = 0; i < tasks.Length; i++)
            tasks[i] = Task.Run(() =>
            {
                for (int n = 0; n < 1000; n++)
                {
                    s_counter++;
                    if (n % 100 == 0)
                        Fiber.Yield();
                }
            });
        await Task.WhenAll(tasks);
        Console.WriteLine($"counter {s_counter}");

        var channel = new Channel<int>(2);
        Fiber.Spawn(channel, static ch =>
        {
            for (int i = 1; i <= 5; i++)
                ch.Send(i * i);
            ch.Close();
        });
        int sum = 0;
        await foreach (int square in channel.ReceiveAllAsync())
            sum += square;
        Console.WriteLine($"sum of squares {sum}");

        // The program's own [ThreadStatic] fields: in zero mode the fibers of
        // a thread share them, and on .NET, where each fiber is a thread, they
        // travel with the turn (Counters isn't partial, Boxes is).
        var seen = new Channel<int>(1);
        Fiber.Spawn(seen, static ch =>
        {
            Counters.Shared = 41;
            Boxes.Set(7);
            Fiber.Yield();
            ch.Send(Counters.Shared * 100 + Boxes.Get());
        });
        Fiber.Spawn(0, static _ =>
        {
            Counters.Shared++;
            Boxes.Add(1);
        });
        int shared = await seen.ReceiveAsync();
        Console.WriteLine($"thread statics the fibers share: {shared}");

        await Task.Delay(20);
        File.WriteAllText("dotnettarget.tmp", "written by lib/'s File\n");
        using (var stream = new FileStream("dotnettarget.tmp", FileMode.Append))
            stream.Write("and its FileStream\n"u8);
        Exception error = Catch.Run(() => new FileStream("no/such/file", FileMode.Open));
        Console.WriteLine(error is IOException ? "missing file: an IOException came back" : "missing file: " + error);
        Console.WriteLine((await File.ReadAllBytesAsync("dotnettarget.tmp")).Length + " bytes");
        File.Delete("dotnettarget.tmp");
        Console.WriteLine($"{1234.5:N1} {Math.PI:F4} {int.Parse("42") + 1}");
        return 0;
    }
}

static class Counters
{
    [ThreadStatic] public static int Shared;
}

partial class Boxes
{
    sealed class Box { public int Value; }

    [ThreadStatic] static Box t_box;

    public static void Set(int value) => t_box = new Box { Value = value };
    public static void Add(int value)
    {
        if (t_box != null)
            t_box.Value += value;
    }
    public static int Get() => t_box?.Value ?? -1;
}
