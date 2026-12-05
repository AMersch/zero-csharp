// Reports catch blocks (and exception filters) in zerocore and lib/ as they
// are compiled for zero mode. A throw there never reaches a catch block: it
// jumps back to the innermost Catch.Run or ends the program (zerocore/README.md,
// "Catching exceptions"). So a catch block in code built for zero mode is code
// that silently never runs, usually ported from .NET, where it does: the
// program then answers differently from .NET. Code only .NET builds belongs
// in #if ZERO_DOTNET, which this doesn't see.
//
// Usage: <allowed.txt> <assembly.dll> ...
// allowed.txt: "Type::Method # why" per line. Fails on a catch block not
// listed, and on a line that no longer matches one.

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: <allowed.txt> <assembly.dll> ...");
    return 2;
}

var allowed = new Dictionary<string, string>(StringComparer.Ordinal);
foreach (string raw in File.ReadAllLines(args[0]))
{
    string line = raw.Trim();
    if (line.Length == 0 || line.StartsWith('#'))
        continue;
    int hash = line.IndexOf(" # ", StringComparison.Ordinal);
    if (hash < 0)
    {
        Console.Error.WriteLine($"{args[0]}: no reason (\" # why\") on: {line}");
        return 2;
    }
    allowed[line[..hash].Trim()] = line[(hash + 3)..].Trim();
}

var found = new SortedSet<string>(StringComparer.Ordinal);
foreach (string path in args.Skip(1))
{
    using var pe = new PEReader(File.OpenRead(path));
    MetadataReader reader = pe.GetMetadataReader();
    foreach (MethodDefinitionHandle h in reader.MethodDefinitions)
    {
        MethodDefinition method = reader.GetMethodDefinition(h);
        if (method.RelativeVirtualAddress == 0)
            continue;
        MethodBodyBlock body = pe.GetMethodBody(method.RelativeVirtualAddress);
        string type = TypeName(reader, method.GetDeclaringType());
        // The C# compiler wraps an async method's (or async iterator's) whole
        // body, MoveNext of its state machine <Name>d__N, in one catch that
        // hands the exception to SetException. Zero mode reports those
        // throws through Catch.RunStep instead: that outermost catch is
        // expected. A catch written in the method is still reported.
        int skip = -1;
        if (reader.GetString(method.Name) == "MoveNext" && type.Contains("+<", StringComparison.Ordinal))
        {
            int longest = -1;
            for (int i = 0; i < body.ExceptionRegions.Length; i++)
            {
                ExceptionRegion r = body.ExceptionRegions[i];
                if (r.Kind == ExceptionRegionKind.Catch && r.TryLength > longest)
                {
                    longest = r.TryLength;
                    skip = i;
                }
            }
        }
        for (int i = 0; i < body.ExceptionRegions.Length; i++)
        {
            ExceptionRegion region = body.ExceptionRegions[i];
            if (i != skip && region.Kind is ExceptionRegionKind.Catch or ExceptionRegionKind.Filter)
            {
                found.Add(type + "::" + reader.GetString(method.Name));
                break;
            }
        }
    }
}

int problems = 0;
foreach (string where in found)
{
    if (allowed.ContainsKey(where))
        continue;
    Console.WriteLine($"catch block that never runs in zero mode: {where}");
    problems++;
}
foreach (string where in allowed.Keys)
{
    if (found.Contains(where))
        continue;
    Console.WriteLine($"allowed.txt names a method with no catch block (remove the line): {where}");
    problems++;
}
if (problems > 0)
{
    Console.WriteLine();
    Console.WriteLine("A catch block in zerocore or lib/ never runs in zero mode. Test for the");
    Console.WriteLine("failure before it happens instead (a Try method, a check), put .NET-only");
    Console.WriteLine("code in #if ZERO_DOTNET, or list the method in");
    Console.WriteLine("scripts/dead-catches/allowed.txt with the reason it is harmless.");
}
else
{
    Console.WriteLine($"no catch blocks outside allowed.txt ({found.Count} allowed)");
}
return problems == 0 ? 0 : 1;

static string TypeName(MetadataReader reader, TypeDefinitionHandle h)
{
    TypeDefinition type = reader.GetTypeDefinition(h);
    string name = reader.GetString(type.Name);
    TypeDefinitionHandle outer = type.GetDeclaringType();
    if (!outer.IsNil)
        return TypeName(reader, outer) + "+" + name;
    string ns = reader.GetString(type.Namespace);
    return ns.Length == 0 ? name : ns + "." + name;
}
