---
title: Query data without allocating
index: 10
---

# Query data without allocating

.NET's LINQ isn't available in zero mode, and it wouldn't fit if it were: each operator allocates an
iterator, each lambda that captures a variable allocates a closure, and without a garbage collector
none of that memory comes back. A query in a loop would make the program grow until it runs out.

`lib/Seq.cs` has the common operators with the same names (`Where`, `Select`, `Count`, `Sum`, `Min`,
`Max`, `Any`, `All`, `Take`, `Skip`, `Aggregate`, `TryFirst`, `GroupBy`, `ToList`, `AsParallel`) built so that a query allocates nothing
while it runs. `samples/Queries.cs` uses all of them and checks the allocation claim.

## Write a query

Queries start from a span, an array, an `ArenaList<T>` (through `AsQuery()` or `AsSpan()`) or `Seq.Range`, and chain like
LINQ's:

<!-- sample: samples/Queries.cs operators -->
```csharp
// Operators chain like LINQ's. `static` lambdas are allocated once,
// the first time they run, and reused after that.
int evenSquares = numbers.Where(static x => x % 2 == 0)
                         .Select(static x => x * x)
                         .Sum();
int big = numbers.Where(static x => x > 4).Count();
```

Each operator returns a small struct that wraps the one before it, so the whole query is one value on
the stack, and `Sum`, `Count` or a `foreach` runs it. Nothing is allocated to build it or run it.

Mark lambdas `static`. The compiler allocates a lambda that captures nothing once, the first time it
runs, and reuses it after that. `static` makes sure it stays that way: a lambda that captures a local
by mistake becomes a compile error instead of a leak.

The operators answer as .NET's do, shortcuts included. Over a span, a list or `Seq.Range`, `Count`
knows the answer without reading the items, `Skip` jumps instead of reading, and `ToList` makes its
list the right size at once; `Skip` and `Take` keep that. A lambda runs as many times as on .NET:
`Select`'s selector runs for every item `Count` counts, but not for the items `Skip` jumps over. `Sum`
of ints or longs throws an `OverflowException` when the total doesn't fit, as on .NET.

Straight over a span or a list, `Sum`, `Min` and `Max` of ints and longs use the processor's vector
instructions (NEON, SSE2 or AVX2), several items at a time. `Sum` adds in the same lanes as .NET does,
so it overflows where .NET's does. That isn't always where adding one item at a time would: each lane
checks its own running total, so a total that overflows and comes back, inside one lane, throws, and
one that does it across lanes doesn't. .NET adds in lanes only over a span of at least four vectors,
16 ints with NEON or SSE2, 32 with AVX2; longs only with AVX2. Below that, after `Skip` or `Where`, and
where there are no vector instructions (WebAssembly, DOS, the C64), items are added one at a time.

```text
  int.MaxValue, 1, 0, 0, 0, -1, 0, ... (16 items or more)

  one at a time:  MaxValue + 1  overflows            -> OverflowException
  in 4 lanes:     lane 0: MaxValue + 0 + ...  = MaxValue
                  lane 1: 1 + -1 + ...        = 0
                  lanes added: MaxValue + 0   = MaxValue   (as .NET)
```

## Use a value from outside the lambda

A lambda that reads a local variable or a parameter captures it. The compiler then allocates a
closure to hold the variable each time the code that declares it runs, and a delegate with it: in a
method called in a loop, that's every call, and none of it is freed. Pass the value as state instead.
`Where` and `Select` take it as a first argument and hand it to the lambda:

<!-- sample: samples/Queries.cs state -->
```csharp
// A value from outside goes in as state, not as a capture.
int above = numbers.Where(threshold, static (t, x) => x > t).Count();
```

For comparison, this is what the state argument avoids:

<!-- sample: samples/Queries.cs capture-method -->
```csharp
// The trap: the lambda captures `limit`, so every call of CountAbove
// allocates a closure to hold `limit`, and a delegate, never freed.
static int CountAbove(int[] numbers, int limit)
    => numbers.Where(x => x > limit).Count();
```

The sample measures it:

<!-- sample: samples/Queries.cs capture -->
```csharp
before = GC.GetTotalAllocatedBytes();
for (int i = 0; i < 1000; i++)
    checksum += CountAbove(numbers, threshold);
long captured = GC.GetTotalAllocatedBytes() - before;
```

## Make a query as fast as a loop

A lambda is called through a delegate, once per item. The compiler can't see inside it, so it can't
fold the test into the loop around it, and in a query over many items the calls are most of the time.
Where speed matters, write the test or the conversion as a struct instead. `Where` and `Select` then
call its `Invoke` directly, the compiler puts that inside the query's loop, and the query runs as fast
as the loop you'd write by hand:

```text
  lambdas:  Sum ── MoveNext ──▶ delegate call ──▶ x > limit     (per item)
  structs:  Sum { for each x: if (x > Limit) sum += x * x }     (one loop)
```

<!-- sample: samples/Queries.cs struct-operators -->
```csharp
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
```

The struct's fields hold what a lambda would capture, so the value from outside needs no state
argument and nothing is allocated. A `ref struct` works too, and can hold a span.

<!-- sample: samples/Queries.cs struct-query -->
```csharp
long squares = numbers.Where(new Above { Limit = threshold })
                      .Select<Square, long>(new())
                      .Sum();
```

C# can't work out what a struct's `Select` returns, so name both types: `Select<Square, long>(new())`.
A query that starts with it starts from `AsQuery()`: `numbers.AsQuery().Select<Square, long>(new())`.
Struct and lambda operators mix in one query.

## Use every processor

A query over a large span can run on all the processors at once. `AsParallel()` starts it, like PLINQ's:
`Where` and `Select` then only record what to do, and `Sum`, `Count`, `Min` or `Max` cuts the span into
one chunk per processor, runs the query over each chunk on its own thread, and combines the chunks'
answers in order:

```text
  span:     [ chunk 0 ][ chunk 1 ][ chunk 2 ][ chunk 3 ]
  threads:   caller     worker     worker     worker
  each:      Where -> Select -> Sum over its chunk
  answer:    ((sum 0 + sum 1) + sum 2) + sum 3
```

<!-- sample: samples/Queries.cs parallel -->
```csharp
// Each processor runs the query over a chunk of `many`; the chunks'
// sums are then added in order.
long threes = many.AsParallel()
                  .Where(static x => x % 3 == 0)
                  .Select(static x => (long)x * x)
                  .Sum();
```

It allocates nothing, struct operators work too, and `AsParallel().Sum()` with no `Where` or `Select`
still sums each chunk with vector instructions. A chunk is at least 2048 items, so a small span runs in one piece on the
calling thread, as does every query where there are no threads (WebAssembly, DOS, UEFI, the C64).

The lambdas run on several threads at once, so they must only read what they share, and a `throw` in
one ends the program, as in any `Parallel.For` (PLINQ would collect it in an `AggregateException`).
`Count`, `Min`, `Max` and a `Sum` that fits give the same answer as the query in one piece. As with PLINQ,
a `double` `Sum` can round differently, and an `int` `Sum` that only overflows on the way can throw or
not, depending on how many chunks there are. Threads are started for each query, so it pays off
from a few hundred thousand items, or fewer when the lambdas do more work: on a 12-core Mac a `Where`,
`Select` and `Sum` over ten million ints ran 3 to 4 times as fast.

## Use query syntax

`from`, `where` and `select` work, because the compiler only looks for methods named `Where` and
`Select`:

<!-- sample: samples/Queries.cs query-syntax -->
```csharp
// Query syntax: the compiler turns this into Where and Select calls.
// Its lambdas can't be marked static, but these capture nothing.
var largeOrders = from order in s_orders
                  where order.Amount > 100
                  select order.Id;
foreach (int id in largeOrders)
    checksum += id;
```

Query syntax can't mark its lambdas `static`, so keep them free of captures yourself. `orderby`,
`group` and `join` aren't supported in query syntax: they need to collect the items somewhere, and
the syntax has no way to say where. For grouping, call `GroupBy` with an arena (below).

## Return or select several values

Anonymous types (`new { Name, Age }`) work, but each one is a class, so a query that selects one
allocates an object per item, never freed. Tuples do the same job as structs, without allocating. A
method can return one:

<!-- sample: samples/Queries.cs tuples -->
```csharp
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
```

And a query can select one where LINQ would use an anonymous type:

<!-- sample: samples/Queries.cs tuple-select -->
```csharp
// A tuple where LINQ would use an anonymous type.
foreach (var (customer, amount) in s_orders
             .Select(static o => (o.Customer, o.Amount))
             .Where(static p => p.Amount < 100))
{
    checksum += customer * amount;
}
```

Tuples are structs, so they don't allocate either. zerocore defines them with up to seven elements.

## Keep the results

A query reads its span as it runs and can't be stored in a field. To keep what it found, copy it into
a list in an arena with `ToList(arena)`, which returns a not-created list if the arena runs out of
memory.

## Group items by a key

`GroupBy` has to see every item before it can return a group, so it takes an arena, like `ToList`,
and builds the groups there: an `ArenaList` of `Group<TKey, T>`, each a `Key` and the `Items` that have it,
in the order the keys first appear. Resetting the arena frees them all:

<!-- sample: samples/Queries.cs group-by -->
```csharp
ArenaList<Group<int, Order>> byCustomer =
    s_orders.GroupBy(arena, static o => o.Customer);
foreach (Group<int, Order> group in byCustomer.AsQuery())
{
    int sum = group.Items.AsQuery().Select(static o => o.Amount).Sum();
    Console.WriteLine($"customer {group.Key}: total {sum}, "
        + $"count {group.Items.Count}");
}
```

The keys and the items must be unmanaged types, as in `ArenaList` and `Dict`, and keys are compared
as `Dict` compares them, which is as .NET's `Dictionary` does. `AsQuery()` turns an `ArenaList`, here each group's items, into a query.

## Check that a loop allocates nothing

`GC.GetTotalAllocatedBytes()` counts every byte allocated so far with `new`, boxing, closures,
delegates and string concatenation (arena blocks don't count). Compare it before and after:

<!-- sample: samples/Queries.cs allocation-check -->
```csharp
Arena scratch = Arena.Create(1024);
int expected = RunQueries(numbers, threshold, scratch); // allocates the lambdas
long before = GC.GetTotalAllocatedBytes();
int checksum = 0;
for (int i = 0; i < 1000; i++)
    checksum += RunQueries(numbers, threshold, scratch);
long allocated = GC.GetTotalAllocatedBytes() - before;
```

The first run is outside the measurement on purpose: that's when the compiler allocates the `static`
lambdas. After that, the sample's thousand runs allocate nothing.
