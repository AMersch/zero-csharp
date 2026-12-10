---
title: Memory without a GC
index: 2
---

# Memory without a GC

In zero mode, `new` calls `calloc` and nothing ever frees the result. There is no garbage collector to
notice that an object is no longer used. That is fine for objects that live as long as the program,
and it is a leak for everything else. This page explains how programs here handle the "everything
else": arenas, and the rules that keep them safe.

## Which to use

There are three ways to give memory a lifetime, from the one the compiler checks to the one that
trusts you. Use the safest one that does the job, for each piece of code rather than the whole
program: one program often uses all three.

| | Use it for | Who makes sure nothing is used after it's freed |
|---|---|---|
| Structs and `Arena.Scratch` | Temporary work inside one call: buffers, intermediate lists, building a string | The compiler, plus a check when the program runs for one nesting case |
| An arena of yours with `ArenaList`, `Dict`, `StrBuilder`, `Ptr` | Data that lives for a while: a level, a request, a frame | You, when you call `Reset` or `Restore`, which are `unsafe`; `Arena.DebugChecks` catches mistakes while testing |
| Classes in `OpenObjectScope` | Class hierarchies, interfaces held as values, library code that calls `new` | You, entirely: nothing created inside may outlive the block |

Interfaces alone don't need the last row: a generic method constrained to the interface
(`where T : IShape`) calls a struct's methods directly, without boxing it. Classes are for when the
values really differ in type, like an `ArenaList<IShape>` holding circles and squares, and for code you
didn't write. And whatever lives as long as the program can simply be created with `new`.

The sections below go through each: arenas first, then
[temporary memory the compiler checks](#temporary-memory-the-compiler-checks), then
[ordinary objects in an arena](#ordinary-objects-in-an-arena).

## `new` is for the long-lived

Classes, virtual methods and interfaces all work in zero mode. Each `new` just costs memory for the rest
of the run:

<!-- sample: samples/VirtualTest.cs new-leaks -->
```csharp
Console.WriteLine("--- 3. Virtual methods on classes (each `new` leaks) ---");
Animal dog = new Dog();
Animal cat = new Cat();
Console.WriteLine(dog.Sound());
Console.WriteLine(cat.Sound());
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs new-leaks -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
[<AbstractClass>]
type Animal() =
    abstract Sound: unit -> string

type Dog() =
    inherit Animal()
    override _.Sound() = "Woof"

type Cat() =
    inherit Animal()
    override _.Sound() = "Meow"

// Each object is on the heap for good: fine for the few that live as long
// as the program.
let dog: Animal = Dog()
let cat: Animal = Cat()
printfn "%s %s" (dog.Sound()) (cat.Sound())
```

Two objects allocated once are not a problem. The same two allocated per request, per frame or per
line of input are: the program grows until memory runs out. The same goes for boxing and for `a + b` on
strings, which also call `calloc`.

`NativeMemory.Alloc` and `Free` also work, for a block you free yourself, as in C (see
[Free memory yourself](../how-to/free-memory-yourself.html)). They suit code shared with .NET that already uses them;
otherwise an arena is the better tool.

## Find where scopes belong

When porting a C# or F# program, start without scopes, then measure which
call sites keep allocating. Opt in when building:

```bash
dotnet run -c Release -p:ZeroAllocationReport=true
```

For repository samples, use `ZERO_ALLOCATION_REPORT=1 ./build.sh <Sample>`,
then `./run.sh <Sample>`. For bflat directly, pass
`--feature Zero.Diagnostics.AllocationReport=true` and keep unwind tables.

On normal return from `Main` or `Environment.Exit`, stderr reports the total
and up to 20 sites, largest first:

```text
never freed: 64000 bytes in 1000 allocations
  64000 bytes in 1000 allocations
at +0x1234 +0x5678
```

The offsets are return addresses, innermost first, as in crash traces.
`run.sh` names them using the build's link map; the SDK's `dotnet run`
names saved traces after the program exits. Caller frames help distinguish
one allocator used by several loops. Put a scope around a lifetime only
after checking that no result needs to survive it; the report cannot prove
where a scope is safe.

Counts are outstanding managed heap allocations, not reachable objects:
they include intentional long-lived objects and `ObjectAllocator.Lasting()`,
but exclude arena allocations and collection arrays explicitly freed when
replaced. Native allocations and objects precomputed by the compiler are
not counted. Bytes are requested object sizes, without allocator or profiler
overhead.

The switch is off by default, leaving no profiling code or storage in the
program. When enabled, each allocation walks the stack, which slows the
program down, and adds a small native header. A site is the first 16
frames in the program, zerocore's own way to the memory (`String.Concat`,
a list growing) included, so two loops that concatenate strings stay two
sites; a bounded table holds up to 1,024 sites. Further sites share an `other sites` bucket, still included
in the totals. Inlining and tail calls can hide frames. Names are supported
on Linux, macOS, Windows, iOS simulator and Android; a missing unwinder
produces an `unknown call site`. This diagnostic is disabled on the bitcode
targets (WebAssembly, DOS, C64, X16 and microcontrollers), and does not run
on .NET, abnormal termination, or native-library unload.

## Arenas free by lifetime

An arena, `lib/Arena.cs`, hands out memory by moving a pointer forward, and frees everything it handed
out at once. Freeing all at once is what makes it work without a GC: you don't track each object, you
track how long a group of objects lives.

So the rule is **one arena per lifetime**. A program typically has one arena that lives as long as the
program, one that is reset after every frame or request, and one for scratch work. You create each one
and pass it to whatever allocates; collections and strings live in the arena you give them. Arenas
are independent of each other:

<!-- sample: samples/Arena.cs second-arena -->
```csharp
// Arenas are independent: one per lifetime. Here a second arena holds a
// list for a while and is dropped without touching the first.
Arena frame = Arena.Create(256);
ArenaList<int> numbers = ArenaList<int>.Create(frame);
for (int i = 0; i < 100; i++)
    numbers.Add(i);
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs second-arena -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// Arenas are independent: one per lifetime. Here a second arena holds a
// list for a while and is dropped without touching the first.
let frame = Arena.Create(256un)
let numbers = ArenaList<int>.Create(frame)
for i in 0 .. 99 do
    numbers.Add(i) |> ignore
```

Destroying `frame` later frees the list without touching any other arena.

A few properties follow from the design:

- **An `Arena` is a handle**, one pointer. Passing or storing it is free, and copies refer to the same
  arena. `default(Arena)` is "not created": every allocation from it returns null, and so does
  everything built on it.
- **Allocation returns null on failure**, and leaves the arena as it was. `ArenaList.Add` and the like
  return false.
- **Blocks grow as needed.** Normal blocks grow in a Fibonacci sequence from the first block's size (for
  `Create(128)`: 128, 128, 256, 384, 640 and so on), and an allocation too
  big for the next block gets a block of its own. Every allocation picks its alignment.
- **Not thread-safe.** Use one arena per thread. With `Arena.DebugChecks` on, an arena that two
  threads use at the same moment stops the program with a message
  ([Catch arena mistakes](../how-to/catch-arena-mistakes.html)).

## Three ways to free

**`Destroy()`** returns all of an arena's memory to the system. **`Reset()`** frees every allocation but
keeps the memory: it merges the blocks into one, so a loop that resets each round stops calling
`malloc` after the first.

**`Save()` and `Restore(mark)`** free only what was allocated since the mark. They are for temporary
work in an arena that also holds data to keep:

<!-- sample: samples/Strings.cs restore -->
```csharp
// Temporary strings: free them with Restore and keep the rest.
nuint usedBefore = s_arena.Used;
Arena.Mark mark = s_arena.Save();
bool temporaryOk;
{   // temporary can't be named after this block, so not after the Restore
    string temporary = Str.Format(s_arena, $"{name} has {name.Length} letters");
    temporaryOk = temporary.EndsWith("3 letters");
}
unsafe { s_arena.Restore(mark); } // SAFETY: nothing from the block was kept.
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs restore -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// Temporary strings: free them with Restore and keep the rest.
[<Safety "nothing made after the mark is kept: only a bool leaves">]
let endsRight (arena: Arena) =
    let mark = arena.Save()
    let temporary = arena.Sprintf "%s has %d letters" name name.Length
    let ok = temporary.EndsWith("3 letters")
    arena.Restore(mark)
    ok
```

Marks must be restored newest first. Restoring a mark from another arena, or from before a `Reset()`,
ends the program with a message, and so does restoring a mark that an older one already ended, unless
enough has been allocated since to cover its position. That last case can slip through, which is why
**`OpenScope()`** is the preferred form. It is `Save()` and `Restore()` as a `using` block: leaving the
block, by any path including an early return, frees what was allocated inside it, and the pairs can't
get out of order.

```csharp no-sample
Arena.Scope temp;
// SAFETY: nothing allocated inside the block is used after it.
unsafe { temp = arena.OpenScope(); }
using (temp)
{
    // temporary allocations
}
```

`Destroy`, `Reset`, `Restore` and `OpenScope` are marked `unsafe`, because calling them is what turns
other pointers into dangling ones. [The memory safety rules](safety-rules.html) explains what that
marking means.

## The Restore hazard

One mistake none of the above prevents. An `ArenaList`, `Dict` or `StrBuilder` created before the mark may
grow after it. Its new buffer is then allocated after the mark, so `Restore` frees it while the
collection still points at it. Later allocations overwrite it, and nothing reports that:

```csharp no-sample
ArenaList<int> numbers = ArenaList<int>.Create(arena, 4); // before the mark
Arena.Mark mark = arena.Save();
for (int i = 0; i < 100; i++)
    numbers.Add(i);  // grows: the new buffer comes after the mark
unsafe { arena.Restore(mark); } // frees that buffer; numbers still uses it
```

The rule: between `Save()` and `Restore()`, only add to collections created after the mark. When
temporary work has to add to long-lived collections, do it in **`Arena.Scratch`** instead (below),
whose memory is separate from your arenas, or in a separate arena of your own, and copy the result
out before that memory is freed. With strings that copy is
`sb.ToArenaString(target)` or `Str.ToArenaString(target, s)`; with collections it is
`list.Clone(arena)` or `dict.Clone(arena)`. Copies are always explicit: `var b = a` on an `ArenaList`, `Dict`
or `StrBuilder` shares the contents, it doesn't copy them. [Keep a string](../how-to/keep-a-string.html)
shows the pattern.

## Temporary memory the compiler checks

Everything above relies on you: `Restore` and `OpenScope` are `unsafe` because the compiler can't see
when an arena frees memory, so nothing stops a span from outliving it. **`Arena.Scratch`** is the
exception. It runs a callback with a `ScratchScope` to allocate from, frees what was allocated when the
callback returns, and the compiler makes sure nothing allocated is still reachable then (with one
exception, [checked when the program runs](#nested-calls)).

Data goes in and out through a state passed by `ref` and through the callback's return value, so the
lambda can be `static` and allocates nothing after its first call. The state is usually a small
`ref struct` of your own, which may hold spans of yours:

<div class="lang-text" data-lang="csharp">

<!-- sample: samples/Scratch.cs state -->
```csharp
// What Arena.Scratch passes to its callback by ref: the data going in.
public ref struct Job
{
    public ReadOnlySpan<int> Input;
}
```

</div>

<div class="lang-text" data-lang="fsharp">

F# passes the data in by value instead, `ScratchFuncIn` with a `ReadOnlySpan<int>` here: F# has no `scoped`, so the SDK refuses a `ref struct` state passed by `ref` (ZERO006). The callback is a module-level value, made once, as C#'s `static` lambda is.

</div>

<!-- sample: samples/Scratch.cs scratch -->
```csharp
int[] scores = { 5, 3, 8, 1 };
var job = new Job { Input = scores };
int median = Arena.Scratch(ref job,
    static (scoped ScratchScope scratch, scoped ref Job state) =>
    {
        // A copy to sort, so the caller's array keeps its order.
        Span<int> copy = scratch.AllocSpan<int>(state.Input.Length);
        state.Input.CopyTo(copy);
        copy.Sort();
        return copy[copy.Length / 2];
    });
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs scratch -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// The data going in, by value: a span of the caller's array. The callback
// is made once, a module-level value, as C#'s static lambda is.
let medianOf =
    ScratchFuncIn<ReadOnlySpan<int>, int>(fun scratch input ->
        // A copy to sort, so the caller's array keeps its order.
        let copy = scratch.AllocSpan<int>(input.Length)
        input.CopyTo(copy)
        copy.Sort()
        copy[copy.Length / 2])

let scores = [| 5; 3; 8; 1 |]
let median = Arena.Scratch(ReadOnlySpan<int>(scores), medianOf)
```

<div class="lang-text" data-lang="csharp">

The scope is a `ref struct` passed as a `scoped` parameter, so C#'s own escape rules apply to
everything it hands out. Returning a span or a ref from the callback, putting it in the state, in a
field or a static, handing the scope itself out: each is a compile error, not a dangling pointer.
Leaving out `scoped` doesn't open a way out, since a lambda that could leak no longer matches the
delegate. `tests/must-not-compile/` holds one program per way, and `test.sh` checks that the compiler
refuses each. No `unsafe` is needed anywhere.

</div>

<div class="lang-text" data-lang="fsharp">

In F#, the scope is a `ref struct` too, and F#'s rules for them keep everything it hands out inside the
callback: a closure can't capture a span, a field, a ref cell or a module-level value can't hold one,
and the callback can't return one. Each is a compile error. F# has no `scoped`, which is why the
by-ref state form refuses a `ref struct` state (ZERO006); the by-value forms are the ones F# uses.
`sdk/test/fixtures/fs-must-not-compile/` holds one program per way out, and the SDK's tests check
that the build refuses each.

</div>

When the data only goes in, or is a span the callback fills, pass it by value instead: the callback
gets a copy, which for a span still points at your items:

<!-- sample: samples/Scratch.cs input -->
```csharp
// An input passed by value: the callback gets a copy of the span,
// which points at the same items, so it can fill them.
Span<int> squares = stackalloc int[4];
Arena.Scratch(squares,
    static (scoped ScratchScope scratch, Span<int> output) =>
    {
        ScratchList<int> work = scratch.List<int>();
        for (int i = 1; i <= output.Length; i++)
            work.Add(i * i);
        work.AsSpan().CopyTo(output);
    });
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs input -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// An input passed by value: the callback gets a copy of the span, which
// points at the same items, so it can fill them.
let squaresInto =
    ScratchActionIn<Span<int>>(fun scratch output ->
        let work = scratch.List<int>()
        for i in 1 .. output.Length do
            work.Add(i * i)
        work.AsSpan().CopyTo(output))

let squares: int[] = Array.zeroCreate 4
Arena.Scratch(Span<int>(squares), squaresInto)
```

The memory comes from a scratch arena of the thread's own, not from one of yours, so the Restore hazard
can't happen: an `ArenaList` of yours that grows during the callback grows in its own arena. Calls nest.

<!-- sample: samples/Scratch.cs growing -->
```csharp
// A list of yours that grows during the callback grows in its own
// arena, so the scratch memory going away doesn't touch it.
Arena arena = Arena.Create(4096);
Arena.DebugChecks = true;
var growing = new Growing { Items = ArenaList<int>.Create(arena, 4) };
Arena.Scratch(ref growing,
    static (scoped ScratchScope scratch, scoped ref Growing state) =>
    {
        Span<int> temp = scratch.AllocSpan<int>(100);
        for (int i = 0; i < temp.Length; i++)
            state.Items.Add(i);
    });
Check("your list is intact",
    growing.Items.Count == 100 && growing.Items.Get(99) == 99);
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs growing -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// A list of yours that grows during the callback grows in its own arena,
// so the scratch memory going away doesn't touch it. An ArenaList is a handle:
// the callback's copy adds to the same list.
let fillList =
    ScratchActionIn<ArenaList<int>>(fun scratch items ->
        let temp = scratch.AllocSpan<int>(100)
        for i in 0 .. temp.Length - 1 do
            items.Add(i) |> ignore)

let yours = Arena.Create(4096un)
let growing = ArenaList<int>.Create(yours, 4)
Arena.Scratch(growing, fillList)
check "your list is intact" (growing.Count = 100 && growing.Get(99) = 99)
```

### Scratch collections

Besides spans, the scope makes lists and text that grow as needed, `ScratchList<T>` and
`ScratchText`. They are `ref struct`s too, so the same rules keep them inside the callback. What you
keep is copied out into an arena of yours: a string with `ToArenaString(arena)`, a list with
`Clone(arena)` (below, with the dictionary):

<!-- sample: samples/Scratch.cs lists -->
```csharp
// Lists and text from the scope grow as needed and go away with the
// rest of the scratch memory. The string to keep is copied out into
// an arena of yours.
Arena keep = Arena.Create(4096);
string report = Arena.Scratch(ref keep,
    static (scoped ScratchScope scratch, scoped ref Arena target) =>
    {
        ScratchList<int> evens = scratch.List<int>(4);
        for (int i = 18; i >= 0; i -= 2)
            evens.Add(i);
        evens.AsSpan().Sort();

        ScratchText text = scratch.Text();
        text.Append($"{evens.Count} evens:");
        foreach (int even in evens)
            text.Append($" {even}");
        return text.ToArenaString(target);
    });
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs lists -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// Lists and text from the scope grow as needed and go away with the rest
// of the scratch memory. The string to keep is copied out into an arena of
// yours.
let evensReport =
    ScratchFuncIn<Arena, string>(fun scratch target ->
        let evens = scratch.List<int>(4)
        for i in 18 .. -2 .. 0 do
            evens.Add(i)
        evens.AsSpan().Sort()

        let text = scratch.Text()
        text.Append(evens.Count)
        text.Append(" evens:")
        for even in evens do
            text.Append(' ')
            text.Append(even)
        text.ToArenaString(target))

let keep = Arena.Create(4096un)
let report = Arena.Scratch(keep, evensReport)
```

`scratch.Dict<TKey, TValue>()` and `scratch.HashSet<T>()` are the dictionary and set for scratch
work, compared as `Dict` and `ArenaHashSet` are:

<!-- sample: samples/Scratch.cs dict -->
```csharp
// Count each roll in a dictionary that goes away with the scratch
// memory; only the most common roll comes out.
int[] rolls = { 3, 6, 3, 1, 6, 3 };
var dice = new Job { Input = rolls };
int mostCommon = Arena.Scratch(ref dice,
    static (scoped ScratchScope scratch, scoped ref Job state) =>
    {
        ScratchDict<int, int> counts = scratch.Dict<int, int>();
        int best = 0, bestCount = 0;
        foreach (int roll in state.Input)
        {
            counts.TryGet(roll, out int count);
            counts.Set(roll, ++count);
            if (count > bestCount)
                (best, bestCount) = (roll, count);
        }
        return best;
    });
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs dict -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// Count each roll in a dictionary that goes away with the scratch memory;
// only the most common roll comes out.
let mostCommonOf =
    ScratchFuncIn<ReadOnlySpan<int>, int>(fun scratch rolls ->
        let counts = scratch.Dict<int, int>()
        let mutable best = 0
        let mutable bestCount = 0
        for roll in rolls do
            let mutable count = 0
            counts.TryGet(roll, &count) |> ignore
            count <- count + 1
            counts.Set(roll, count) |> ignore
            if count > bestCount then
                best <- roll
                bestCount <- count
        best)

let rolls = [| 3; 6; 3; 1; 6; 3 |]
let mostCommon = Arena.Scratch(ReadOnlySpan<int>(rolls), mostCommonOf)
```

`Clone(arena)` copies a scratch collection into an arena of yours, to keep after the callback: a
`ScratchDict` becomes a `Dict`, a `ScratchHashSet` an `ArenaHashSet` and a `ScratchList` an
`ArenaList`. Only the copy's memory comes from your arena; the scratch one goes as usual:

<!-- sample: samples/Scratch.cs dict-clone -->
```csharp
// Clone copies a scratch dictionary into an arena of yours, to keep
// after the callback.
Arena results = Arena.Create(4096);
Dict<int, int> kept = Arena.Scratch(ref results,
    static (scoped ScratchScope scratch, scoped ref Arena target) =>
    {
        ScratchDict<int, int> squares = scratch.Dict<int, int>(4);
        for (int i = 0; i < 100; i++)
            squares.Set(i, i * i);
        squares.Remove(50);
        return squares.Clone(target);
    });
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs dict-clone -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// Clone copies a scratch dictionary into an arena of yours, to keep after
// the callback.
let squaresTable =
    ScratchFuncIn<Arena, Dict<int, int>>(fun scratch target ->
        let table = scratch.Dict<int, int>(4)
        for i in 0 .. 99 do
            table.Set(i, i * i) |> ignore
        table.Remove(50) |> ignore
        table.Clone(target))

let results = Arena.Create(4096un)
let kept = Arena.Scratch(results, squaresTable)
```

A list comes out the same way:

<!-- sample: samples/Scratch.cs list-clone -->
```csharp
// Clone copies a scratch list into an arena of yours: the items
// to keep, without the scratch list's spare room.
ArenaList<int> squaresKept = Arena.Scratch(ref keep,
    static (scoped ScratchScope scratch, scoped ref Arena target) =>
    {
        ScratchList<int> squares = scratch.List<int>();
        for (int i = 1; i <= 5; i++)
            squares.Add(i * i);
        return squares.Clone(target);
    });
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs list-clone -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// Clone copies a scratch list into an arena of yours: the items to keep,
// without the scratch list's spare room.
let squaresList =
    ScratchFuncIn<Arena, ArenaList<int>>(fun scratch target ->
        let squares = scratch.List<int>()
        for i in 1 .. 5 do
            squares.Add(i * i)
        squares.Clone(target))

let keptList = Arena.Scratch(results, squaresList)
```

A `ScratchPool<T>` from `scratch.Pool<T>()` holds items found by handles, as a `Pool<T>` does. Its
`MoveTo` moves an item into a pool of yours, which is how a result made in scratch memory is kept. The
items here are a different `Job`, a plain struct that pools can hold:

<div class="lang-text" data-lang="csharp">

<!-- sample: samples/Links.cs task -->
```csharp
// A task that waits for another: items in a pool point at each other with
// handles, which are plain structs too.
public struct Job
{
    public int Id;
    public Handle<Job> WaitsFor;
}
```

</div>

<!-- sample: samples/Links.cs scratch-pool -->
```csharp
// Work in a scratch pool, then move the one result to keep into a
// pool of yours; the rest goes with the scratch memory.
var results = Pool<Job>.Create(arena);
Handle<Job> best = Arena.Scratch(ref results,
    static (scoped ScratchScope scratch, scoped ref Pool<Job> keep) =>
    {
        ScratchPool<Job> tries = scratch.Pool<Job>();
        Handle<Job> top = default;
        for (int id = 1; id <= 20; id++)
        {
            Handle<Job> next = tries.Add(new Job { Id = id * 7 % 20 });
            if (top.IsNull || tries[next].Id > tries[top].Id)
                top = next;
        }
        return tries.MoveTo(keep, ref top);
    });
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs scratch-pool -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// A job that waits for another: items in a pool point at each other with
// handles, which are plain structs too.
[<Struct>]
type Job =
    val mutable Id: int
    val mutable WaitsFor: Handle<Job>
    new(id) = { Id = id; WaitsFor = Unchecked.defaultof<Handle<Job>> }

// Work in a scratch pool, then move the one result to keep into a pool of
// yours; the rest goes with the scratch memory.
let bestJob =
    ScratchFuncIn<Pool<Job>, Handle<Job>>(fun scratch keep ->
        let tries = scratch.Pool<Job>()
        let mutable top = Unchecked.defaultof<Handle<Job>>
        for id in 1 .. 20 do
            let next = tries.Add(Job(id * 7 % 20))
            if top.IsNull || tries[next].Id > tries[top].Id then
                top <- next
        tries.MoveTo(keep, &top))

let jobs = Pool<Job>.Create(yours)
let best = Arena.Scratch(jobs, bestJob)
```

### Nested calls

One rule is beyond the compiler. A state passed by `ref` to a nested `Arena.Scratch` can carry the
outer scope, or a list or text it made, and anything they allocated in there would be freed with the
inner call's memory. So they allocate only while their own callback is the innermost one running:
inside the nested call they can still be read and written, but allocating from the outer scope,
adding to the outer list or appending to the outer text stops the program with a message saying so.

### Where scratch memory comes from

Each thread, and each fiber, keeps the first block of its scratch arena until it ends: 16 KB, or 2 KB on
a microcontroller or a C64. A callback that needs more gets it from malloc and gives it back when it
returns, every time. `Arena.ScratchSize` changes the first block's size, larger so that big callbacks
stop calling malloc, or smaller where many fibers each need a little. `Arena.ScratchMaxCapacity` limits
how far a scratch arena may grow: a callback that needs more stops the program, with a message. Set to
the same as `ScratchSize`, it makes each scratch arena one block that never calls malloc again. Both
apply to the scratch arenas made afterwards, and a thread or fiber makes its own on its first `Scratch`
call, so set them first thing in `Main`.

For one call, the scratch memory can come from a buffer of yours instead: pass a `Span<byte>` first. An
arena in the buffer stands in for the thread's scratch arena until the callback returns, the `Scratch`
calls nested in it included. Nothing comes from malloc, and a callback that needs more than the buffer
holds stops the program. The call is `unsafe`, because the arena keeps its bookkeeping in the buffer:
nothing may read or write the buffer until the callback returns, the callback included, so don't pass it
the buffer as its state or input. The compiler still keeps everything the scope gives out inside the
callback.

<!-- sample: samples/Scratch.cs buffer -->
```csharp
// Memory of yours instead of the thread's scratch arena, for one
// call and the Scratch calls nested in it: no malloc, and a fixed
// size (needing more than the buffer holds stops the program).
Span<byte> memory = stackalloc byte[2048];
int total;
// SAFETY: nothing else uses memory until the call returns.
unsafe
{
    total = Arena.Scratch(memory,
        static (scoped ScratchScope scratch) =>
        {
            Span<int> numbers = scratch.AllocSpan<int>(100);
            for (int i = 0; i < numbers.Length; i++)
                numbers[i] = i;
            int sum = 0;
            foreach (int n in numbers)
                sum += n;
            return sum;
        });
}
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs buffer -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// Memory of yours instead of the thread's scratch arena, for one call and
// the Scratch calls nested in it: no malloc, and a fixed size (needing more
// than the buffer holds stops the program).
let sumOfHundred =
    ScratchFunc<int>(fun scratch ->
        let numbers = scratch.AllocSpan<int>(100)
        for i in 0 .. numbers.Length - 1 do
            numbers[i] <- i
        let mutable sum = 0
        for n in numbers do
            sum <- sum + n
        sum)

[<Safety "nothing else uses memory until the call returns">]
let sumInBuffer (memory: byte[]) =
    Arena.Scratch(Span<byte>(memory), sumOfHundred)

let total = sumInBuffer (Array.zeroCreate 2048)
```

A scope from outside such a call can still allocate inside it: its memory is in another arena, which the
call doesn't free.

`Arena.ScratchOnStack` does the same without `unsafe`: it takes a size and puts the buffer on its own
stack frame, where nothing but the scope can reach it. The memory comes out of the thread's or fiber's
stack, so keep the size well under that: a fiber's stack is 256 KB by default, but 32 KB on DOS, 4 KB
on a microcontroller and 2 KB on a C64.

<!-- sample: samples/Scratch.cs on-stack -->
```csharp
// The same in memory on ScratchOnStack's own stack frame: safe,
// since nothing but the scope sees it.
int sumOfSquares = Arena.ScratchOnStack(1024,
    static (scoped ScratchScope scratch) =>
    {
        ScratchList<int> items = scratch.List<int>(8);
        for (int i = 1; i <= 10; i++)
            items.Add(i * i);
        int sum = 0;
        foreach (int item in items)
            sum += item;
        return sum;
    });
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs on-stack -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// The same in memory on ScratchOnStack's own stack frame: safe, since
// nothing but the scope sees it.
let squaresSum =
    ScratchFunc<int>(fun scratch ->
        let items = scratch.List<int>(8)
        for i in 1 .. 10 do
            items.Add(i * i)
        let mutable sum = 0
        for item in items do
            sum <- sum + item
        sum)

let sumOfSquares = Arena.ScratchOnStack(1024, squaresSum)
```

### Types of your own

Make a type a plain struct unless it has to hold a span or a scratch list or text: only then does it
need to be a `ref struct`, which can't go in arrays, lists, class fields or lambdas.

What the scope can give out is what the compiler can follow: spans, refs and `ref struct`s. A type of
your own works with it in one of two shapes. A struct with only unmanaged fields (numbers, enums, other
such structs) comes from `scratch.Alloc<T>()` and is used through the `ref` it returns:

<div class="lang-text" data-lang="csharp">

<!-- sample: samples/Scratch.cs own-struct -->
```csharp
// Only unmanaged fields, so the scope can allocate one.
public struct Particle
{
    public float X;
    public float Y;
    public float Speed;
}
```

</div>

Unlike `stackalloc`, that memory isn't on the stack: its size can be decided at run time and be as
large as the machine allows, and a helper called from the callback can allocate and return it, since
it stays valid until the callback returns:

<div class="lang-text" data-lang="csharp">

<!-- sample: samples/Scratch.cs spawn -->
```csharp
// Scratch memory isn't on the stack: a helper can allocate it and hand it
// back, and it lives until the callback that called the helper returns.
static Span<Particle> Spawn(ScratchScope scratch, int count)
    => scratch.AllocSpan<Particle>(count);
```

</div>

A `ref struct` made of scratch pieces (spans, `ScratchList`, `ScratchText`) is an ordinary local filled
from the scope. Build a collection of your own the same way, on a `ScratchList` or a span from the
scope, and it gets the same guarantees with no `unsafe`, including the nested-call check, which the
list it holds makes:

<div class="lang-text" data-lang="csharp">

<!-- sample: samples/Scratch.cs own-collection -->
```csharp
// A collection of your own for scratch memory: a ref struct built on a
// ScratchList, so the compiler keeps it inside the callback too, and the
// list's own checks cover it in nested calls.
public ref struct ScratchStack<T> where T : unmanaged
{
    ScratchList<T> _items;

    public ScratchStack(ScratchScope scratch) => _items = scratch.List<T>();

    public int Count => _items.Count;

    public void Push(T item) => _items.Add(item);

    public T Pop()
    {
        int last = _items.Count - 1;
        T top = _items[last]; // an empty stack stops the program here
        _items.RemoveAt(last);
        return top;
    }
}
```

</div>

<div class="lang-text" data-lang="fsharp">

In F#, a struct with only unmanaged fields comes from the scope the same way, through a byref (`let particle = &scratch.Alloc<Particle>()`), and the scope's own lists serve as a stack:

</div>

<!-- sample: samples/Scratch.cs own-types -->
```csharp
int popped = Arena.Scratch(static (scoped ScratchScope scratch) =>
{
    // An unmanaged struct comes from the scope, used through a ref.
    ref Particle particle = ref scratch.Alloc<Particle>();
    particle.Speed = 2;

    // A ref struct of scratch pieces is an ordinary local.
    var stack = new ScratchStack<int>(scratch);
    for (int i = 1; i <= 3; i++)
        stack.Push(i * (int)particle.Speed);
    return stack.Pop() * 10 + stack.Count;
});
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs own-types -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// Only unmanaged fields, so the scope can allocate one.
[<Struct>]
type Particle =
    val mutable X: float32
    val mutable Y: float32
    val mutable Speed: float32

let speeds =
    ScratchFunc<int>(fun scratch ->
        // An unmanaged struct comes from the scope, used through a byref.
        let particle = &scratch.Alloc<Particle>()
        particle.Speed <- 2.0f
        let stack = scratch.List<int>()
        for i in 1 .. 3 do
            stack.Add(i * int particle.Speed) |> ignore
        let top = stack[stack.Count - 1]
        stack.RemoveAt(stack.Count - 1) |> ignore
        top * 10 + stack.Count)

let popped = Arena.Scratch(speeds)
```

A class can't come from scratch memory, and neither can a struct holding a `string`, an array or any
other reference. A reference can be copied anywhere (a static, a field of another object, the return
value), so nothing can make sure it is gone when the callback returns. A `ref struct` that keeps an
`Arena` and makes an `ArenaList<T>` in it is no better: nothing ties that arena to the callback. For those,
and for code you didn't write that creates objects with `new`, use `AllocateObjectsHere`, below, and
its `unsafe` promise.

## Ordinary objects in an arena

Code you didn't write for arenas still allocates the ordinary way: `new`, a lambda that captures a
variable, a boxed struct, `a + b` on strings. Inside `AllocateObjectsHere`, all of that goes into the
arena instead of to `calloc`, so resetting the arena frees it. A loop that would leak on every round
then leaks nothing:

<!-- sample: samples/Arena.cs object-scope -->
```csharp
// Ordinary C# allocates with calloc and never frees. Inside
// AllocateObjectsHere the same code allocates in the arena, so
// resetting it frees everything the round created.
Arena rounds = Arena.Create(4096);
long heapBefore = System.GC.GetTotalAllocatedBytes();
int total = 0;
for (int round = 0; round < 1000; round++)
{
    Arena.ObjectScope objects;
    // SAFETY: nothing created in the round is kept past the Reset.
    unsafe { objects = rounds.AllocateObjectsHere(); }
    using (objects)
    {
        int[] cells = new int[16];            // an array
        int offset = round;
        System.Func<int, int> shift = x => x + offset; // closure, delegate
        string text = Echo("ab") + Echo("cd"); // a new string
        total += shift(cells.Length) + text.Length;
    }
    unsafe { rounds.Reset(); } // SAFETY: see above.
}
long heapGrowth = System.GC.GetTotalAllocatedBytes() - heapBefore;
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs object-scope -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// Ordinary F# allocates with calloc and never frees. Inside an object
// scope the same code allocates in the arena, so resetting it frees
// everything the round created: the array, the closure, the string.
let rounds = Arena.Create(4096un)

[<Safety "nothing created in a round is kept past the Reset">]
let round (n: int) =
    let result =
        use _ = rounds.AllocateObjectsHere()
        let cells: int[] = Array.zeroCreate 16
        let shift = fun x -> x + n
        let text = echo "ab" + echo "cd"
        shift cells.Length + text.Length
    rounds.Reset()
    result

let heapBefore = GC.GetTotalAllocatedBytes()
let mutable rounded = 0
for i in 0 .. 999 do
    rounded <- rounded + round i
let heapGrowth = GC.GetTotalAllocatedBytes() - heapBefore
```

`GC.GetTotalAllocatedBytes()` counts only the memory that is never freed, so it is the way to check.
In this sample, a thousand rounds add nothing to it, and the arena keeps a single block.

The scope is `unsafe` for the same reason `Reset` is: objects made inside it die with the arena, so
nothing may keep a reference to one. The compiler can break that rule for you in two ways:

- **Cached lambdas.** A lambda that captures nothing is created the first time it runs and kept in a
  hidden static field. If that first time is inside the scope, the static field ends up pointing into
  the arena. Run such code once before opening a scope. With `Arena.DebugChecks` on when the arena
  was created, `Reset`, `Restore` and `Destroy` check every static field and stop the program if one
  points into the memory they are about to free. Static constructors are safe: whatever one creates
  is allocated outside every scope, since it's kept for the rest of the program. A cache of your own
  has the same problem; [Caches filled on first use](#caches-filled-on-first-use) shows the fix.
- **Captured variables from outside.** A lambda that captures a variable declared outside the scope is
  cached in the object that holds that variable, which the check can't see. Declare what a lambda
  captures inside the scope, or in a method called from it. `CountAbove` declares the variable its
  lambda captures, `limit`, as a parameter, so the closure is made inside the scope on every call:

<div class="lang-text" data-lang="csharp">

<!-- sample: samples/Queries.cs capture-method -->
```csharp
// The trap: the lambda captures `limit`, so every call of CountAbove
// allocates a closure to hold `limit`, and a delegate, never freed.
static int CountAbove(int[] numbers, int limit)
    => numbers.AsQuery().Where(x => x > limit).Count();
```

</div>

<div class="lang-text" data-lang="csharp">

<!-- sample: samples/Queries.cs capture-in-scope -->
```csharp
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
```

</div>

<div class="lang-text" data-lang="fsharp">

F# has no trap of this kind. fsc keeps a lambda that captures nothing in a static field it fills when the module starts, outside any scope, and makes a closure for one that captures where it's called, which inside an object scope goes in the arena with the rest. `samples/Memory.fs` above checks that its thousand rounds leave nothing on the heap.

</div>

Async work is the other thing that can outlive a scope without your code keeping a reference. An async
method that awaits, a `Task.Delay`, a `Task.Run`, a `Task.RunOnThread` call, an async file read,
write or flush: each is an object made in the scope, and the library keeps it on a queue until it runs or
finishes, while a call on another thread, or a read into an arena's buffer, may still be using that
memory. A `Task.RunOnThread` call made outside the scope counts too when the method it calls is on an
object in the arena. If the scope ends first, the queue points at freed memory, and the program goes wrong later,
far from the cause. So await what a scope starts before the scope ends:

```text
 scope opens ── Task.Delay(1000) made in the arena, put on the timer list
 scope ends  ── arena memory freed; the timer list still points at it
 1 s later   ── the timer fiber completes freed memory
```

With `Arena.DebugChecks` on when the arena was created, `Reset`, `Restore` and `Destroy` look at the
thread's queues too, and stop the program naming what is still waiting:

```text
Arena "frame":
Arena.Restore: a Task.Delay hasn't finished, and memory it uses is about to be freed. Await it first.
```

### Caches filled on first use

A static field that is filled the first time it's needed, a table or a lookup, is filled by whichever
code needs it first. If that code runs inside an object scope, the table goes into the scope's arena,
the arena frees it, and the static field is left pointing at freed memory:

```text
 scope opens ── Unit(1) finds s_units empty, makes the table in the arena
 Reset       ── arena memory freed; s_units still points at it
 Unit(2)     ── reads freed memory, or what the arena put there since
```

Make the cache inside `using (ObjectAllocator.Lasting())` (in `System.Runtime`). Until it ends, `new`
on this thread allocates with `calloc`, as in a static constructor, so the cache lasts for the whole
program wherever its first use comes from. Outside every object scope it changes nothing.

<!-- sample: samples/Arena.cs lasting -->
```csharp
// A cache a static fills the first time it's needed. That first time
// may be inside an object scope, whose arena frees what it made;
// Lasting() makes the cache with calloc instead, for the whole program.
static string[] s_units;

static string Unit(int power)
{
    if (s_units == null)
        using (System.Runtime.ObjectAllocator.Lasting())
            s_units = new string[] { "B", "KB", "MB", "GB" };
    return s_units[power];
}
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs lasting -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// A cache a module fills the first time it's needed. That first time may
// be inside an object scope, whose arena frees what it made; Lasting()
// makes the cache with calloc instead, for the whole program.
let mutable units: string[] = null

let unitOf (power: int) =
    if isNull units then
        use _ = System.Runtime.ObjectAllocator.Lasting()
        units <- [| "B"; "KB"; "MB"; "GB" |]
    units[power]
```

zerocore and `lib/` fill their own caches this way: the invariant culture, time zones, number
formats. Without `Lasting()`, `Arena.DebugChecks` catches it when the arena is freed:

```text
Arena "frame":
Arena.Reset: a static field points at an object it is about to free: a lambda that captures nothing first run in an object scope (run it once before), or a cache filled there (make it in ObjectAllocator.Lasting()).
```

A static constructor needs none of this: what it makes is always kept outside every scope. Prefer one
when the cache can be made at startup.

The SDK finds such caches when it builds: a method that fills a static outside a static constructor
(in F#, a module's `let mutable` outside its module's own code) gets warning ZERO025, unless it uses
`Lasting()`. Storing `null`, a string literal or another static's value is fine. When what a method
stores can't come from a scope, such as an object the program passed in, say why on the field and
name the methods whose stores that covers:

```csharp no-sample
[ScopeSafe("the program's own writer, passed in", nameof(SetLog))]
static TextWriter s_log;

public static void SetLog(TextWriter log) => s_log = log;
```

A store in a lambda, an F# closure or a `task { }` counts as the function it's written in: name that
one. A store from any other method still warns, and so does a method named that no longer stores to
the field. `-p:ZeroStaticsCheck=false` turns the check off. The lambdas the compiler caches in statics
aren't warned about, since you can't move them: `Arena.DebugChecks` finds those when the program runs.

### Freeing objects when the block ends

`OpenObjectScope()` is `AllocateObjectsHere()` and `OpenScope()` in one: objects go into the arena while
the block runs, and closing it frees them, so they live exactly as long as the `using` block. Nothing
has to call `Reset`, and the arena can hold longer-lived data from before the scope, which stays:

<!-- sample: samples/Arena.cs object-scope-free -->
```csharp
// OpenObjectScope also frees what the block created when it closes,
// so objects live exactly as long as the using block. The arena can
// hold longer-lived data too: only what came after the scope opened
// is freed.
Arena scoped = Arena.Create(4096);
int* kept = scoped.Alloc<int>();       // lives past every scope
unsafe { *kept = 42; } // SAFETY: kept points at an int in scoped.
nuint usedOutside = scoped.Used;
long heapBeforeFrames = System.GC.GetTotalAllocatedBytes();
int frameTotal = 0;
for (int round = 0; round < 1000; round++)
{
    Arena.ObjectScope objects;
    // SAFETY: nothing created inside is used after the block.
    unsafe { objects = scoped.OpenObjectScope(); }
    using (objects)
    {
        int[] cells = new int[16];
        string text = Echo("ab") + Echo("cd");
        frameTotal += cells.Length + text.Length;
    }   // cells and text are freed here
}
long frameHeapGrowth = System.GC.GetTotalAllocatedBytes() - heapBeforeFrames;
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs object-scope-free -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// arena frame { } frees what its body created when it ends, so objects
// live exactly as long as the body; only a number, a struct of numbers or
// a string (copied out) comes back. The arena can hold longer-lived data
// too: only what came after the scope opened is freed.
let scoped = Arena.Create(4096un)
let longLived = scoped.Alloc<int>()
NativePtr.write longLived 42

[<Safety "the body returns an int and stores nothing outside">]
let frameRound () =
    arena scoped {
        let cells: int[] = Array.zeroCreate 16
        let text = echo "ab" + echo "cd"
        return cells.Length + text.Length
    }

let usedOutside = scoped.Used
let mutable frameTotal = 0
for _ in 1 .. 1000 do
    frameTotal <- frameTotal + frameRound ()
```

Both sets of rules apply: nothing created inside may be kept past the block, and no collection created
before the scope may grow inside it.

A scope applies only to the thread that opens it, so each thread of a [parallel loop](../how-to/run-in-parallel.html)
can send its objects to an arena of its own.

### Keeping a value while its arena is emptied

An arena frees everything in it at once, which suits data that dies together. A value that changes
for as long as the program runs doesn't: an immutable one (an F# record updated with `with`, a list
with an item added in front, a model in an Elmish-style update loop) makes a new version on every
change and leaves the old one behind. Nothing frees the old versions, so its arena grows with every
change, and it can't be reset while the newest version still lives in it.

`Arena.CopyOut` copies a value, and every object it reaches in that arena, to wherever objects are
going now, so the arena can then be emptied. Two arenas taking turns keep such a value bounded:
changes go into the live one, and when it has grown enough, the value moves to the other one and the
live one is reset, old versions and all.

```text
live arena (before)                spare arena (after CopyOut)
[v1][v2][list][v3][old] ... [v9]   [v9][list]
                                        |
static data, other arenas: shared  -> ["title"]  (not copied)

live.Reset(): v1..v9 freed at once; the two arenas swap roles
```

<!-- sample: samples/ArenaCopies.cs copy-out-move -->
```csharp
// The value copied out of `from` into `to`, then `from` emptied,
// old versions and all.
static T Move<T>(ref Arena from, ref Arena to, T value) where T : class
{
    Arena.ObjectScope objects;
    // SAFETY: what is made here is the copy, which is kept; `to`
    // isn't emptied while the caller keeps it.
    unsafe { objects = to.AllocateObjectsHere(); }
    T copy;
    using (objects)
        copy = from.CopyOut(value);
    // SAFETY: nothing from `from` is used after the copy.
    unsafe { from.Reset(); }
    return copy;
}
```

<!-- sample: samples/ArenaCopies.cs copy-out-loop -->
```csharp
// Every change makes a new board in the live arena, s_first.
// Past the limit, the board moves to s_second, and the two
// swap: the copy's arena is the live one now.
using (Into(s_first))
    board = board.Add(i % 7);
if (s_first.Used > Limit)
{
    board = Move(ref s_first, ref s_second, board);
    (s_first, s_second) = (s_second, s_first);
    moves++;
}
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs copy-out -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// An immutable value makes a new version on every change and leaves the
// old one behind, which nothing frees. Two arenas take turns: changes go
// into the live one; when it has grown enough, the value is copied into
// the other one, and the live one is emptied, old versions and all.
type Board = { Cards: int list; Moves: int }

let mutable live = Arena.Create(4096un, "live")
let mutable spare = Arena.Create(4096un, "spare")
let mutable board = { Cards = []; Moves = 0 }

[<Safety "only the copy is kept past the Reset">]
let compact () =
    board <-
        use _ = spare.AllocateObjectsHere()
        live.CopyOut board
    live.Reset()
    let emptied = live
    live <- spare
    spare <- emptied

[<Safety "compact copies the board out before each Reset">]
let play (card: int) =
    board <-
        use _ = live.AllocateObjectsHere()
        { Cards = card :: List.truncate 49 board.Cards
          Moves = board.Moves + 1 }
    if live.Used > 16384un then compact ()

for i in 1 .. 20000 do
    play (i % 7)
```

In the sample, 20,000 changes to a board of 50 cards with ten boards of undo stay under twice the
64 KB limit, where one arena would hold every board ever made.

CopyOut needs no code for your types: the compiler writes down, for every type, where its references
are (the map .NET's collector uses), and CopyOut follows it. It copies objects, arrays, strings,
closures and boxed values. An object reached twice is copied once, so shared structure stays shared
(ten undo boards that share most of their cards copy as one set of cards), and cycles are fine.
.NET's collections (`List<T>`, `Dictionary`, `HashSet<T>`, `Queue<T>`, `Stack<T>`, `BitArray`) are
copied too, and the copies grow in the arena they were copied to.

What it doesn't do:

- **Objects outside the arena are shared, not copied.** String literals, static data, objects in
  other arenas or on the heap outlive the arena anyway. But one that points back into the arena
  still points there after the copy, so make the value's objects in the arena, root included. A
  root made outside that reaches the arena's objects stops the program.
- **Only references are followed.** A pointer into the arena's memory (a field of pointer type, or
  lib's `ArenaList`, `Dict` and the like, which keep their items there) is copied as a number and is
  stale once the arena is reset; `Arena.DebugChecks` catches a later use. Use .NET's collections in
  values you copy out.
- **Objects must go elsewhere.** Calling it while `AllocateObjectsHere` sends objects into the same
  arena stops the program.

On .NET (`ZeroTarget=dotnet`) objects aren't in arenas and the collector frees old versions, so
`CopyOut` returns the value itself and the same code runs there.

## Running out of memory

By default, out of memory is a value you check: null from an allocation, false from `Add`. Where the
code couldn't carry on anyway, create the arena with `throwOnOutOfMemory: true`. It then throws an
`OutOfMemoryException` instead, so nothing built on that arena has to check: a `Catch.Run` can get it
back ([Out of memory](../how-to/recover-from-errors.html#out-of-memory)), and with none waiting the
program ends with a message. That matters most on DOS
and WebAssembly, where memory really does run out.

On Linux and macOS it rarely does: malloc promises memory the system doesn't have, and a runaway loop
eats RAM until the system kills the program. Give an arena a budget with `maxCapacity`, and it fails
at that size instead, the same way it fails when memory runs out:

<!-- sample: samples/Arena.cs max-capacity -->
```csharp
// A budget: past 64 KB of blocks, allocations fail as if memory had
// run out, even on systems where malloc never says no.
Arena request = Arena.Create(4096, "request", maxCapacity: 64 * 1024);
int* small = request.AllocArray<int>(1000);      // fine
int* huge = request.AllocArray<int>(100_000);    // null: over budget
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs max-capacity -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// A budget: past 64 KB of blocks, allocations fail as if memory had run
// out, even on systems where malloc never says no.
let request = Arena.Create(4096un, "request", maxCapacity = 65536un)
let small = request.AllocArray<int>(1000)       // fine
let huge = request.AllocArray<int>(100_000)     // null: over budget
```

The cap counts the bytes of all blocks together. When the next block would cross it, the block shrinks
to what is left, so an allocation fails only when it can't fit at all. Use it for an arena that holds
what input you don't control turns into (a parsed request, a decoded file) and to give each part of a
small machine its share.

### An arena in a buffer of your own

`Arena.FromBuffer` puts the arena in memory you hand it. It never calls malloc or free, keeps its
bookkeeping at the start of the buffer (about 150 bytes on 64-bit targets, less on
32-bit ones), and can't
grow, so a full buffer fails like running out of memory. `Destroy()` only ends the handle, because the
memory is yours.

For a short-lived arena, the buffer can be on the stack:

<!-- sample: samples/Arena.cs from-buffer -->
```csharp
// An arena in memory you provide: here 1 KB of stack. It never calls
// malloc and never grows; when the buffer is full, allocations fail.
Span<byte> memory = stackalloc byte[1024];
Arena local;
// SAFETY: local isn't used after this method returns.
unsafe { local = Arena.FromBuffer(memory, "local"); }
Point* p = local.Alloc<Point>();
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs from-buffer -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// An arena in memory you provide: here an array made once. It never calls
// malloc and never grows; when the buffer is full, allocations fail.
let memory: byte[] = Array.zeroCreate 1024

[<Safety "the arena is used only inside this function">]
let fitsInBuffer () =
    let local = Arena.FromBuffer(Span<byte>(memory), "local")
    let point = local.Alloc<Particle>()
    let tooBig = local.AllocArray<byte>(2048)
    not (NativePtr.isNullPtr point) && NativePtr.isNullPtr tooBig
```

For one that lives as long as the program, or one too big for the stack, use a static buffer: a struct
with a `fixed` array, kept in a static field. It is part of the program's data, like a global array in
C, so it costs neither heap nor stack, in every build. A `static readonly byte[]` made with
`new byte[512]` usually ends up there too, but only in an optimized build: in Debug it comes from the
heap when the program starts (see [Constant tables](#constant-tables)). The struct's array can also start
filled in: a static constructor that writes it in a loop is worked out while compiling, like a table.

<div class="lang-text" data-lang="csharp">

<!-- sample: samples/SmallArena.cs static-buffer -->
```csharp
// 512 bytes in the program's data, like a global array in C: not on
// the heap, not on the stack.
struct Pool
{
    public fixed byte Bytes[512];
}

static Pool s_pool;
```

</div>

<div class="lang-text" data-lang="csharp">

<!-- sample: samples/SmallArena.cs from-static-buffer -->
```csharp
Arena arena;
unsafe
{
    // SAFETY: s_pool is static, so it outlives the arena, and
    // nothing else uses it.
    fixed (byte* memory = s_pool.Bytes)
        arena = Arena.FromBuffer(memory, 512, "pool");
}
```

</div>

<div class="lang-text" data-lang="fsharp">

F# structs have no fixed-size buffers, so there is no F# version of this: an array made once, as above, or memory from `NativeMemory.Alloc` does the same job from the heap. (F# static values always come from the heap, even in Release: see [Constant tables](#constant-tables).)

</div>

`FromBuffer` is unsafe because the arena can't check that the memory outlives it: an arena on the stack
must not be used after the method that made it returns.

## Constant tables

A lookup table (a gamma curve, squares, a font) is the same on every run. Building it when the program
starts costs time and heap, and in C you'd write it as `static const` data instead. C# has two ways to
get the same result.

Bytes written out in the source become part of the program file, and a `ReadOnlySpan<byte>` property
points straight at them. Other primitive types, such as `int` and `float`, work the same way.

<div class="lang-text" data-lang="csharp">

<!-- sample: samples/Tables.cs span-table -->
```csharp
// The bytes are in the program file and the span points at them: no
// copy, no heap, no code at startup. Read-only.
static ReadOnlySpan<byte> Gamma => [0, 1, 4, 9, 16, 25, 36, 49];
```

</div>

A table that is easier to compute than to type can be computed by the compiler. When it optimizes (a
Release build), the native compiler runs a type's static constructor while compiling, if it can, and
stores the statics it filled in as data. Loops, calls, arrays of numbers and structs, lambdas and string
literals are fine. Some things stop it:

- the operators `^`, `>>`, `>>>` and `~`
- arrays of references, such as `string[]`
- formatting (`ToString`), native calls (`Math.Sqrt`) and pointers
- an array element's address: `ref t[i]`, `&t[i]` or `fixed` (index the array, or use a `Span<T>`
  over it, which works)
- an array another type's static constructor made: `Other.Table[i]`, `Other.Table.Length` or a span
  over it (make the other type's data a `ReadOnlySpan<T>` property, which it reads)
- `try`/`finally` (and so `using`, `lock`, `foreach` over a collection) and methods that call themselves
- more than 100,000 IL instructions, or an array of more than 8,192 elements. The count is per type
  and includes the static constructors of the types it reads: the compiler runs them again as part of
  this one, so two types that each fit can fail together. Each element read from a span is a call,
  about 35 instructions in a simple loop, so a few thousand reads of a `ReadOnlySpan<T>`, all passes
  together, run out. Reading an array a method returns new (`static int[] Ids() => [1, 2, 3];`,
  called once into a local) costs a few, up to the 8,192-element limit; split bigger input over
  several such methods. When the initializer runs at startup instead, as in a Debug build, that
  array is allocated then, where a span costs no memory

Then the compiler says nothing and compiles the static constructor, which runs the first time the type
is used. `[Comptime]` turns that silent fallback into a build error, ZERO017, at the type's first static
initializer. The error says what stopped the compiler and what to do, then quotes its own words:

```text
Program.cs(10,9): error ZERO017: Squares is marked [Comptime], but the native
compiler couldn't work out its statics while compiling, ... Its interpreter has
no ^, >>, >>> or ~; for an unsigned value, x >> n is x / 2^n, which it runs.
(ILC stopped at: Method 'Squares.Make()', opcode 'shr'.)
```

<div class="lang-text" data-lang="csharp">

<!-- sample: samples/Tables.cs comptime-table -->
```csharp
// Worked out while compiling: the program starts with the table already
// in its data. [Comptime] makes a Release build fail (ZERO017) if the
// compiler can't, instead of quietly running Make at startup.
[Comptime]
static class Squares
{
    public static readonly int[] Table = Make();

    static int[] Make()
    {
        var table = new int[256];
        for (int i = 0; i < table.Length; i++)
            table[i] = i * i;
        return table;
    }
}
```

</div>

Debug builds aren't checked, since the compiler runs nothing while compiling unoptimized code. The
C64 and the microcontrollers are the exception: NativeAOT-LLVM always optimizes for them, so their
Debug builds are checked as well. There the SDK looks for the static constructors in the linked
program's symbols, and takes the reason from NativeAOT-LLVM's output.

<div class="lang-text" data-lang="fsharp">

Plain F# module array literals can fold in optimized builds: their fields are in the file's startup
class, whose constructor writes its own statics. A type's `static let` instead uses an `init@` guard
in another type, which ILC cannot write: `[<Comptime>]` reports ZERO017 ("Store into other static").
Other initialization in the same file can also prevent its module arrays from folding. ZERO024 warns
about constant module arrays of 64 or more elements in a startup constructor that did not fold.
Moving the table to a file of its own, with only constant numeric arrays, makes it fold whatever the
other files do. Or put the finished data in a C# library as a `ReadOnlySpan` literal property.
Wrapping an F# array in a span still allocates it.

</div>

## Seeing what an arena does

- **Names.** `Arena.Create(size, "frame")` names an arena, and failure messages then say which arena
  they are about. The arena keeps the reference, so pass a string that outlives it, such as a literal.
- **`Dump()`** prints how full the arena is and its blocks. Many small blocks mean the first block is
  too small for the workload.
- **`PeakUsed`** is the most the arena ever held at once. Run the workload, read it, and pass that as the
  first block's size, so the arena never has to grow.

## Catching stale pointers

By default, a stale pointer isn't detected. After `Reset()`, an old pointer still reads memory that
looks valid. `Arena.DebugChecks` is the debugging aid for that. Set it first thing in `Main`:

<!-- sample: samples/Arena.cs debug-checks -->
```csharp
// Debugging aid: arenas created while DebugChecks is on fill freed memory
// with 0xDD, so a stale pointer reads an obvious pattern instead of the
// old value, and collections stop the program when used after a reset.
Arena.DebugChecks = true;
Arena debug = Arena.Create(256);
int* stale = debug.AllocArray<int>(4);
unsafe { stale[0] = 12345; }
```

<div class="fs-alt"></div>

<!-- sample: samples/Memory.fs debug-checks -->
```fsharp no-check reason="a zero program: the SDK tests build and run it"
// Debugging aid: arenas created while DebugChecks is on fill freed memory
// with 0xDD, so a stale pointer reads an obvious pattern instead of the
// old value, and collections stop the program when used after a reset.
Arena.DebugChecks <- true
let debug = Arena.Create(256un)
let stale = debug.AllocArray<int>(4)
NativePtr.write stale 12345

[<Safety "a test of reading after Reset, on purpose">]
let resetDebug () = debug.Reset()
```

Arenas created afterwards fill freed memory with `0xDD` bytes, so a stale pointer reads `0xDDDDDDDD`
instead of plausible old data. `ArenaList`, `Dict` and `StrBuilder` also check on every use that their
memory is still allocated, and stop the program with a message if it isn't. That catches a collection
used after its arena was reset, and the Restore hazard above.

It can't catch a stale pointer into memory that has since been handed out again. And it costs a fill on
every free and a check on every collection operation, so leave it off in release builds.

`Arena.GuardPages` goes further on Linux, macOS, Windows, Android and iOS. Arenas created while it is
on take their blocks as whole pages from the system, and what they free loses all access, for good. Any
use of freed memory then stops the program at that access, raw pointers and objects from object
scopes included:

<!-- sample: samples/Arena.cs guard-pages -->
```csharp
// Debugging aid: arenas created while GuardPages is on give freed
// memory back to the system for good, so using it stops the program.
Arena.GuardPages = true;
Arena guarded = Arena.Create(256, "guarded");
```

`Arena.GuardOverruns` adds a page without access after every allocation, so reading or writing past
the end of one stops the program too. Both are slow, for testing only.

[Catch arena mistakes](../how-to/catch-arena-mistakes.html) shows them in use, and the
[Arena reference](../reference/arena.html) lists every member.
