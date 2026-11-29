// Example: LINQ-style queries (lib/Seq.cs) and tuples, and proof that they
// allocate nothing while they run. Exit code = number of failed checks.
// Build: ./build.sh Queries
//
// Without a garbage collector, memory a query allocates is never given back.
// So the checks at the end run every query a thousand times and compare
// GC.GetTotalAllocatedBytes() before and after: the operators and `static`
// lambdas must not allocate at all. A lambda that captures a parameter of a
// method allocates on every call of that method, which the last checks show,
// unless the call runs in an arena's object scope.

using System;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace QueriesSample;

// docs:struct-operators
// The test and the conversion as structs: the compiler puts their Invoke
// inside the query's loop, as if the loop were written by hand. A field
// holds what a lambda would capture, so nothing is allocated for it.
public struct Above : ISeqPredicate<int>
{
    public int Limit;
    public bool Invoke(int x) => x > Limit;
}

public struct Square : ISeqSelector<int, long>
{
    public long Invoke(int x) => (long)x * x;
}
// docs:end

// A ref struct can be an operator too, and hold a span.
public ref struct In : ISeqPredicate<int>
{
    public ReadOnlySpan<int> Allowed;
    public bool Invoke(int x)
    {
        foreach (int allowed in Allowed)
        {
            if (allowed == x)
                return true;
        }
        return false;
    }
}

public struct Order
{
    public int Id;
    public int Customer;
    public int Amount;
}

public static class Program
{
    static int s_failures;
    static int s_sectionChecks;
    static int s_sectionFailures;

    static void Section(string section)
    {
        Console.WriteLine($"{(s_sectionFailures == 0 ? "PASS" : "FAIL")} {section} ({s_sectionChecks} checks)");
        s_sectionChecks = 0;
        s_sectionFailures = 0;
    }

    static void Check(string name, bool ok)
    {
        s_sectionChecks++;
        if (!ok)
        {
            s_failures++;
            s_sectionFailures++;
            Console.WriteLine($"  failed: {name}");
        }
    }

    // Keeps the compiler from computing a value at build time.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Opaque(int value) => value;

    // Counts its calls, so the checks can see which items a query read.
    static int s_selectorCalls;
    static readonly Func<int, int> s_times10 = static x =>
    {
        s_selectorCalls++;
        return x * 10;
    };

    // Whether a query gave `expected` with `calls` selector calls; resets the count.
    static bool Selected(int result, int expected, int calls)
    {
        bool ok = result == expected && s_selectorCalls == calls;
        if (!ok)
            Console.WriteLine($"  got {result} with {s_selectorCalls} calls");
        s_selectorCalls = 0;
        return ok;
    }

    static readonly Order[] s_orders =
    {
        new Order { Id = 1, Customer = 7, Amount = 120 },
        new Order { Id = 2, Customer = 3, Amount = 40 },
        new Order { Id = 3, Customer = 7, Amount = 300 },
        new Order { Id = 4, Customer = 5, Amount = 75 },
        new Order { Id = 5, Customer = 3, Amount = 210 },
    };

    // docs:tuples
    // A tuple return: two results without an out parameter or a new type.
    static (int Count, int Total) Totals(ReadOnlySpan<Order> orders, int customer)
    {
        int count = 0, total = 0;
        foreach (Order order in orders)
        {
            if (order.Customer == customer)
            {
                count++;
                total += order.Amount;
            }
        }
        return (count, total);
    }
    // docs:end

    // docs:capture-method
    // The trap: the lambda captures `limit`, so every call of CountAbove
    // allocates a closure to hold `limit`, and a delegate, never freed.
    static int CountAbove(int[] numbers, int limit)
        => numbers.Where(x => x > limit).Count();
    // docs:end

    static long ParallelPositives(int[] items)
        => items.AsParallel().Where(static x => x > 0).Select(static x => (long)x).Sum();

    // Every query the sample runs, so the allocation check can repeat them.
    // Returns a checksum of the results.
    static int RunQueries(int[] numbers, int threshold, Arena scratch)
    {
        int checksum = 0;

        // docs:operators
        // Operators chain like LINQ's. `static` lambdas are allocated once,
        // the first time they run, and reused after that.
        int evenSquares = numbers.Where(static x => x % 2 == 0)
                                 .Select(static x => x * x)
                                 .Sum();
        int big = numbers.Where(static x => x > 4).Count();
        // docs:end
        checksum += evenSquares + big;

        // docs:state
        // A value from outside goes in as state, not as a capture.
        int above = numbers.Where(threshold, static (t, x) => x > t).Count();
        // docs:end
        checksum += above;

        // docs:query-syntax
        // Query syntax: the compiler turns this into Where and Select calls.
        // Its lambdas can't be marked static, but these capture nothing.
        var largeOrders = from order in s_orders
                          where order.Amount > 100
                          select order.Id;
        foreach (int id in largeOrders)
            checksum += id;
        // docs:end

        // docs:tuple-select
        // A tuple where LINQ would use an anonymous type.
        foreach (var (customer, amount) in s_orders
                     .Select(static o => (o.Customer, o.Amount))
                     .Where(static p => p.Amount < 100))
        {
            checksum += customer * amount;
        }
        // docs:end

        // docs:struct-query
        long squares = numbers.Where(new Above { Limit = threshold })
                              .Select<Square, long>(new())
                              .Sum();
        // docs:end
        checksum += (int)squares;
        checksum += Seq.Range(1, 10).Skip(2).Take(3).Sum();
        checksum += Seq.Range(1, 5).Aggregate(1, static (product, x) => product * x);

        // GroupBy builds its groups in an arena; resetting it frees them.
        foreach (Group<int, Order> group in s_orders.GroupBy(scratch, static o => o.Customer).AsQuery())
            checksum += group.Key * group.Items.Count;
        unsafe { scratch.Reset(); } // SAFETY: the groups aren't used after this.
        return checksum;
    }

    public static int Main()
    {
        int[] numbers = { 5, 3, 8, 1, 9, 2, 7, 4 };
        int threshold = Opaque(4);

        Check("Where, Select, Sum", numbers.Where(static x => x % 2 == 0).Select(static x => x * x).Sum() == 64 + 4 + 16);
        Check("Count", numbers.Where(static x => x > 4).Count() == 4);
        Check("Where with state", numbers.Where(threshold, static (t, x) => x > t).Count() == 4);
        Check("Any, All", numbers.AsQuery().Any(static x => x == 9) && !numbers.AsQuery().All(static x => x > 1));
        Check("TryFirst", numbers.Where(static x => x > 7).TryFirst(out int first) && first == 8);
        Check("empty TryFirst", !numbers.Where(static x => x > 100).TryFirst(out _));
        Check("Skip, Take", Seq.Range(1, 10).Skip(2).Take(3).Sum() == 3 + 4 + 5);
        Check("Aggregate", Seq.Range(1, 5).Aggregate(1, static (product, x) => product * x) == 120);
        Section("operators");

        // Count, Skip and Take over a span, list or range don't read the
        // items they don't need. The selector still runs as often as on
        // .NET 11, whose counts these are.
        int[] six = { 1, 2, 3, 4, 5, 6 };
        ArenaList<int> sixList = ArenaList<int>.Create(Arena.Create(256));
        foreach (int x in six)
            sixList.Add(x);
        Check("Select, Count", Selected(six.Select(s_times10).Count(), 6, 6));
        Check("Select, Skip", Selected(six.Select(s_times10).Skip(2).Sum(), 180, 4));
        Check("Select, Skip, Take, Count", Selected(six.Select(s_times10).Skip(2).Take(2).Count(), 2, 2));
        Check("list Select, Skip", Selected(sixList.AsQuery().Select(s_times10).Skip(4).Sum(), 110, 2));
        Check("Range Select, Skip", Selected(Seq.Range(1, 6).Select(s_times10).Skip(3).Sum(), 150, 3));
        Check("Where, Select, Skip", Selected(six.Where(static x => x > 1).Select(s_times10).Skip(2).Sum(), 150, 5));
        Check("Select, Take, Skip", Selected(six.Select(s_times10).Take(2).Skip(1).Sum(), 20, 1));
        Check("counts", six.AsQuery().Count() == 6 && six.AsQuery().Skip(Opaque(4)).Count() == 2
            && six.AsQuery().Skip(100).Count() == 0 && six.AsQuery().Skip(-3).Count() == 6
            && six.AsQuery().Take(-1).Count() == 0 && six.AsQuery().Skip(1).Take(3).Count() == 3
            && Seq.Range(5, Opaque(7)).Skip(2).Count() == 5);
        Check("Skip then read", six.AsQuery().Skip(Opaque(4)).TryFirst(out int fifth) && fifth == 5);
        Check("Range up to int.MaxValue", Seq.Range(int.MaxValue - 1, 2).Skip(1).TryFirst(out int last)
            && last == int.MaxValue && Seq.Range(int.MaxValue, 1).Count() == 1);
        Check("Range from int.MinValue", Seq.Range(int.MinValue, 2).TryFirst(out int lowest) && lowest == int.MinValue);
        ArenaList<int> kept = six.AsQuery().Skip(2).ToList(Arena.Create(256));
        Check("ToList of a known count", kept.Count == 4 && kept.Get(0) == 3 && kept.Get(3) == 6);
        Check("long Sum", new long[] { long.MaxValue - 1, 1 }.AsQuery().Sum() == long.MaxValue);
        Section("shortcuts");

        Check("struct Where, Select", numbers.Where(new Above { Limit = threshold }).Select<Square, long>(new()).Sum() == 25 + 64 + 81 + 49);
        Check("struct Where then lambda Select", numbers.Where(new Above { Limit = 7 }).Select(static x => -x).Sum() == -17);
        Check("lambda Where then struct Select", numbers.Where(static x => x < 3).Select<Square, long>(new()).Sum() == 1 + 4);
        Check("ref struct operator", numbers.Where(new In { Allowed = [2, 9, 100] }).Count() == 2);
        Check("struct Select, Skip runs it only for what's read",
            six.AsQuery().Select<Square, long>(new()).Skip(4).Sum() == 25 + 36);
        Check("struct operators in query syntax's place", numbers.AsQuery().Where(new Above { Limit = 100 }).TryFirst(out _) == false);
        Section("struct operators");

        // Sum straight over a span adds in vector lanes where .NET would:
        // [int.MaxValue, 1, 0 ..., -1 at 9] throws added one by one, not in
        // 4 or 8 lanes (1 and -1 share lane 1 in both), once the span is 4
        // vectors long.
        bool intLanes = AdvSimd.Arm64.IsSupported || Sse2.IsSupported || Avx2.IsSupported;
        int[] lanes = new int[32];
        lanes[0] = int.MaxValue;
        lanes[1] = Opaque(1);
        lanes[9] = -1;
        // Where it goes item by item (no vectors, after Skip, or short) it
        // throws: Guards' sum-one-by-one and sum-short check that.
        Check("Sum in lanes, as .NET", !intLanes || lanes.AsQuery().Sum() == int.MaxValue);
        // Longs: in lanes only with AVX2, 4 to a vector (1 and -1 in lane 1).
        long[] longLanes = new long[16];
        longLanes[0] = long.MaxValue;
        longLanes[1] = Opaque(1);
        longLanes[5] = -1;
        Check("long Sum in lanes, as .NET", !Avx2.IsSupported || longLanes.AsQuery().Sum() == long.MaxValue);
        int[] ramp = new int[1000];
        for (int i = 0; i < ramp.Length; i++)
            ramp[i] = Opaque(i + 1);
        Check("Sum of 1 to 1000", ramp.AsQuery().Sum() == 500500 && ramp.AsQuery().Skip(Opaque(0)).Sum() == 500500);
        bool same = true;
        for (int n = 0; n <= 40; n++)
        {
            int[] ints = new int[n];
            long[] longs = new long[n];
            for (int i = 0; i < n; i++)
            {
                ints[i] = (i * 7919 % 1000 - 500) * Opaque(1000);
                longs[i] = ints[i] * 1_000_000_007L;
            }
            // Skip(0) goes item by item; straight over the span, in vectors.
            same &= ints.AsQuery().Sum() == ints.AsQuery().Skip(0).Sum();
            same &= longs.AsQuery().Sum() == longs.AsQuery().Skip(0).Sum();
            if (n > 3)
            {
                ints[n / 2] = int.MinValue;
                longs[n - 1] = long.MaxValue;
            }
            if (n > 0)
            {
                same &= ints.AsQuery().Min() == ints.AsQuery().Skip(0).Min();
                same &= ints.AsQuery().Max() == ints.AsQuery().Skip(0).Max();
                same &= longs.AsQuery().Min() == longs.AsQuery().Skip(0).Min();
                same &= longs.AsQuery().Max() == longs.AsQuery().Skip(0).Max();
            }
        }
        Check("Min, Max and Sum in vectors as one by one", same);
        Check("Min, Max", numbers.AsQuery().Min() == 1 && numbers.AsQuery().Max() == 9
            && numbers.Where(static x => x > 4).Min() == 5 && Seq.Range(-3, 5).Max() == 1);
        double[] withNaN = { 1, double.NaN, -5 };
        Check("Min with NaN, as .NET", double.IsNaN(withNaN.AsQuery().Min()));
        Check("Max with NaN, as .NET", withNaN.AsQuery().Max() == 1 && double.IsNaN(new double[] { double.NaN, double.NaN }.AsQuery().Max()));
        Section("Sum, Min and Max in vectors");

        // AsParallel: chunks on every processor, combined in order; each
        // answer must be the one-piece query's (these sums don't overflow).
        // A chunk is at least 2048 items: 8 chunks of ints, 3 of longs and
        // doubles (160 KB in all, so the Pico 2's 520 KB holds them).
        int[] many = new int[8 * 2048];
        long[] manyLongs = new long[3 * 2048];
        double[] manyDoubles = new double[manyLongs.Length];
        for (int i = 0; i < many.Length; i++)
            many[i] = (i * 7919 % 1000 - 500) * Opaque(1);
        for (int i = 0; i < manyLongs.Length; i++)
        {
            manyLongs[i] = many[i] * 3_000_000_000L;
            manyDoubles[i] = many[i];
        }
        Check("parallel Sum", many.AsParallel().Sum() == many.AsQuery().Sum()
            && manyLongs.AsParallel().Sum() == manyLongs.AsQuery().Sum()
            && manyDoubles.AsParallel().Sum() == manyDoubles.AsQuery().Sum());
        // docs:parallel
        // Each processor runs the query over a chunk of `many`; the chunks'
        // sums are then added in order.
        long threes = many.AsParallel()
                          .Where(static x => x % 3 == 0)
                          .Select(static x => (long)x * x)
                          .Sum();
        // docs:end
        Check("parallel Where, Select, Sum",
            threes == many.Where(static x => x % 3 == 0).Select(static x => (long)x * x).Sum());
        Check("parallel struct operators",
            many.AsParallel().Where(new Above { Limit = threshold }).Select<Square, long>(new()).Sum()
            == many.Where(new Above { Limit = threshold }).Select<Square, long>(new()).Sum());
        Check("parallel Count", many.AsParallel().Count() == many.Length
            && many.AsParallel().Where(static x => x > 400).Count() == many.Where(static x => x > 400).Count());
        Check("parallel Min, Max", many.AsParallel().Min() == -500 && many.AsParallel().Max() == 499
            && manyLongs.AsParallel().Where(static x => x > 0).Min() == 3_000_000_000L
            && many.AsParallel().Select(static x => -x).Max() == 500);
        Check("parallel over a few items, in one piece", numbers.AsParallel().Sum() == 39);
        long parallelSum = ParallelPositives(many); // allocates the lambdas
        long beforeParallel = GC.GetTotalAllocatedBytes();
        for (int i = 0; i < 100; i++)
            parallelSum += ParallelPositives(many);
        long parallelAllocated = GC.GetTotalAllocatedBytes() - beforeParallel;
        if (parallelAllocated != 0)
            Console.WriteLine($"  allocated {parallelAllocated} bytes");
        Check("parallel queries allocate nothing", parallelAllocated == 0
            && parallelSum == 101 * many.Where(static x => x > 0).Select(static x => (long)x).Sum());
        Section("AsParallel");

        int ids = 0;
        foreach (int id in from order in s_orders where order.Amount > 100 select order.Id)
            ids = ids * 10 + id;
        Check("where and select", ids == 135);
        Section("query syntax");

        var (count, total) = Totals(s_orders, Opaque(7));
        Check("tuple return and deconstruction", count == 2 && total == 420);
        (int, int, int, int) four = (1, 2, 3, 4);
        Check("four elements", four.Item1 + four.Item4 == 5);
        int small = 0;
        foreach (var (customer, amount) in s_orders.Select(static o => (o.Customer, o.Amount)).Where(static p => p.Amount < 100))
            small += customer * amount;
        Check("tuples in a query", small == 3 * 40 + 5 * 75);
        Section("tuples");

        Arena arena = Arena.Create(1024);
        ArenaList<int> odd = numbers.Where(static x => x % 2 == 1).ToList(arena);
        Check("ToList", odd.Count == 5 && odd.Get(0) == 5 && odd.Get(4) == 7);
        Section("keeping results");

        // docs:group-by
        ArenaList<Group<int, Order>> byCustomer =
            s_orders.GroupBy(arena, static o => o.Customer);
        foreach (Group<int, Order> group in byCustomer.AsQuery())
        {
            int sum = group.Items.AsQuery().Select(static o => o.Amount).Sum();
            Console.WriteLine($"customer {group.Key}: total {sum}, "
                + $"count {group.Items.Count}");
        }
        // docs:end
        Check("one group per customer", byCustomer.Count == 3);
        Check("in order of first appearance", byCustomer.Get(0).Key == 7 && byCustomer.Get(2).Key == 5);
        Check("items keep their order", byCustomer.Get(1).Items.Get(0).Id == 2 && byCustomer.Get(1).Items.Get(1).Id == 5);
        Section("grouping");

        // docs:allocation-check
        Arena scratch = Arena.Create(1024);
        int expected = RunQueries(numbers, threshold, scratch); // allocates the lambdas
        long before = GC.GetTotalAllocatedBytes();
        int checksum = 0;
        for (int i = 0; i < 1000; i++)
            checksum += RunQueries(numbers, threshold, scratch);
        long allocated = GC.GetTotalAllocatedBytes() - before;
        // docs:end
        Check("same answers every time", checksum == expected * 1000);
        Check("a thousand runs allocate nothing", allocated == 0);

        // docs:capture
        before = GC.GetTotalAllocatedBytes();
        for (int i = 0; i < 1000; i++)
            checksum += CountAbove(numbers, threshold);
        long captured = GC.GetTotalAllocatedBytes() - before;
        // docs:end
        // At least 16 bytes a call: a closure and a delegate, on any target.
        Check("a capturing lambda allocates on every call", captured >= 16 * 1000);

        // docs:capture-in-scope
        // In an arena's object scope the closure and delegate go into the
        // arena, and each Reset frees them. With DebugChecks on, each Reset
        // also checks that no static field points into the arena: the
        // lambdas the compiler caches in static fields all ran before, so
        // none does.
        Arena.DebugChecks = true;
        Arena frame = Arena.Create(4096, "frame");
        Arena.DebugChecks = false;
        before = GC.GetTotalAllocatedBytes();
        for (int i = 0; i < 1000; i++)
        {
            Arena.ObjectScope objects;
            // SAFETY: nothing created inside is kept past the Reset.
            unsafe { objects = frame.AllocateObjectsHere(); }
            using (objects)
                checksum += CountAbove(numbers, threshold);
            unsafe { frame.Reset(); } // SAFETY: see above.
        }
        long scoped = GC.GetTotalAllocatedBytes() - before;
        // docs:end
        Check("the same lambda in an object scope leaves nothing behind", scoped == 0);
        Section("allocation");

        Console.WriteLine();
        if (s_failures == 0)
            Console.WriteLine("All checks passed.");
        else
            Console.WriteLine($"{s_failures} checks FAILED.");
        return s_failures;
    }
}
