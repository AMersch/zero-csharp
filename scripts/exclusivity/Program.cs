// Finds code in zerocore and lib/ that keeps a view of a collection's
// storage while it runs code of the caller's.
//
// Why: a List, an ArenaList or an ArenaQueue hands out its own storage as a
// span (CollectionsMarshal.AsSpan, ArenaList.AsSpan, ISeqSource.TryGetSpan).
// Code of the caller's, a lambda, a comparer or a key selector, may add to
// that collection meanwhile: it grows into new storage and, for a List,
// frees the old one, so the span then reads memory that is stale or gone.
// The first version of PR #436 did exactly that, and only review caught it.
//
// A member that hands out such a view is marked [StorageView]. The check
// follows each view through the method's IL and reports it when it is:
//
//   read after a call that may run caller code     the #436 bug
//   passed into a call that may run caller code    the callee holds it across
//   kept in a field, an object or a static         out of this check's sight
//   returned (or set through out) by an unmarked   its callers wouldn't know
//   member
//
// A call may run caller code if it invokes a delegate, calls through a
// function pointer, calls a member of a generic type parameter (a key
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

// A method by module and handle.
readonly record struct MethodRef(Module Module, MethodDefinitionHandle Handle);

// What a call site calls: the definitions it may reach (an overload set when
// only the name and parameter count are known), its signature, and its name
// for reports.
sealed class Callee
{
    public string Name;
    public List<MethodRef> Targets = new();
    public bool HasThis;
    public int ParameterCount;
    public bool ReturnsValue;
    public bool ReturnsSpan;
    public bool[] SpanByRef = Array.Empty<bool>(); // per parameter: a ref/out span
    public bool DeclaredOnSpan;                    // a member of Span<T> or ReadOnlySpan<T>
}

sealed class World
{
    public readonly List<Module> Modules;
    readonly Dictionary<string, (Module Module, TypeDefinitionHandle Handle)> _types = new(StringComparer.Ordinal);
    public readonly Dictionary<MethodRef, string> RunsCallerCode = new(); // why, for those that do

    public World(List<Module> modules)
    {
        Modules = modules;
        foreach (Module m in modules)
        {
            m.World = this;
            foreach (TypeDefinitionHandle h in m.Reader.TypeDefinitions)
                _types.TryAdd(m.FullName(h), (m, h));
        }
    }

    public (Module Module, TypeDefinitionHandle Handle)? Type(string name)
        => _types.TryGetValue(name, out var t) ? t : null;

    // Whether a method runs caller code, directly or through what it calls:
    // a fixed point over every method's call sites.
    public void ComputeSummaries()
    {
        var calls = new Dictionary<MethodRef, List<(Callee Callee, string Direct)>>();
        foreach (Module m in Modules)
            foreach (MethodDefinitionHandle h in m.Reader.MethodDefinitions)
                calls[new MethodRef(m, h)] = m.CallSites(h);

        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (var (method, sites) in calls)
            {
                if (RunsCallerCode.ContainsKey(method))
                    continue;
                foreach (var (callee, direct) in sites)
                {
                    string why = direct;
                    if (why is null)
                        foreach (MethodRef target in callee.Targets)
                            if (RunsCallerCode.ContainsKey(target))
                            {
                                why = callee.Name;
                                break;
                            }
                    if (why is not null)
                    {
                        RunsCallerCode[method] = why;
                        changed = true;
                        break;
                    }
                }
            }
        }
    }

    // The calls from method to code of the caller's, for EXCLUSIVITY_WHY.
    public List<string> Chain(MethodRef method)
    {
        var chain = new List<string>();
        var seen = new HashSet<MethodRef>();
        while (seen.Add(method))
        {
            chain.Add(method.Module.MethodName(method.Handle) + "  [" + RunsCallerCode[method] + "]");
            MethodRef? next = null;
            foreach (var (callee, direct) in method.Module.CallSites(method.Handle))
            {
                if (direct is not null)
                    return chain;
                foreach (MethodRef target in callee.Targets)
                    if (RunsCallerCode.ContainsKey(target) && !seen.Contains(target))
                    {
                        next = target;
                        break;
                    }
                if (next is not null)
                    break;
            }
            if (next is null)
                break;
            method = next.Value;
        }
        return chain;
    }

    // Whether this call may run caller code, and if so a name for it.
    public string RunsCaller(Callee callee, string direct)
    {
        if (direct is not null)
            return direct;
        foreach (MethodRef target in callee.Targets)
            if (RunsCallerCode.ContainsKey(target))
                return callee.Name;
        return null;
    }
}

sealed partial class Module
{
    public readonly MetadataReader Reader;
    readonly PEReader _pe;
    public World World;
    readonly Dictionary<MethodDefinitionHandle, Instruction[]> _bodies = new();

    public Module(string path)
    {
        _pe = new PEReader(File.OpenRead(path));
        Reader = _pe.GetMetadataReader();
    }

    public string FullName(TypeDefinitionHandle handle)
    {
        TypeDefinition t = Reader.GetTypeDefinition(handle);
        string name = Reader.GetString(t.Name);
        if (t.IsNested)
            return FullName(t.GetDeclaringType()) + "/" + name;
        string ns = Reader.GetString(t.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    string TypeRefName(TypeReferenceHandle handle)
    {
        TypeReference t = Reader.GetTypeReference(handle);
        string name = Reader.GetString(t.Name);
        if (t.ResolutionScope.Kind == HandleKind.TypeReference)
            return TypeRefName((TypeReferenceHandle)t.ResolutionScope) + "/" + name;
        string ns = Reader.GetString(t.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    // A type handle's name; for a generic instance, its generic type's.
    public string TypeName(EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.TypeDefinition:
                return FullName((TypeDefinitionHandle)handle);
            case HandleKind.TypeReference:
                return TypeRefName((TypeReferenceHandle)handle);
            case HandleKind.TypeSpecification:
                BlobReader blob = Reader.GetBlobReader(Reader.GetTypeSpecification((TypeSpecificationHandle)handle).Signature);
                if (blob.ReadSignatureTypeCode() == SignatureTypeCode.GenericTypeInstance)
                {
                    blob.ReadSignatureTypeCode();
                    return TypeName(blob.ReadTypeHandle());
                }
                return "?";
            default:
                return "?";
        }
    }

    // Whether a type token names a generic parameter (!0 or !!0).
    public bool IsGenericParameter(int token)
    {
        EntityHandle handle = MetadataTokens.EntityHandle(token);
        if (handle.Kind != HandleKind.TypeSpecification)
            return false;
        BlobReader blob = Reader.GetBlobReader(Reader.GetTypeSpecification((TypeSpecificationHandle)handle).Signature);
        var code = blob.ReadSignatureTypeCode();
        return code is SignatureTypeCode.GenericTypeParameter or SignatureTypeCode.GenericMethodParameter;
    }

    public Instruction[] Body(MethodDefinitionHandle handle)
    {
        if (_bodies.TryGetValue(handle, out var body))
            return body;
        MethodDefinition method = Reader.GetMethodDefinition(handle);
        body = method.RelativeVirtualAddress == 0
            ? null
            : Instruction.Decode(_pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes());
        _bodies[handle] = body;
        return body;
    }

    public MethodBodyBlock BodyBlock(MethodDefinitionHandle handle)
    {
        MethodDefinition method = Reader.GetMethodDefinition(handle);
        return _pe.GetMethodBody(method.RelativeVirtualAddress);
    }

    public string MethodName(MethodDefinitionHandle handle)
    {
        MethodDefinition method = Reader.GetMethodDefinition(handle);
        return FullName(method.GetDeclaringType()) + "::" + Reader.GetString(method.Name);
    }

    public bool HasAttribute(MethodDefinitionHandle handle, string name)
    {
        foreach (CustomAttributeHandle ah in Reader.GetMethodDefinition(handle).GetCustomAttributes())
        {
            CustomAttribute a = Reader.GetCustomAttribute(ah);
            EntityHandle type = a.Constructor.Kind switch
            {
                HandleKind.MethodDefinition => Reader.GetMethodDefinition((MethodDefinitionHandle)a.Constructor).GetDeclaringType(),
                HandleKind.MemberReference => Reader.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent,
                _ => default,
            };
            if (!type.IsNil && TypeName(type).EndsWith(name, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    // Each call site of a method, with the reason it runs caller code
    // directly (null if only its callees may).
    public List<(Callee Callee, string Direct)> CallSites(MethodDefinitionHandle handle)
    {
        var sites = new List<(Callee, string)>();
        Instruction[] il = Body(handle);
        if (il is null)
            return sites;
        for (int n = 0; n < il.Length; n++)
        {
            Instruction i = il[n];
            if (i.Op == 0x29) // calli
            {
                sites.Add((new Callee { Name = "a function pointer" }, "a function pointer"));
                continue;
            }
            if (i.Op is not (0x28 or 0x6F or 0x73)) // call, callvirt, newobj
                continue;
            // Making the exception a throw throws: that path doesn't return.
            if (n + 1 < il.Length && il[n + 1].Op == 0x7A)
                continue;
            int constrained = n > 0 && il[n - 1].Op == 0xFE16 ? il[n - 1].Token : 0;
            Callee callee = ResolveCallee(i.Token);
            if (callee.Targets.Count > 0 && callee.Targets.All(t => t.Module.NeverReturns(t.Handle)))
                continue;
            sites.Add((callee, DirectReason(i.Op, callee, constrained)));
        }
        return sites;
    }

    // Why this call runs caller code by itself, or null.
    public string DirectReason(int op, Callee callee, int constrainedToken)
    {
        if (constrainedToken != 0 && IsGenericParameter(constrainedToken))
            return callee.Name + " on a type parameter";
        foreach (MethodRef target in callee.Targets)
        {
            MetadataReader r = target.Module.Reader;
            MethodDefinition method = r.GetMethodDefinition(target.Handle);
            TypeDefinition type = r.GetTypeDefinition(method.GetDeclaringType());
            if ((type.Attributes & TypeAttributes.Interface) != 0)
                return callee.Name + ", an interface member";
            if (r.GetString(method.Name) == "Invoke" && !type.BaseType.IsNil
                && target.Module.TypeName(type.BaseType) == "System.MulticastDelegate")
                return callee.Name + ", a delegate";
            bool overridable = (method.Attributes & MethodAttributes.Virtual) != 0
                && (method.Attributes & MethodAttributes.Final) == 0
                && (type.Attributes & TypeAttributes.Sealed) == 0;
            if (op == 0x6F && overridable)
                return callee.Name + ", overridable";
        }
        return null;
    }

    // The definitions a call token may reach, and its signature.
    public Callee ResolveCallee(int token)
    {
        EntityHandle handle = MetadataTokens.EntityHandle(token);
        if (handle.Kind == HandleKind.MethodSpecification)
            handle = Reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method;

        var callee = new Callee();
        string typeName, name;
        BlobHandle signature;
        if (handle.Kind == HandleKind.MethodDefinition)
        {
            var mh = (MethodDefinitionHandle)handle;
            MethodDefinition method = Reader.GetMethodDefinition(mh);
            typeName = FullName(method.GetDeclaringType());
            name = Reader.GetString(method.Name);
            signature = method.Signature;
            callee.Targets.Add(new MethodRef(this, mh));
        }
        else if (handle.Kind == HandleKind.MemberReference)
        {
            MemberReference member = Reader.GetMemberReference((MemberReferenceHandle)handle);
            typeName = TypeName(member.Parent);
            name = Reader.GetString(member.Name);
            signature = member.Signature;
        }
        else
        {
            callee.Name = "?";
            return callee;
        }
        callee.Name = Short(typeName) + "::" + name;
        callee.DeclaredOnSpan = typeName is "System.Span`1" or "System.ReadOnlySpan`1";
        ReadSignature(this, signature, callee);

        if (callee.Targets.Count == 0 && World.Type(typeName) is var (m, th))
        {
            // By name and parameter count: every overload that matches.
            foreach (MethodDefinitionHandle mh in m.Reader.GetTypeDefinition(th).GetMethods())
            {
                MethodDefinition method = m.Reader.GetMethodDefinition(mh);
                if (m.Reader.GetString(method.Name) != name)
                    continue;
                if (m.SignatureText(method.Signature) == SignatureText(signature))
                    callee.Targets.Add(new MethodRef(m, mh));
            }
        }
        return callee;
    }

    // A signature as text, with types by name, to match a member reference
    // with its definition in another module.
    public string SignatureText(BlobHandle handle)
    {
        BlobReader blob = Reader.GetBlobReader(handle);
        SignatureHeader header = blob.ReadSignatureHeader();
        var text = new System.Text.StringBuilder();
        text.Append(header.IsInstance ? "instance " : "static ");
        if (header.IsGeneric)
            text.Append('<').Append(blob.ReadCompressedInteger()).Append('>');
        int count = blob.ReadCompressedInteger();
        TypeText(ref blob, text);
        text.Append('(');
        for (int p = 0; p < count; p++)
        {
            if (p > 0)
                text.Append(',');
            TypeText(ref blob, text);
        }
        return text.Append(')').ToString();
    }

    void TypeText(ref BlobReader blob, System.Text.StringBuilder text)
    {
        var code = blob.ReadSignatureTypeCode();
        switch (code)
        {
            case SignatureTypeCode.RequiredModifier:
            case SignatureTypeCode.OptionalModifier:
                blob.ReadTypeHandle();
                TypeText(ref blob, text);
                return;
            case SignatureTypeCode.ByReference:
                text.Append('&');
                TypeText(ref blob, text);
                return;
            case SignatureTypeCode.Pinned:
            case SignatureTypeCode.Sentinel:
                TypeText(ref blob, text);
                return;
            case SignatureTypeCode.GenericTypeInstance:
            {
                blob.ReadSignatureTypeCode();
                text.Append(TypeName(blob.ReadTypeHandle())).Append('<');
                int args = blob.ReadCompressedInteger();
                for (int a = 0; a < args; a++)
                {
                    if (a > 0)
                        text.Append(',');
                    TypeText(ref blob, text);
                }
                text.Append('>');
                return;
            }
            case SignatureTypeCode.TypeHandle:
                text.Append(TypeName(blob.ReadTypeHandle()));
                return;
            case SignatureTypeCode.GenericTypeParameter:
                text.Append('!').Append(blob.ReadCompressedInteger());
                return;
            case SignatureTypeCode.GenericMethodParameter:
                text.Append("!!").Append(blob.ReadCompressedInteger());
                return;
            case SignatureTypeCode.SZArray:
                TypeText(ref blob, text);
                text.Append("[]");
                return;
            case SignatureTypeCode.Pointer:
                TypeText(ref blob, text);
                text.Append('*');
                return;
            case SignatureTypeCode.Array:
            {
                TypeText(ref blob, text);
                int rank = blob.ReadCompressedInteger();
                int sizes = blob.ReadCompressedInteger();
                for (int k = 0; k < sizes; k++)
                    blob.ReadCompressedInteger();
                int bounds = blob.ReadCompressedInteger();
                for (int b = 0; b < bounds; b++)
                    blob.ReadCompressedSignedInteger();
                text.Append('[').Append(rank).Append(']');
                return;
            }
            case SignatureTypeCode.FunctionPointer:
            {
                SignatureHeader header = blob.ReadSignatureHeader();
                if (header.IsGeneric)
                    blob.ReadCompressedInteger();
                int count = blob.ReadCompressedInteger();
                text.Append("method ");
                TypeText(ref blob, text);
                text.Append('(');
                for (int p = 0; p < count; p++)
                {
                    if (p > 0)
                        text.Append(',');
                    TypeText(ref blob, text);
                }
                text.Append(')');
                return;
            }
            default:
                text.Append(code);
                return;
        }
    }

    // Whether a method never returns: [DoesNotReturn], or no ret in its
    // body. Caller code it runs can't reach a view its caller still reads.
    public bool NeverReturns(MethodDefinitionHandle handle)
    {
        if (HasAttribute(handle, "DoesNotReturnAttribute"))
            return true;
        Instruction[] il = Body(handle);
        return il is not null && il.Length > 0 && !il.Any(i => i.Op == 0x2A);
    }

    static string Short(string typeName)
    {
        int dot = typeName.LastIndexOf('.', typeName.IndexOf('/') is var slash and >= 0 ? slash : typeName.Length - 1);
        return dot >= 0 ? typeName[(dot + 1)..] : typeName;
    }

    static void ReadSignature(Module m, BlobHandle handle, Callee callee)
    {
        BlobReader blob = m.Reader.GetBlobReader(handle);
        SignatureHeader header = blob.ReadSignatureHeader();
        callee.HasThis = header.IsInstance;
        if (header.IsGeneric)
            blob.ReadCompressedInteger();
        int count = blob.ReadCompressedInteger();
        callee.ParameterCount = count;
        var ret = ReadType(m, ref blob);
        callee.ReturnsValue = !ret.Void;
        callee.ReturnsSpan = ret.Span && !ret.ByRef;
        callee.SpanByRef = new bool[count];
        for (int p = 0; p < count; p++)
        {
            var t = ReadType(m, ref blob);
            callee.SpanByRef[p] = t.Span && t.ByRef;
        }
    }

    // Reads one type of a signature: whether it is Span<T> or
    // ReadOnlySpan<T>, behind a ref or not, or void.
    static (bool Span, bool ByRef, bool Void) ReadType(Module m, ref BlobReader blob)
    {
        bool byRef = false;
        while (true)
        {
            var code = blob.ReadSignatureTypeCode();
            switch (code)
            {
                case SignatureTypeCode.RequiredModifier:
                case SignatureTypeCode.OptionalModifier:
                    blob.ReadTypeHandle();
                    continue;
                case SignatureTypeCode.ByReference:
                    byRef = true;
                    continue;
                case SignatureTypeCode.Pinned:
                case SignatureTypeCode.Sentinel:
                    continue;
                case SignatureTypeCode.Void:
                    return (false, byRef, true);
                case SignatureTypeCode.GenericTypeInstance:
                {
                    blob.ReadSignatureTypeCode();
                    string name = m.TypeName(blob.ReadTypeHandle());
                    int args = blob.ReadCompressedInteger();
                    for (int a = 0; a < args; a++)
                        ReadType(m, ref blob);
                    return (name is "System.Span`1" or "System.ReadOnlySpan`1", byRef, false);
                }
                case SignatureTypeCode.TypeHandle:
                    blob.ReadTypeHandle();
                    return (false, byRef, false);
                case SignatureTypeCode.GenericTypeParameter:
                case SignatureTypeCode.GenericMethodParameter:
                    blob.ReadCompressedInteger();
                    return (false, byRef, false);
                case SignatureTypeCode.SZArray:
                case SignatureTypeCode.Pointer:
                    ReadType(m, ref blob);
                    return (false, byRef, false);
                case SignatureTypeCode.Array:
                {
                    ReadType(m, ref blob);
                    blob.ReadCompressedInteger(); // rank
                    int sizes = blob.ReadCompressedInteger();
                    for (int s = 0; s < sizes; s++)
                        blob.ReadCompressedInteger();
                    int bounds = blob.ReadCompressedInteger();
                    for (int b = 0; b < bounds; b++)
                        blob.ReadCompressedSignedInteger();
                    return (false, byRef, false);
                }
                case SignatureTypeCode.FunctionPointer:
                {
                    SignatureHeader header = blob.ReadSignatureHeader();
                    if (header.IsGeneric)
                        blob.ReadCompressedInteger();
                    int count = blob.ReadCompressedInteger();
                    ReadType(m, ref blob);
                    for (int p = 0; p < count; p++)
                        ReadType(m, ref blob);
                    return (false, byRef, false);
                }
                default:
                    return (false, byRef, false); // a primitive, object, string, TypedReference
            }
        }
    }
}

// Op, its operand (a token, a local's or an argument's number, a branch's
// target) and where it is.
readonly record struct Instruction(int Op, int Operand, int Offset, int Next, int[] Targets)
{
    public int Token => Operand;

    public static Instruction[] Decode(byte[] code)
    {
        var list = new List<Instruction>();
        int p = 0;
        while (p < code.Length)
        {
            int start = p;
            int op = code[p++];
            if (op == 0xFE)
                op = 0xFE00 | code[p++];
            int size = OperandSize(op);
            long operand = size switch
            {
                8 => 0,
                4 => BitConverter.ToInt32(code, p),
                2 => BitConverter.ToUInt16(code, p),
                1 => op is (>= 0x2B and <= 0x37) or 0xDE ? (sbyte)code[p] : code[p],
                _ => 0,
            };
            int[] targets = null;
            if (op == 0x45) // switch: a count, then that many targets
            {
                int count = BitConverter.ToInt32(code, p);
                size = 4 + 4 * count;
                targets = new int[count];
                for (int t = 0; t < count; t++)
                    targets[t] = p + size + BitConverter.ToInt32(code, p + 4 + 4 * t);
            }
            int next = p + size;
            if (op is (>= 0x2B and <= 0x44) or 0xDD or 0xDE) // branches and leave: the target
                operand = next + operand;
            list.Add(new Instruction(op, (int)operand, start, next, targets));
            p = next;
        }
        return list.ToArray();
    }

    static int OperandSize(int op) => op switch
    {
        >= 0x0E and <= 0x13 => 1,             // ldarg.s ... stloc.s
        0x1F => 1, 0x20 => 4, 0x21 => 8, 0x22 => 4, 0x23 => 8,
        0x27 or 0x28 or 0x29 => 4,             // jmp, call, calli
        >= 0x2B and <= 0x37 => 1,             // short branches
        >= 0x38 and <= 0x44 => 4,             // branches
        0x45 => 0,                             // switch (handled above)
        >= 0x6F and <= 0x75 => 4,             // callvirt ... isinst
        0x79 => 4,                             // unbox
        >= 0x7B and <= 0x81 => 4,             // fields, stobj
        0x8C or 0x8D or 0x8F => 4,             // box, newarr, ldelema
        0xA3 or 0xA4 or 0xA5 => 4,             // ldelem, stelem, unbox.any
        0xC2 or 0xC6 or 0xD0 => 4,             // refanyval, mkrefany, ldtoken
        0xDD => 4, 0xDE => 1,                  // leave, leave.s
        0xFE06 or 0xFE07 => 4,                 // ldftn, ldvirtftn
        >= 0xFE09 and <= 0xFE0E => 2,         // ldarg ... stloc
        0xFE12 or 0xFE19 => 1,                 // unaligned., no.
        0xFE15 or 0xFE16 or 0xFE1C => 4,       // initobj, constrained., sizeof
        _ => 0,
    };
}
