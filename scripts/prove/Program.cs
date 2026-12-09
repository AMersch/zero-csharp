// Proves properties of zerocore's integer code with Z3, for every input.
//
// Why: the fuzz harnesses (scripts/*-check, *-fuzz) compare zerocore with
// .NET on a sample of inputs. Bit tricks, overflow guards and fast paths fail
// on one input in billions, and the software fallbacks the C64, DOS and
// WebAssembly run are the paths the host, with its popcnt and lzcnt, never
// takes. Z3 answers "is there any input where this is false?" over all 2^32
// or 2^64 of them, and names the input when there is.
//
// A spec is a static method marked [Prove] that returns bool, in
// specs/Specs.cs. The check reads its IL and the IL of everything it calls
// (zerocore's own methods, inlined), runs it on symbolic arguments and asks
// Z3 for arguments that make it:
//
//   return false                  the property itself
//   fail a Debug.Assert           in the spec or in anything it calls
//   throw or call FailFast        a path the spec's inputs shouldn't reach
//   divide by zero or overflow    div/rem with 0, MinValue / -1
//   shift by the width or more    IL leaves the result unspecified
//
// Prove.Assume(c) in a spec limits its inputs (a precondition). A method
// marked [ProveFails] instead must fail: those keep the check honest.
// X.IsSupported of hardware intrinsics is false: the proof covers the
// software path, the one the 8-, 16- and 32-bit targets run. Each spec is
// proved twice, with 32- and 64-bit native ints.
//
// Loops unroll, up to Limit visits of each instruction in the whole spec
// (nested loops count together): a loop with a constant bound within that
// runs exactly; one that runs on past it is reported unless Z3 proves it
// can't.
//
// What it doesn't do: floats, structs, arrays, spans, fields, instance
// methods, generics. A spec that reaches one is reported as skipped, with
// what stopped it.
//
// Usage: dotnet Prove.dll <z3> <assembly.dll> ...   (the last one holds the
// specs). Exit code 1 if a spec fails or is skipped.

using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: <z3> <assembly.dll> ... <specs.dll>");
    return 2;
}

string z3 = args[0];
var modules = args.Skip(1).Select(p => new Module(p)).ToList();
var world = new World(modules);
Module specs = modules[^1];
string only = Environment.GetEnvironmentVariable("PROVE_ONLY");

int failures = 0, ran = 0;
foreach (MethodDefinitionHandle h in specs.R.MethodDefinitions)
{
    bool mustFail = specs.HasAttribute(h, "ProveFailsAttribute");
    if (!mustFail && !specs.HasAttribute(h, "ProveAttribute"))
        continue;
    string name = specs.R.GetString(specs.R.GetMethodDefinition(h).Name);
    if (only is { Length: > 0 } && name != only)
        continue;
    ran++;
    foreach (int width in (Environment.GetEnvironmentVariable("PROVE_WIDTHS") ?? "32,64").Split(',').Select(int.Parse))
    {
        var sw = Stopwatch.StartNew();
        string result;
        var proof = new Proof(world, width);
        try
        {
            proof.RunSpec(specs, h);
            result = proof.Check(z3);
        }
        catch (Unsupported e)
        {
            result = "skipped: " + e.Message;
        }
        // A [ProveFails] spec checks the check: Z3 must find its counterexample
        // (a timeout or a z3 that didn't run doesn't count).
        bool ok = mustFail ? proof.Refuted : result == "proved";
        if (mustFail)
            result = ok ? "fails, as it must: " + result : "should fail but " + result;
        if (!ok)
            failures++;
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name} (nint {width}): {result} [{sw.ElapsedMilliseconds} ms]");
    }
}
// A misspelled or renamed spec must not pass by checking nothing.
if (ran == 0)
{
    Console.WriteLine($"FAIL no spec{(only is { Length: > 0 } ? " named " + only : "")}");
    return 1;
}
return failures == 0 ? 0 : 1;

sealed class Unsupported(string message) : Exception(message);

// ---------------------------------------------------------------- metadata

sealed class Module
{
    public readonly MetadataReader R;
    public readonly PEReader Pe;
    public readonly string Name;

    public Module(string path)
    {
        Pe = new PEReader(File.OpenRead(path));
        R = Pe.GetMetadataReader();
        Name = Path.GetFileNameWithoutExtension(path);
    }

    public string TypeName(EntityHandle h) => h.Kind switch
    {
        HandleKind.TypeDefinition => DefName((TypeDefinitionHandle)h),
        HandleKind.TypeReference => RefName((TypeReferenceHandle)h),
        HandleKind.TypeSpecification => "spec",
        _ => "?",
    };

    string DefName(TypeDefinitionHandle h)
    {
        var t = R.GetTypeDefinition(h);
        string n = R.GetString(t.Name);
        if (t.GetDeclaringType() is { IsNil: false } d)
            return DefName(d) + "/" + n;
        string ns = R.GetString(t.Namespace);
        return ns.Length == 0 ? n : ns + "." + n;
    }

    string RefName(TypeReferenceHandle h)
    {
        var t = R.GetTypeReference(h);
        string n = R.GetString(t.Name);
        if (t.ResolutionScope.Kind == HandleKind.TypeReference)
            return RefName((TypeReferenceHandle)t.ResolutionScope) + "/" + n;
        string ns = R.GetString(t.Namespace);
        return ns.Length == 0 ? n : ns + "." + n;
    }

    public bool HasAttribute(MethodDefinitionHandle h, string attributeName)
    {
        foreach (var ca in R.GetMethodDefinition(h).GetCustomAttributes())
        {
            var a = R.GetCustomAttribute(ca);
            EntityHandle type = a.Constructor.Kind == HandleKind.MemberReference
                ? R.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent
                : R.GetMethodDefinition((MethodDefinitionHandle)a.Constructor).GetDeclaringType();
            string n = TypeName(type);
            if (n == attributeName || n.EndsWith("." + attributeName, StringComparison.Ordinal) || n.EndsWith("/" + attributeName, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}

// Types as text, the same for a definition and a reference to it.
sealed class TypeText(Module m) : ISignatureTypeProvider<string, object>
{
    public string GetPrimitiveType(PrimitiveTypeCode c) => c.ToString();
    public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => m.TypeName(h);
    public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) => m.TypeName(h);
    public string GetTypeFromSpecification(MetadataReader r, object c, TypeSpecificationHandle h, byte k)
        => r.GetTypeSpecification(h).DecodeSignature(this, c);
    public string GetSZArrayType(string e) => e + "[]";
    public string GetArrayType(string e, ArrayShape s) => e + "[" + new string(',', s.Rank - 1) + "]";
    public string GetPointerType(string e) => e + "*";
    public string GetByReferenceType(string e) => e + "&";
    public string GetPinnedType(string e) => e;
    public string GetGenericInstantiation(string g, ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">";
    public string GetGenericTypeParameter(object c, int i) => "!" + i;
    public string GetGenericMethodParameter(object c, int i) => "!!" + i;
    public string GetModifiedType(string mod, string t, bool req) => t;
    public string GetFunctionPointerType(MethodSignature<string> s) => "fnptr";
}

sealed record MethodRef(Module M, MethodDefinitionHandle H, string Key);

sealed class World
{
    readonly Dictionary<string, MethodRef> _byKey = new();
    // Keys more than one assembly defines: a reference to one can't be told
    // apart by name, so it isn't followed.
    readonly HashSet<string> _ambiguous = new();
    public readonly List<Module> Modules;

    public World(List<Module> modules)
    {
        Modules = modules;
        foreach (Module m in modules)
            foreach (var h in m.R.MethodDefinitions)
            {
                var md = m.R.GetMethodDefinition(h);
                var sig = md.DecodeSignature(new TypeText(m), null);
                string key = Key(m.TypeName(md.GetDeclaringType()), m.R.GetString(md.Name), sig);
                if (!_byKey.TryAdd(key, new MethodRef(m, h, key)))
                    _ambiguous.Add(key);
            }
    }

    public static string Key(string type, string name, MethodSignature<string> sig)
        => $"{type}::{name}({string.Join(",", sig.ParameterTypes)}){sig.ReturnType}"
           + (sig.GenericParameterCount > 0 ? "`" + sig.GenericParameterCount : "");

    // The callee of a call token, and its key (for the ones handled by name).
    public (MethodRef Def, string Key) Resolve(Module m, EntityHandle token)
    {
        string key;
        if (token.Kind == HandleKind.MethodDefinition)
        {
            // A method of this assembly: that one, whatever others define.
            var h = (MethodDefinitionHandle)token;
            var md = m.R.GetMethodDefinition(h);
            key = Key(m.TypeName(md.GetDeclaringType()), m.R.GetString(md.Name), md.DecodeSignature(new TypeText(m), null));
            return (new MethodRef(m, h, key), key);
        }
        if (token.Kind == HandleKind.MemberReference)
        {
            var mr = m.R.GetMemberReference((MemberReferenceHandle)token);
            key = Key(m.TypeName(mr.Parent), m.R.GetString(mr.Name), mr.DecodeMethodSignature(new TypeText(m), null));
        }
        else
            throw new Unsupported("a call to a generic method instance");
        if (_ambiguous.Contains(key))
            throw new Unsupported("a call to " + key + ", which more than one assembly defines");
        return (_byKey.GetValueOrDefault(key), key);
    }
}

// ---------------------------------------------------------------- terms

// A bit-vector value of Width bits (32, 64 or the native width), as SMT-LIB
// text, with its value when it is a constant. Bool is set for the 0/1 that a
// comparison pushes, so a branch on it tests the comparison itself.
sealed record Val(string Smt, int Width, ulong? K, Cond Bool = null)
{
    public override string ToString() => Smt;
}

sealed record Cond(string Smt, bool? K)
{
    public static readonly Cond True = new("true", true);
    public static readonly Cond False = new("false", false);
}

// How a local or an argument of this type is kept: its width on the IL stack
// and the bits it holds there.
sealed record Slot(int StackWidth, int Bits, bool Signed);

sealed class Smt
{
    public readonly StringBuilder Defs = new();
    int _next;

    public static ulong Mask(int w) => w >= 64 ? ulong.MaxValue : (1UL << w) - 1;
    public static long Sx(ulong k, int w) => w >= 64 ? (long)k : (long)(k << (64 - w)) >> (64 - w);

    // Constants are folded in a ulong, so only up to 64 bits; a wider one
    // (checked arithmetic works at twice the width) is left to Z3.
    public static Val Const(ulong k, int w) { k &= Mask(w); return new($"(_ bv{k} {w})", w, w <= 64 ? k : null); }

    public Val Name(string expr, int w)
    {
        string n = "t" + _next++;
        Defs.Append($"(define-fun {n} () (_ BitVec {w}) {expr})\n");
        return new(n, w, null);
    }

    public Cond Name(string expr)
    {
        string n = "c" + _next++;
        Defs.Append($"(define-fun {n} () Bool {expr})\n");
        return new(n, null);
    }

    public Val Fresh(string name, int w)
    {
        Defs.Append($"(declare-const {name} (_ BitVec {w}))\n");
        return new(name, w, null);
    }

    public Cond And(Cond a, Cond b)
        => a.K == false || b.K == false ? Cond.False : a.K == true ? b : b.K == true ? a : Name($"(and {a.Smt} {b.Smt})");

    public Cond Or(Cond a, Cond b)
        => a.K == true || b.K == true ? Cond.True : a.K == false ? b : b.K == false ? a : Name($"(or {a.Smt} {b.Smt})");

    public Cond Not(Cond a) => a.K is bool k ? (k ? Cond.False : Cond.True) : Name($"(not {a.Smt})");

    public Val Ite(Cond c, Val a, Val b)
    {
        if (c.K is bool k)
            return k ? a : b;
        if (a.Smt == b.Smt)
            return a;
        if (a.Width != b.Width)
            throw new Unsupported("values of different widths meet");
        return Name($"(ite {c.Smt} {a.Smt} {b.Smt})", a.Width);
    }

    public Cond NonZero(Val v)
        => v.Bool ?? (v.K is ulong k ? (k != 0 ? Cond.True : Cond.False) : Name($"(not (= {v.Smt} (_ bv0 {v.Width})))"));

    public Val FromCond(Cond c)
        => c.K is bool k ? Const(k ? 1UL : 0, 32) with { Bool = c } : Name($"(ite {c.Smt} (_ bv1 32) (_ bv0 32))", 32) with { Bool = c };

    public Val Resize(Val v, int w, bool signed)
    {
        if (v.Width == w)
            return v;
        if (v.K is ulong k && w <= 64)
            return Const(signed ? (ulong)Sx(k, v.Width) : k, w);
        if (w < v.Width)
            return Name($"((_ extract {w - 1} 0) {v.Smt})", w);
        return Name($"((_ {(signed ? "sign" : "zero")}_extend {w - v.Width}) {v.Smt})", w);
    }

    // Keep only `bits` of v (sign- or zero-extended back): conv.i1, conv.u2 ...
    public Val Narrow(Val v, int bits, bool signed, int stackWidth)
    {
        if (bits >= v.Width && v.Width == stackWidth)
            return v;
        if (bits >= v.Width)
            return Resize(v, stackWidth, signed);
        return Resize(Resize(v, bits, false), stackWidth, signed);
    }

    public Val Binary(string op, Val a, Val b)
    {
        int w = a.Width;
        if (a.K is ulong x && b.K is ulong y)
        {
            ulong? r = op switch
            {
                "bvadd" => x + y,
                "bvsub" => x - y,
                "bvmul" => x * y,
                "bvand" => x & y,
                "bvor" => x | y,
                "bvxor" => x ^ y,
                "bvudiv" when y != 0 => x / y,
                "bvurem" when y != 0 => x % y,
                "bvsdiv" when y != 0 && !(Sx(x, w) == Sx(1UL << (w - 1), w) && Sx(y, w) == -1) => (ulong)(Sx(x, w) / Sx(y, w)),
                "bvsrem" when y != 0 && !(Sx(x, w) == Sx(1UL << (w - 1), w) && Sx(y, w) == -1) => (ulong)(Sx(x, w) % Sx(y, w)),
                "bvshl" => y >= (ulong)w ? 0 : x << (int)y,
                "bvlshr" => y >= (ulong)w ? 0 : x >> (int)y,
                "bvashr" => (ulong)(Sx(x, w) >> (int)Math.Min(y, (ulong)w - 1)),
                _ => null,
            };
            if (r is ulong k)
                return Const(k, w);
        }
        // A few identities keep constant-bounded loops constant.
        if (op is "bvand" && (a.K == 0 || b.K == 0)) return Const(0, w);
        if (op is "bvmul" && (a.K == 0 || b.K == 0)) return Const(0, w);
        if (op is "bvadd" or "bvor" or "bvxor" && b.K == 0) return a;
        if (op is "bvadd" or "bvor" or "bvxor" && a.K == 0) return b;
        return Name($"({op} {a.Smt} {b.Smt})", w);
    }

    public Cond Compare(string op, Val a, Val b)
    {
        int w = a.Width;
        if (a.K is ulong x && b.K is ulong y)
            return op switch
            {
                "=" => x == y,
                "bvugt" => x > y,
                "bvult" => x < y,
                "bvuge" => x >= y,
                "bvule" => x <= y,
                "bvsgt" => Sx(x, w) > Sx(y, w),
                "bvslt" => Sx(x, w) < Sx(y, w),
                "bvsge" => Sx(x, w) >= Sx(y, w),
                "bvsle" => Sx(x, w) <= Sx(y, w),
                _ => throw new UnreachableException(),
            } ? Cond.True : Cond.False;
        return Name($"({op} {a.Smt} {b.Smt})");
    }
}

// ---------------------------------------------------------------- execution

sealed class State
{
    public int Pc;
    public Cond Path;
    public Val[] Args;
    public Val[] Locals;
    public List<Val> Stack;

    public State Fork(int pc, Cond path) => new()
    {
        Pc = pc, Path = path, Args = (Val[])Args.Clone(), Locals = (Val[])Locals.Clone(), Stack = new(Stack),
    };
}

sealed record Obligation(Cond Path, Cond Prop, string What, string Where);

sealed class Proof(World world, int nativeWidth)
{
    const int Limit = 160;
    const int MaxDepth = 40;
    readonly Smt _s = new();
    readonly List<Obligation> _obligations = new();
    readonly List<(string Name, Slot Slot, int Bits)> _inputs = new();
    readonly Stack<string> _calls = new();

    public void RunSpec(Module m, MethodDefinitionHandle h)
    {
        var md = m.R.GetMethodDefinition(h);
        if (!md.Attributes.HasFlag(MethodAttributes.Static))
            throw new Unsupported("a spec must be static");
        var sig = md.DecodeSignature(new TypeText(m), null);
        if (sig.ReturnType != "Boolean")
            throw new Unsupported("a spec must return bool");
        var names = md.GetParameters().Select(p => m.R.GetParameter(p)).Where(p => p.SequenceNumber > 0)
            .OrderBy(p => p.SequenceNumber).Select(p => m.R.GetString(p.Name)).ToList();
        var args = new Val[sig.ParameterTypes.Length];
        for (int i = 0; i < args.Length; i++)
        {
            Slot slot = SlotOf(sig.ParameterTypes[i]);
            string name = i < names.Count ? names[i] : "a" + i;
            // In SMT the inputs are in_<name>: a spec's parameter could be called
            // t0 (a name made here) or "and".
            name = "in_" + name;
            Val v;
            if (sig.ParameterTypes[i] == "Boolean")
            {
                // A bool is 0 or 1, at the stack's 32 bits.
                v = _s.Fresh(name, 32);
                _inputs.Add((name, slot, 32));
                _s.Defs.Append($"(assert (bvule {v.Smt} (_ bv1 32)))\n");
            }
            else
            {
                v = _s.Resize(_s.Fresh(name, slot.Bits), slot.StackWidth, slot.Signed);
                _inputs.Add((name, slot, slot.Bits));
            }
            args[i] = v;
        }
        string where = m.TypeName(md.GetDeclaringType()) + "::" + m.R.GetString(md.Name);
        var rets = Run(new MethodRef(m, h, where), args, Cond.True);
        foreach (var (path, v) in rets)
            _obligations.Add(new(path, _s.NonZero(v), "returns false", where));
    }

    // Runs a method on these arguments, under this path; returns each way it
    // returns.
    List<(Cond Path, Val Value)> Run(MethodRef method, Val[] args, Cond entry)
    {
        if (_calls.Count > MaxDepth)
            throw new Unsupported("calls nest too deep (recursion?) in " + method.Key);
        Module m = method.M;
        var md = m.R.GetMethodDefinition(method.H);
        if (md.RelativeVirtualAddress == 0)
            throw new Unsupported("no IL body: " + method.Key);
        // A static constructor runs before the method and could throw; it
        // isn't modeled, so the method isn't either.
        var owner = m.R.GetTypeDefinition(md.GetDeclaringType());
        if (owner.GetMethods().Any(c => m.R.GetString(m.R.GetMethodDefinition(c).Name) == ".cctor"))
            throw new Unsupported("the static constructor of " + m.TypeName(md.GetDeclaringType()));
        var body = m.Pe.GetMethodBody(md.RelativeVirtualAddress);
        if (body.ExceptionRegions.Length > 0)
            throw new Unsupported("try blocks in " + method.Key);
        BlobReader il = body.GetILReader();
        Slot[] locals = body.LocalSignature.IsNil ? []
            : m.R.GetStandaloneSignature(body.LocalSignature).DecodeLocalSignature(new TypeText(m), null)
                .Select(t => TrySlotOf(t) ?? new Slot(-1, -1, false)).ToArray();
        var sig = md.DecodeSignature(new TypeText(m), null);
        Slot[] argSlots = sig.ParameterTypes.Select(SlotOf).ToArray();

        _calls.Push(method.Key);
        var rets = new List<(Cond, Val)>();
        var pending = new SortedDictionary<int, List<State>>();
        var visits = new Dictionary<int, int>();
        void Add(State st)
        {
            if (st.Path.K == false)
                return;
            if (!pending.TryGetValue(st.Pc, out var list))
                pending[st.Pc] = list = new();
            list.Add(st);
        }
        Add(new State
        {
            Pc = 0, Path = entry, Args = args,
            Locals = locals.Select(l => l.StackWidth < 0 ? new Val("unsupported", -1, null) : Smt.Const(0, l.StackWidth)).ToArray(),
            Stack = new(),
        });

        while (pending.Count > 0)
        {
            var (pc, states) = pending.First();
            pending.Remove(pc);
            State st = Merge(states);
            int n = visits[pc] = visits.GetValueOrDefault(pc) + 1;
            if (n > Limit)
            {
                _obligations.Add(new(st.Path, Cond.False, $"a loop still runs after {Limit} rounds", Where(method, pc)));
                continue;
            }
            Step(m, method, il, st, argSlots, locals, Add, rets);
        }
        _calls.Pop();
        return rets;
    }

    State Merge(List<State> states)
    {
        if (states.Count == 1)
            return states[0];
        State r = states[0].Fork(states[0].Pc, states[0].Path);
        for (int i = 1; i < states.Count; i++)
        {
            State o = states[i];
            if (o.Stack.Count != r.Stack.Count)
                throw new Unsupported("stacks of different heights meet");
            Cond c = o.Path;
            for (int j = 0; j < r.Args.Length; j++) r.Args[j] = _s.Ite(c, o.Args[j], r.Args[j]);
            for (int j = 0; j < r.Locals.Length; j++) r.Locals[j] = _s.Ite(c, o.Locals[j], r.Locals[j]);
            for (int j = 0; j < r.Stack.Count; j++) r.Stack[j] = MergeVal(c, o.Stack[j], r.Stack[j]);
            r.Path = _s.Or(r.Path, o.Path);
        }
        return r;
    }

    Val MergeVal(Cond c, Val a, Val b)
    {
        Val v = _s.Ite(c, a, b);
        if (a.Bool is not null && b.Bool is not null && v != a && v != b)
            v = v with { Bool = _s.NonZero(v with { Bool = null }) };
        return v;
    }

    // A local of a type the check can't model fails only when it is used.
    Slot TrySlotOf(string type)
    {
        try { return SlotOf(type); } catch (Unsupported) { return null; }
    }

    Slot SlotOf(string type) => type switch
    {
        "Boolean" => new(32, 32, false),
        "Byte" => new(32, 8, false),
        "SByte" => new(32, 8, true),
        "Char" or "UInt16" => new(32, 16, false),
        "Int16" => new(32, 16, true),
        "Int32" => new(32, 32, true),
        "UInt32" => new(32, 32, false),
        "Int64" => new(64, 64, true),
        "UInt64" => new(64, 64, false),
        "IntPtr" => new(nativeWidth, nativeWidth, true),
        "UIntPtr" => new(nativeWidth, nativeWidth, false),
        _ when type.EndsWith('*') => new(nativeWidth, nativeWidth, false),
        _ => throw new Unsupported("a value of type " + type),
    };

    string Where(MethodRef m, int pc) => $"{Short(m.Key)} IL_{pc:x4}";

    static string Short(string key) => key.IndexOf('(') is >= 0 and int i ? key[..i] : key;

    void Oblige(State st, Cond prop, string what, MethodRef m, int pc)
    {
        if (prop.K == true || st.Path.K == false)
            return;
        _obligations.Add(new(st.Path, prop, what, Where(m, pc)));
    }

    // Two operands of one width: IL lets int32 meet a native int.
    (Val, Val) Same(Val a, Val b)
    {
        if (a.Width == b.Width) return (a, b);
        int w = Math.Max(a.Width, b.Width);
        return (_s.Resize(a, w, true), _s.Resize(b, w, true));
    }

    void Step(Module m, MethodRef method, BlobReader il, State st, Slot[] argSlots, Slot[] locals,
        Action<State> add, List<(Cond, Val)> rets)
    {
        int pc = st.Pc;
        var r = il;
        r.Offset = pc;
        int op = r.ReadByte();
        if (op == 0xFE)
            op = 0xFE00 | r.ReadByte();
        var code = (ILOpCode)op;
        var stack = st.Stack;
        Val Pop() { Val v = stack[^1]; stack.RemoveAt(stack.Count - 1); return v; }
        void Push(Val v) => stack.Add(v);
        void Next() { st.Pc = r.Offset; add(st); }

        void Branch(Cond c, int target)
        {
            int fall = r.Offset;
            if (c.K == true) { st.Pc = target; add(st); return; }
            if (c.K == false) { st.Pc = fall; add(st); return; }
            add(st.Fork(target, _s.And(st.Path, c)));
            st.Pc = fall;
            st.Path = _s.And(st.Path, _s.Not(c));
            add(st);
        }

        int Target(bool shortForm) => shortForm ? r.ReadSByte() + r.Offset : r.ReadInt32() + r.Offset;

        Val Arith(string op, bool checkDiv, bool signed)
        {
            Val b = Pop(), a = Pop();
            (a, b) = Same(a, b);
            if (checkDiv)
            {
                Oblige(st, _s.Not(_s.Compare("=", b, Smt.Const(0, b.Width))), "divides by zero", method, pc);
                if (signed)
                {
                    Cond overflow = _s.And(_s.Compare("=", a, Smt.Const(1UL << (a.Width - 1), a.Width)),
                        _s.Compare("=", b, Smt.Const(ulong.MaxValue, b.Width)));
                    Oblige(st, _s.Not(overflow), "divides MinValue by -1", method, pc);
                }
            }
            return _s.Binary(op, a, b);
        }

        Val Shift(string op)
        {
            Val count = Pop(), a = Pop();
            Oblige(st, _s.Compare("bvult", count, Smt.Const((ulong)a.Width, count.Width)), "shifts by the width or more", method, pc);
            count = _s.Resize(count, a.Width, false);
            return _s.Binary(op, a, count);
        }

        Cond Cmp(string op) { Val b = Pop(), a = Pop(); (a, b) = Same(a, b); return _s.Compare(op, a, b); }

        Val Conv(int bits, bool signed, int stackWidth, bool fromUnsigned = false)
        {
            Val v = Pop();
            // Widening extends by the source's signedness: conv.u8 zero-extends an
            // int32, conv.i8 sign-extends it.
            if (bits > v.Width)
                return _s.Resize(v, stackWidth, signed && !fromUnsigned);
            return _s.Narrow(v, bits, signed, stackWidth);
        }

        switch (code)
        {
            case ILOpCode.Nop: Next(); return;
            case ILOpCode.Ldarg_0: case ILOpCode.Ldarg_1: case ILOpCode.Ldarg_2: case ILOpCode.Ldarg_3:
                Push(st.Args[op - (int)ILOpCode.Ldarg_0]); Next(); return;
            case ILOpCode.Ldarg_s: Push(st.Args[r.ReadByte()]); Next(); return;
            case ILOpCode.Ldarg: Push(st.Args[r.ReadUInt16()]); Next(); return;
            case ILOpCode.Starg_s: { int i = r.ReadByte(); st.Args[i] = StoreTo(Pop(), argSlots[i]); Next(); return; }
            case ILOpCode.Starg: { int i = r.ReadUInt16(); st.Args[i] = StoreTo(Pop(), argSlots[i]); Next(); return; }
            case ILOpCode.Ldloc_0: case ILOpCode.Ldloc_1: case ILOpCode.Ldloc_2: case ILOpCode.Ldloc_3:
                Push(Use(st.Locals[op - (int)ILOpCode.Ldloc_0])); Next(); return;
            case ILOpCode.Ldloc_s: Push(Use(st.Locals[r.ReadByte()])); Next(); return;
            case ILOpCode.Ldloc: Push(Use(st.Locals[r.ReadUInt16()])); Next(); return;
            case ILOpCode.Stloc_0: case ILOpCode.Stloc_1: case ILOpCode.Stloc_2: case ILOpCode.Stloc_3:
                { int i = op - (int)ILOpCode.Stloc_0; st.Locals[i] = StoreTo(Pop(), locals[i]); Next(); return; }
            case ILOpCode.Stloc_s: { int i = r.ReadByte(); st.Locals[i] = StoreTo(Pop(), locals[i]); Next(); return; }
            case ILOpCode.Stloc: { int i = r.ReadUInt16(); st.Locals[i] = StoreTo(Pop(), locals[i]); Next(); return; }
            case ILOpCode.Ldc_i4_m1: Push(Smt.Const(ulong.MaxValue, 32)); Next(); return;
            case >= ILOpCode.Ldc_i4_0 and <= ILOpCode.Ldc_i4_8:
                Push(Smt.Const((ulong)(op - (int)ILOpCode.Ldc_i4_0), 32)); Next(); return;
            case ILOpCode.Ldc_i4_s: Push(Smt.Const((ulong)(long)r.ReadSByte(), 32)); Next(); return;
            case ILOpCode.Ldc_i4: Push(Smt.Const((ulong)(long)r.ReadInt32(), 32)); Next(); return;
            case ILOpCode.Ldc_i8: Push(Smt.Const((ulong)r.ReadInt64(), 64)); Next(); return;
            case ILOpCode.Ldstr: r.ReadInt32(); Push(new Val("str", 0, null)); Next(); return;
            case ILOpCode.Ldnull: Push(new Val("null", 0, null)); Next(); return;
            case ILOpCode.Dup: Push(stack[^1]); Next(); return;
            case ILOpCode.Pop: Pop(); Next(); return;
            case ILOpCode.Sizeof:
            {
                var t = MetadataTokens.EntityHandle(r.ReadInt32());
                string n = t.Kind == HandleKind.TypeSpecification
                    ? m.R.GetTypeSpecification((TypeSpecificationHandle)t).DecodeSignature(new TypeText(m), null)
                    : m.TypeName(t);
                Push(Smt.Const(n switch
                {
                    "System.IntPtr" or "System.UIntPtr" => (ulong)nativeWidth / 8,
                    _ when n.EndsWith('*') => (ulong)nativeWidth / 8,
                    _ => throw new Unsupported("sizeof " + n),
                }, 32));
                Next(); return;
            }
            case ILOpCode.Add: Push(Arith("bvadd", false, false)); Next(); return;
            case ILOpCode.Sub: Push(Arith("bvsub", false, false)); Next(); return;
            case ILOpCode.Mul: Push(Arith("bvmul", false, false)); Next(); return;
            case ILOpCode.Div: Push(Arith("bvsdiv", true, true)); Next(); return;
            case ILOpCode.Div_un: Push(Arith("bvudiv", true, false)); Next(); return;
            case ILOpCode.Rem: Push(Arith("bvsrem", true, true)); Next(); return;
            case ILOpCode.Rem_un: Push(Arith("bvurem", true, false)); Next(); return;
            case ILOpCode.And: Push(Arith("bvand", false, false)); Next(); return;
            case ILOpCode.Or: Push(Arith("bvor", false, false)); Next(); return;
            case ILOpCode.Xor: Push(Arith("bvxor", false, false)); Next(); return;
            case ILOpCode.Shl: Push(Shift("bvshl")); Next(); return;
            case ILOpCode.Shr: Push(Shift("bvashr")); Next(); return;
            case ILOpCode.Shr_un: Push(Shift("bvlshr")); Next(); return;
            case ILOpCode.Neg: { Val a = Pop(); Push(_s.Binary("bvsub", Smt.Const(0, a.Width), a)); Next(); return; }
            case ILOpCode.Not: { Val a = Pop(); Push(_s.Binary("bvxor", a, Smt.Const(ulong.MaxValue, a.Width))); Next(); return; }
            case ILOpCode.Add_ovf: case ILOpCode.Add_ovf_un: case ILOpCode.Sub_ovf: case ILOpCode.Sub_ovf_un:
            case ILOpCode.Mul_ovf: case ILOpCode.Mul_ovf_un:
            {
                Val b = Pop(), a = Pop();
                (a, b) = Same(a, b);
                bool signed = code is ILOpCode.Add_ovf or ILOpCode.Sub_ovf or ILOpCode.Mul_ovf;
                string kind = code.ToString().StartsWith("Add") ? "add" : code.ToString().StartsWith("Sub") ? "sub" : "mul";
                // Exact result in twice the width, then: does it fit?
                int w = a.Width;
                Val wa = _s.Resize(a, 2 * w, signed), wb = _s.Resize(b, 2 * w, signed);
                Val exact = _s.Binary("bv" + kind, wa, wb);
                Val res = _s.Resize(exact, w, false);
                Oblige(st, _s.Compare("=", _s.Resize(res, 2 * w, signed), exact), "overflows (checked arithmetic)", method, pc);
                Push(res); Next(); return;
            }
            case ILOpCode.Conv_i1: Push(Conv(8, true, 32)); Next(); return;
            case ILOpCode.Conv_u1: Push(Conv(8, false, 32)); Next(); return;
            case ILOpCode.Conv_i2: Push(Conv(16, true, 32)); Next(); return;
            case ILOpCode.Conv_u2: Push(Conv(16, false, 32)); Next(); return;
            case ILOpCode.Conv_i4: Push(Conv(32, true, 32)); Next(); return;
            case ILOpCode.Conv_u4: Push(Conv(32, false, 32)); Next(); return;
            case ILOpCode.Conv_i8: Push(Conv(64, true, 64)); Next(); return;
            case ILOpCode.Conv_u8: Push(Conv(64, false, 64, fromUnsigned: true)); Next(); return;
            case ILOpCode.Conv_i: Push(Conv(nativeWidth, true, nativeWidth)); Next(); return;
            case ILOpCode.Conv_u: Push(Conv(nativeWidth, false, nativeWidth, fromUnsigned: true)); Next(); return;
            case >= ILOpCode.Conv_ovf_i1_un and <= ILOpCode.Conv_ovf_u_un:
            case >= ILOpCode.Conv_ovf_i1 and <= ILOpCode.Conv_ovf_u8:
            case ILOpCode.Conv_ovf_i: case ILOpCode.Conv_ovf_u:
            {
                // conv.ovf.<to>[.un]: fails unless the value, read as signed
                // (or unsigned with .un), is the same number in the target type.
                string name = code.ToString().ToLowerInvariant();
                bool fromSigned = !name.EndsWith("_un");
                string to = name["conv_ovf_".Length..].Replace("_un", "");
                bool toSigned = to[0] == 'i';
                int bits = to.Length == 1 ? nativeWidth : int.Parse(to[1..]) * 8;
                int stackWidth = to.Length == 1 ? nativeWidth : bits == 64 ? 64 : 32;
                Val v = Pop();
                // The target's bits: v cut down, or v extended as the source reads it.
                Val target = bits < v.Width ? _s.Resize(v, bits, false) : _s.Resize(v, bits, fromSigned);
                int wide = Math.Max(v.Width, bits) + 1;
                Val asIs = _s.Resize(v, wide, fromSigned);
                Val asTarget = _s.Resize(target, wide, toSigned);
                Oblige(st, _s.Compare("=", asIs, asTarget), "overflows (checked conversion)", method, pc);
                Push(_s.Resize(target, stackWidth, toSigned));
                Next(); return;
            }
            case ILOpCode.Ceq: Push(_s.FromCond(Cmp("="))); Next(); return;
            case ILOpCode.Cgt: Push(_s.FromCond(Cmp("bvsgt"))); Next(); return;
            case ILOpCode.Cgt_un: Push(_s.FromCond(Cmp("bvugt"))); Next(); return;
            case ILOpCode.Clt: Push(_s.FromCond(Cmp("bvslt"))); Next(); return;
            case ILOpCode.Clt_un: Push(_s.FromCond(Cmp("bvult"))); Next(); return;
            case ILOpCode.Br_s: case ILOpCode.Br: st.Pc = Target(code == ILOpCode.Br_s); add(st); return;
            case ILOpCode.Brtrue_s: case ILOpCode.Brtrue:
            { Val v = Pop(); Branch(_s.NonZero(v), Target(code == ILOpCode.Brtrue_s)); return; }
            case ILOpCode.Brfalse_s: case ILOpCode.Brfalse:
            { Val v = Pop(); Branch(_s.Not(_s.NonZero(v)), Target(code == ILOpCode.Brfalse_s)); return; }
            case ILOpCode.Beq_s: case ILOpCode.Beq: { var c = Cmp("="); Branch(c, Target(code == ILOpCode.Beq_s)); return; }
            case ILOpCode.Bne_un_s: case ILOpCode.Bne_un: { var c = _s.Not(Cmp("=")); Branch(c, Target(code == ILOpCode.Bne_un_s)); return; }
            case ILOpCode.Bge_s: case ILOpCode.Bge: { var c = Cmp("bvsge"); Branch(c, Target(code == ILOpCode.Bge_s)); return; }
            case ILOpCode.Bge_un_s: case ILOpCode.Bge_un: { var c = Cmp("bvuge"); Branch(c, Target(code == ILOpCode.Bge_un_s)); return; }
            case ILOpCode.Bgt_s: case ILOpCode.Bgt: { var c = Cmp("bvsgt"); Branch(c, Target(code == ILOpCode.Bgt_s)); return; }
            case ILOpCode.Bgt_un_s: case ILOpCode.Bgt_un: { var c = Cmp("bvugt"); Branch(c, Target(code == ILOpCode.Bgt_un_s)); return; }
            case ILOpCode.Ble_s: case ILOpCode.Ble: { var c = Cmp("bvsle"); Branch(c, Target(code == ILOpCode.Ble_s)); return; }
            case ILOpCode.Ble_un_s: case ILOpCode.Ble_un: { var c = Cmp("bvule"); Branch(c, Target(code == ILOpCode.Ble_un_s)); return; }
            case ILOpCode.Blt_s: case ILOpCode.Blt: { var c = Cmp("bvslt"); Branch(c, Target(code == ILOpCode.Blt_s)); return; }
            case ILOpCode.Blt_un_s: case ILOpCode.Blt_un: { var c = Cmp("bvult"); Branch(c, Target(code == ILOpCode.Blt_un_s)); return; }
            case ILOpCode.Switch:
            {
                Val v = Pop();
                uint count = r.ReadUInt32();
                var targets = new int[count];
                for (int i = 0; i < count; i++) targets[i] = r.ReadInt32();
                int fall = r.Offset;
                Cond rest = st.Path;
                for (int i = 0; i < count; i++)
                {
                    Cond c = _s.Compare("=", v, Smt.Const((ulong)i, v.Width));
                    add(st.Fork(fall + targets[i], _s.And(rest, c)));
                    rest = _s.And(rest, _s.Not(c));
                }
                st.Pc = fall; st.Path = rest; add(st);
                return;
            }
            case ILOpCode.Ret:
                rets.Add((st.Path, stack.Count > 0 ? Pop() : null));
                return;
            case ILOpCode.Throw:
                Oblige(st, Cond.False, "throws", method, pc);
                return;
            case ILOpCode.Newobj:
            {
                var (def, key) = world.Resolve(m, MetadataTokens.EntityHandle(r.ReadInt32()));
                // Only an exception thrown at once: that path fails whatever its
                // constructor does. Constructors aren't run, so any other
                // object (or exception kept for later) isn't modeled.
                var peek = r;
                if (!key.Contains("Exception::.ctor") || peek.RemainingBytes == 0 || peek.ReadByte() != (byte)ILOpCode.Throw)
                    throw new Unsupported("new " + Short(key));
                int argc = ArgCount(key);
                for (int i = 0; i < argc; i++) Pop();
                Push(new Val("exception", 0, null));
                Next(); return;
            }
            case ILOpCode.Call:
            {
                var (def, key) = world.Resolve(m, MetadataTokens.EntityHandle(r.ReadInt32()));
                if (Special(key, st, method, pc, out bool dies))
                {
                    if (!dies) Next();
                    return;
                }
                if (def is null)
                    throw new Unsupported("a call to " + key + ", not in the assemblies given");
                var cd = def.M.R.GetMethodDefinition(def.H);
                if (!cd.Attributes.HasFlag(MethodAttributes.Static))
                    throw new Unsupported("a call to instance method " + Short(key));
                var csig = cd.DecodeSignature(new TypeText(def.M), null);
                var cargs = new Val[csig.ParameterTypes.Length];
                for (int i = cargs.Length - 1; i >= 0; i--)
                    cargs[i] = StoreTo(Pop(), SlotOf(csig.ParameterTypes[i]));
                var crets = Run(def, cargs, st.Path);
                if (crets.Count == 0)
                    return; // every path through it fails, and is reported
                Cond reached = Cond.False;
                Val result = null;
                foreach (var (p, v) in crets)
                {
                    reached = _s.Or(reached, p);
                    result = result is null || v is null ? v : MergeVal(p, v, result);
                }
                st.Path = reached;
                if (csig.ReturnType != "Void")
                    Push(StoreTo(result, SlotOf(csig.ReturnType)));
                Next(); return;
            }
            default:
                throw new Unsupported($"IL {code} in {Short(method.Key)}");
        }
    }

    static Val Use(Val v) => v.Width < 0 ? throw new Unsupported("a local of a type the check can't model") : v;

    static int ArgCount(string key)
    {
        string p = key[(key.IndexOf('(') + 1)..key.IndexOf(')')];
        return p.Length == 0 ? 0 : p.Split(',').Length;
    }

    Val StoreTo(Val v, Slot slot)
    {
        if (slot.StackWidth < 0 || v.Width < 0)
            throw new Unsupported("a local of a type the check can't model");
        if (v.Width == 0)
            throw new Unsupported("a string or object as a value");
        Val r = _s.Resize(v, slot.StackWidth, slot.Signed);
        return slot.Bits < slot.StackWidth ? _s.Narrow(r, slot.Bits, slot.Signed, slot.StackWidth) : r;
    }

    // Calls handled by name. Returns false for an ordinary call.
    bool Special(string key, State st, MethodRef method, int pc, out bool dies)
    {
        dies = false;
        var stack = st.Stack;
        Val Pop() { Val v = stack[^1]; stack.RemoveAt(stack.Count - 1); return v; }
        if (key.StartsWith("System.Runtime.Intrinsics.", StringComparison.Ordinal))
        {
            if (key.Contains("::get_IsSupported()"))
            {
                stack.Add(Smt.Const(0, 32));
                return true;
            }
            throw new Unsupported("hardware intrinsic " + Short(key));
        }
        if (key.StartsWith("System.Diagnostics.Debug::Assert(", StringComparison.Ordinal))
        {
            for (int i = ArgCount(key); i > 1; i--) Pop();
            Oblige(st, _s.NonZero(Pop()), "fails a Debug.Assert", method, pc);
            return true;
        }
        if (key.StartsWith("System.Environment::FailFast(", StringComparison.Ordinal)
            || key.StartsWith("System.Diagnostics.Debug::Fail(", StringComparison.Ordinal))
        {
            Oblige(st, Cond.False, key.Contains("::Fail(") ? "calls Debug.Fail" : "calls FailFast", method, pc);
            dies = true;
            return true;
        }
        if (key == "Prove::Assume(Boolean)Void")
        {
            st.Path = _s.And(st.Path, _s.NonZero(Pop()));
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------ Z3

    // True once Check has found a counterexample, with every question answered.
    public bool Refuted { get; private set; }

    public string Check(string z3)
    {
        if (_obligations.Count == 0)
            return "proved";
        var sb = new StringBuilder();
        // An answer of "unknown" (out of time) fails like a counterexample.
        int seconds = int.TryParse(Environment.GetEnvironmentVariable("PROVE_TIMEOUT"), out int t) ? t : 300;
        sb.Append($"(set-option :produce-models true)\n(set-option :timeout {seconds * 1000})\n");
        sb.Append(_s.Defs);
        string inputs = string.Join(" ", _inputs.Select(i => i.Name));
        for (int i = 0; i < _obligations.Count; i++)
        {
            var o = _obligations[i];
            sb.Append($"(push)\n(assert (and {o.Path.Smt} (not {o.Prop.Smt})))\n(echo \"#{i}\")\n(check-sat-using (then simplify bit-blast sat))\n");
            if (inputs.Length > 0)
                sb.Append($"(get-value ({inputs}))\n");
            sb.Append("(pop)\n");
        }
        string tmp = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".smt2");
        File.WriteAllText(tmp, sb.ToString());
        if (Environment.GetEnvironmentVariable("PROVE_KEEP") is { Length: > 0 })
            Console.Error.WriteLine("smt: " + tmp);
        var psi = new ProcessStartInfo(z3, [tmp]) { RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        // Both pipes drain at once: a full stderr pipe would stall z3.
        var errors = p.StandardError.ReadToEndAsync();
        string output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (Environment.GetEnvironmentVariable("PROVE_KEEP") is not { Length: > 0 })
            File.Delete(tmp);

        var problems = new List<string>();
        var answered = new HashSet<int>();
        bool sat = false;
        // A z3 built for Windows ends its lines with \r\n.
        var lines = output.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith('#'))
                continue;
            // Anything else starting with # isn't an answer; questions left
            // without one fail the run below.
            if (!int.TryParse(lines[i].AsSpan(1), out int index) || index < 0 || index >= _obligations.Count)
                continue;
            var o = _obligations[index];
            string answer = i + 1 < lines.Length ? lines[i + 1].Trim() : "";
            if (answer is "unsat" or "sat" or "unknown")
                answered.Add(index);
            if (answer == "unsat")
                continue;
            if (answer == "sat")
            {
                sat = true;
                string model = "";
                int j = i + 2;
                while (j < lines.Length && !lines[j].StartsWith('#')) model += lines[j++].Trim() + " ";
                problems.Add($"{o.What} at {o.Where} when {Describe(model)}");
            }
            else
                problems.Add($"{o.What} at {o.Where}: z3 says {answer}");
        }
        // Every question must have its answer, or z3 stopped partway (killed,
        // out of memory) and the ones it never reached would pass unchecked.
        // z3 exits with 1 even then, for get-value after unsat ("model is not
        // available"), so that is the one error allowed.
        string odd = string.Join("\n", lines.Where(l => l.StartsWith("(error") && !l.Contains("model is not available")));
        if (answered.Count != _obligations.Count || odd.Length > 0)
            return $"z3 failed: {answered.Count} of {_obligations.Count} answered\n{odd}\n{errors.Result}".TrimEnd();
        Refuted = sat;
        return problems.Count == 0 ? "proved" : string.Join("\n       ", problems.Distinct());
    }

    string Describe(string model)
    {
        // ((v #x80000000) (w #x0000000000000001))
        var parts = new List<string>();
        foreach (var (name, slot, bits) in _inputs)
        {
            int at = model.IndexOf("(" + name + " ", StringComparison.Ordinal);
            if (at < 0) continue;
            int start = at + name.Length + 2, end = model.IndexOf(')', start);
            string lit = model[start..end].Trim();
            // z3 writes #x.. or #b..; (_ bvN W) is valid SMT-LIB too. Anything
            // else is shown as z3 wrote it rather than guessed.
            ulong k;
            if (lit.StartsWith("#x")) k = Convert.ToUInt64(lit[2..], 16);
            else if (lit.StartsWith("#b")) k = Convert.ToUInt64(lit[2..], 2);
            else if (lit.StartsWith("(_ bv") && ulong.TryParse(lit[5..].Split(' ')[0], out k)) { }
            else { parts.Add($"{name[3..]} = {lit}"); continue; }
            string dec = slot.Signed ? Smt.Sx(k, bits).ToString() : k.ToString();
            parts.Add($"{name[3..]} = {dec} (0x{k:X})");
        }
        return parts.Count == 0 ? model.Trim() : string.Join(", ", parts);
    }
}
