// Finds code in zerocore, lib/, libs/ and the F# libraries that keeps a
// view of a collection's storage while it runs code of the caller's.
//
// Why: a List, an ArenaList or an ArenaQueue hands out its own storage as a
// span (CollectionsMarshal.AsSpan, ArenaList.AsSpan, ISeqSource.TryGetSpan).
// Code of the caller's, a lambda, a comparer or a key selector, may add to
// that collection meanwhile: it grows into new storage and, for a List,
// frees the old one, so the span then reads memory that is stale or gone.
// The first version of PR #436 did exactly that, and only review caught it.
//
// A member that hands out such a view is marked [StorageView]: a span, or a
// ref to one item (ScratchList's indexer), which goes stale the same way. A
// ref taken from a view's span (span[i], a field of the item) is the same
// view. The check follows each view through the method's IL and reports it
// when it is:
//
//   read after a call that may run caller code     the #436 bug
//   read or written through (a ref) after one
//   passed into a call that may run caller code    the callee holds it across
//   kept in a field, an object or a static         out of this check's sight
//   returned (or set through out) by an unmarked   its callers wouldn't know
//   member
//
// A call may run caller code if it invokes a delegate, calls through a
// function pointer (unless the pointer comes from a private or internal
// static that the analyzed assemblies only ever set to their own methods, as
// Arena's guard hooks: then it runs those), calls a member of a generic type parameter (a key
// selector or comparer struct, an ISeqSource), calls an interface member or
// an overridable virtual one, or calls a method that does any of those.
// Reading a view's Length is always fine: it is a copy.
//
// The check reads IL and approximates: a report that is fine anyway (the
// caller's code can't reach the collection, the storage stays valid) goes in
// allowed.txt, one line each, with the reason after " # ".
//
// Usage: dotnet run -- <allowed.txt> <assembly.dll> ...
// Exit code 1 if something is reported or allowed.txt has a line that no
// longer matches.

using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: <allowed.txt> <assembly.dll> ...");
    return 2;
}

var allowed = ReadAllowed(args[0]);
if (allowed is null)
    return 2;

var world = new World(args.Skip(1).Select(path => new Module(path)).ToList());
world.ComputeSummaries();

if (Environment.GetEnvironmentVariable("EXCLUSIVITY_WHY") is { Length: > 0 } whyOf)
{
    // Debugging: the chain of calls that makes a method run caller code.
    foreach (var (method, why) in world.RunsCallerCode)
        if (method.Module.MethodName(method.Handle).EndsWith(whyOf, StringComparison.Ordinal))
        {
            var chain = world.Chain(method);
            Console.WriteLine(string.Join("\n  -> ", chain));
            Console.WriteLine();
        }
    return 0;
}

var found = new SortedSet<string>(StringComparer.Ordinal);
foreach (Module m in world.Modules)
    foreach (MethodDefinitionHandle h in m.Reader.MethodDefinitions)
        new Analysis(world, m, h, found).Run();

int failures = 0;
foreach (string report in found)
{
    if (allowed.ContainsKey(report))
        continue;
    Console.WriteLine(report);
    failures++;
}
foreach (string line in allowed.Keys)
{
    if (!found.Contains(line))
    {
        Console.WriteLine($"allowed.txt lists a report that no longer happens: {line}");
        failures++;
    }
}
if (failures > 0)
{
    Console.WriteLine();
    Console.WriteLine($"{failures} problem(s). Read the view before running caller code, or copy it first;");
    Console.WriteLine("or, if the caller's code can't change the collection, add the line to allowed.txt with the reason.");
    return 1;
}
Console.WriteLine($"ok: no view of a collection's storage held across caller code, but the {found.Count} allowed.txt explains");
return 0;

// Lines `report # why`; null after printing what's wrong if one has no reason.
static Dictionary<string, string> ReadAllowed(string path)
{
    var allowed = new Dictionary<string, string>(StringComparer.Ordinal);
    foreach (string raw in File.ReadAllLines(path))
    {
        string line = raw.Trim();
        if (line.Length == 0 || line.StartsWith('#'))
            continue;
        int hash = line.IndexOf(" # ", StringComparison.Ordinal);
        if (hash < 0)
        {
            Console.Error.WriteLine($"{path}: no reason (\" # why\") on: {line}");
            return null;
        }
        allowed[line[..hash].Trim()] = line[(hash + 3)..].Trim();
    }
    return allowed;
}
