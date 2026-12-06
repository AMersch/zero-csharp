// Reports catch blocks (and exception filters) in zerocore and lib/ as they
// are compiled for zero mode. A throw there never reaches a catch block: it
// jumps back to the innermost Catch.Run or ends the program (zerocore/README.md,
// "Catching exceptions"). So a catch block in code built for zero mode is code
// that silently never runs, usually ported from .NET, where it does: the
// program then answers differently from .NET. Code only .NET builds belongs
// in #if ZERO_DOTNET, which this doesn't see.
//
// Usage: <allowed.txt> <assembly.dll> ...
// allowed.txt: "Type::Method(parameter types) # why" per line. Fails on a
// catch block not listed, on a line that no longer matches one, and on a
// line given twice. A method in several assemblies (zerocore's builds for
// each target) is reported once.

using System.Collections.Immutable;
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
    if (!allowed.TryAdd(line[..hash].Trim(), line[(hash + 3)..].Trim()))
    {
        Console.Error.WriteLine($"{args[0]}: given twice: {line[..hash].Trim()}");
        return 2;
    }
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
        TypeDefinitionHandle declaring = method.GetDeclaringType();
        string type = Meta.TypeName(reader, declaring);
        // The C# compiler wraps an async method's (or async iterator's) whole
        // body, MoveNext of its [CompilerGenerated] IAsyncStateMachine, in one catch (Exception)
        // that hands the exception to SetException. Zero mode reports those
        // throws through Catch.RunStep instead: that outermost catch is
        // expected. A catch written in the method is still reported, and so
        // is any catch in an iterator's MoveNext (the compiler adds none).
        int skip = -1;
        if (reader.GetString(method.Name) == "MoveNext" && IsAsyncStateMachine(reader, declaring)
            && HasAttribute(reader, reader.GetTypeDefinition(declaring).GetCustomAttributes(),
                "System.Runtime.CompilerServices.CompilerGeneratedAttribute"))
        {
            int longest = -1;
            for (int i = 0; i < body.ExceptionRegions.Length; i++)
            {
                ExceptionRegion r = body.ExceptionRegions[i];
                if (r.Kind == ExceptionRegionKind.Catch && r.TryLength > longest
                    && HandleName(reader, r.CatchType) == "System.Exception")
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
                MethodSignature<string> signature = method.DecodeSignature(Names.Instance, null);
                int arity = method.GetGenericParameters().Count;
                found.Add(type + "::" + reader.GetString(method.Name) + (arity > 0 ? "`" + arity : "")
                    + "(" + string.Join(", ", signature.ParameterTypes) + ")");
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

static bool IsAsyncStateMachine(MetadataReader reader, TypeDefinitionHandle h)
{
    foreach (InterfaceImplementationHandle i in reader.GetTypeDefinition(h).GetInterfaceImplementations())
    {
        if (HandleName(reader, reader.GetInterfaceImplementation(i).Interface)
            == "System.Runtime.CompilerServices.IAsyncStateMachine")
            return true;
    }
    return false;
}

static bool HasAttribute(MetadataReader reader, CustomAttributeHandleCollection attributes, string name)
{
    foreach (CustomAttributeHandle a in attributes)
    {
        EntityHandle constructor = reader.GetCustomAttribute(a).Constructor;
        EntityHandle type = constructor.Kind switch
        {
            HandleKind.MethodDefinition => reader.GetMethodDefinition((MethodDefinitionHandle)constructor).GetDeclaringType(),
            HandleKind.MemberReference => reader.GetMemberReference((MemberReferenceHandle)constructor).Parent,
            _ => default,
        };
        if (!type.IsNil && HandleName(reader, type) == name)
            return true;
    }
    return false;
}

static string HandleName(MetadataReader reader, EntityHandle h) => h.Kind switch
{
    HandleKind.TypeDefinition => Meta.TypeName(reader, (TypeDefinitionHandle)h),
    HandleKind.TypeReference => Meta.RefName(reader, (TypeReferenceHandle)h),
    _ => "",
};

static class Meta
{
    public static string RefName(MetadataReader reader, TypeReferenceHandle h)
    {
        TypeReference type = reader.GetTypeReference(h);
        string name = reader.GetString(type.Name);
        if (type.ResolutionScope.Kind == HandleKind.TypeReference)
            return RefName(reader, (TypeReferenceHandle)type.ResolutionScope) + "+" + name;
        string ns = reader.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    public static string TypeName(MetadataReader reader, TypeDefinitionHandle h)
    {
        TypeDefinition type = reader.GetTypeDefinition(h);
        string name = reader.GetString(type.Name);
        TypeDefinitionHandle outer = type.GetDeclaringType();
        if (!outer.IsNil)
            return TypeName(reader, outer) + "+" + name;
        string ns = reader.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }
}

// Parameter types by full name (generic arity kept), for telling overloads
// apart: unique and readable, not C# syntax.
sealed class Names : ISignatureTypeProvider<string, object>
{
    public static readonly Names Instance = new Names();
    public string GetPrimitiveType(PrimitiveTypeCode code) => code.ToString();
    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle h, byte kind) => Meta.TypeName(reader, h);
    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle h, byte kind) => Meta.RefName(reader, h);
    public string GetTypeFromSpecification(MetadataReader reader, object context, TypeSpecificationHandle h, byte kind)
        => reader.GetTypeSpecification(h).DecodeSignature(this, context);
    public string GetSZArrayType(string element) => element + "[]";
    public string GetArrayType(string element, ArrayShape shape) => element + "[" + new string(',', shape.Rank - 1) + "]";
    public string GetByReferenceType(string element) => "ref " + element;
    public string GetPointerType(string element) => element + "*";
    public string GetPinnedType(string element) => element;
    public string GetGenericInstantiation(string generic, ImmutableArray<string> arguments) => generic + "<" + string.Join(",", arguments) + ">";
    public string GetGenericTypeParameter(object context, int index) => "!" + index;
    public string GetGenericMethodParameter(object context, int index) => "!!" + index;
    public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
    public string GetModifiedType(string modifier, string unmodified, bool isRequired) => unmodified;
}
