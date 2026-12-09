// Finds code in zerocore, lib/ and libs/ that must not allocate or wait for
// a lock, and does, directly or through what it calls.
//
// Why: an interrupt handler (Interrupts.Attach, Board.StartTicks) runs
// between any two instructions of the program, and a signal handler between
// any two of the thread it stops. If what it interrupted was inside malloc,
// a malloc in the handler corrupts the heap; if it held a lock, a handler
// waiting for that lock waits forever. lib/Interrupts.cs states the rules;
// this checks them.
//
// Which code: every method whose address lib/ passes to Interrupts.Attach or
// Board.StartTicks, and every method marked [NoAlloc] or [NoLock] (internal
// attributes, once in zerocore and once in lib/, matched by name). Through
// everything they call:
//
//   allocates      newobj of a class, newarr, box, zerocore's allocators
//                  (RuntimeExports.RhpNew*, NewArray), malloc, calloc,
//                  realloc, free
//   waits          Monitor, Lock, SemaphoreSlim, Thread.Sleep, Join, ...
//   can't be seen  a delegate, a function pointer the check can't resolve,
//                  an interface or overridable member, a type parameter's
//                  member: code that might do either (both reports)
//
// Not counted: a throw's path (`throw new X()`, a call that never returns):
// a throw from a handler ends the program anyway.
//
// Usage: dotnet run -- <allowed.txt> <assembly.dll> ...
// Exit code 1 if something is reported or allowed.txt has a line that no
// longer matches. Lines: `report # why`.

using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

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
var found = new NoAlloc(world).Run();

int failures = 0;
foreach (string report in found)
{
    if (allowed.ContainsKey(report))
        continue;
    Console.WriteLine(report);
    failures++;
}
foreach (string line in allowed.Keys)
    if (!found.Contains(line))
    {
        Console.WriteLine($"allowed.txt lists a report that no longer happens: {line}");
        failures++;
    }
if (failures > 0)
{
    Console.WriteLine();
    Console.WriteLine($"{failures} problem(s). Keep handlers to fixed memory, Volatile and Interlocked;");
    Console.WriteLine("or, if that path can't run in a handler, add the line to allowed.txt with the reason.");
    return 1;
}
Console.WriteLine($"ok: nothing that must not allocate or wait does, but the {found.Count} allowed.txt explains");
return 0;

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

// What a method does that it must not, directly or through a callee.
sealed class NoAlloc
{
    readonly World _world;
    // Per method: the first direct reason of each kind, and its callees.
    readonly Dictionary<MethodRef, (string Alloc, string Wait, string Unseen, List<MethodRef> Callees)> _direct = new();
    // Per method and kind: why (a direct reason, or the callee that does it).
    readonly Dictionary<MethodRef, (string Why, MethodRef? Via)> _allocates = new(), _waits = new();

    static readonly HashSet<string> Allocators = new(StringComparer.Ordinal) { "malloc", "calloc", "realloc", "free", "posix_memalign", "aligned_alloc" };
    static readonly HashSet<string> Waits = new(StringComparer.Ordinal)
    {
        "Monitor::Enter", "Monitor::TryEnter", "Monitor::Wait", "Monitor::ReliableEnter",
        "Lock::Enter", "Lock::EnterScope", "Lock::TryEnter",
        "SemaphoreSlim::Wait", "SemaphoreSlim::WaitAsync",
        "Thread::Sleep", "Thread::Join", "WaitHandle::WaitOne", "ManualResetEventSlim::Wait",
        "SpinWait::SpinUntil", "Task::Wait", "Task`1::get_Result",
    };

    public NoAlloc(World world) => _world = world;

    public SortedSet<string> Run()
    {
        foreach (Module m in _world.Modules)
            foreach (MethodDefinitionHandle h in m.Reader.MethodDefinitions)
                _direct[new MethodRef(m, h)] = Scan(m, h);
        Close(_allocates, d => d.Alloc ?? d.Unseen);
        Close(_waits, d => d.Wait ?? d.Unseen);

        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (root, (noAlloc, noLock)) in Roots())
        {
            string name = root.Module.MethodName(root.Handle);
            if (noAlloc && _allocates.ContainsKey(root))
                found.Add($"{name}: allocates: {Chain(_allocates, root)}");
            if (noLock && _waits.ContainsKey(root))
                found.Add($"{name}: may wait: {Chain(_waits, root)}");
        }
        return found;
    }

    // A fixed point: a method does it if it does directly, or a callee does.
    void Close(Dictionary<MethodRef, (string Why, MethodRef? Via)> does, Func<(string Alloc, string Wait, string Unseen, List<MethodRef> Callees), string> direct)
    {
        foreach (var (m, d) in _direct)
            if (direct(d) is { } why)
                does[m] = (why, null);
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (var (m, d) in _direct)
            {
                if (does.ContainsKey(m))
                    continue;
                foreach (MethodRef callee in d.Callees)
                    if (does.ContainsKey(callee))
                    {
                        does[m] = (null, callee);
                        changed = true;
                        break;
                    }
            }
        }
    }

    // B::g -> C::h: new Foo
    static string Chain(Dictionary<MethodRef, (string Why, MethodRef? Via)> does, MethodRef from)
    {
        var path = new List<string>();
        var seen = new HashSet<MethodRef>();
        MethodRef at = from;
        while (seen.Add(at) && does.TryGetValue(at, out var step))
        {
            if (step.Why is not null)
                return path.Count == 0 ? step.Why : string.Join(" -> ", path) + ": " + step.Why;
            at = step.Via.Value;
            path.Add(at.Module.MethodName(at.Handle));
        }
        return string.Join(" -> ", path);
    }

    // Methods marked [NoAlloc] or [NoLock], and lib's interrupt handlers
    // (both): an ldftn shortly before a call to Interrupts.Attach or
    // Board.StartTicks.
    Dictionary<MethodRef, (bool NoAlloc, bool NoLock)> Roots()
    {
        var roots = new Dictionary<MethodRef, (bool, bool)>();
        foreach (Module m in _world.Modules)
            foreach (MethodDefinitionHandle h in m.Reader.MethodDefinitions)
            {
                bool noAlloc = m.HasAttribute(h, "NoAllocAttribute"), noLock = m.HasAttribute(h, "NoLockAttribute");
                if (noAlloc || noLock)
                    roots[new MethodRef(m, h)] = (noAlloc, noLock);
                Instruction[] il = m.Body(h);
                if (il is null)
                    continue;
                for (int n = 0; n < il.Length; n++)
                {
                    if (il[n].Op != 0xFE06) // ldftn
                        continue;
                    EntityHandle target = MetadataTokens.EntityHandle(il[n].Token);
                    if (target.Kind != HandleKind.MethodDefinition)
                        continue;
                    for (int k = n + 1; k < il.Length && k <= n + 4; k++)
                        if (il[k].Op is 0x28 or 0x6F && m.ResolveCallee(il[k].Token).Name is "Interrupts::Attach" or "Board::StartTicks")
                        {
                            roots[new MethodRef(m, (MethodDefinitionHandle)target)] = (true, true);
                            break;
                        }
                }
            }
        return roots;
    }

    (string Alloc, string Wait, string Unseen, List<MethodRef> Callees) Scan(Module m, MethodDefinitionHandle h)
    {
        string alloc = null, wait = null, unseen = null;
        var callees = new List<MethodRef>();
        Instruction[] il = m.Body(h);
        if (il is null)
        {
            // A P/Invoke: malloc and its kind allocate.
            MethodDefinition method = m.Reader.GetMethodDefinition(h);
            if ((method.Attributes & MethodAttributes.PinvokeImpl) != 0)
            {
                string entry = m.Reader.GetString(method.GetImport().Name);
                if (entry.Length == 0)
                    entry = m.Reader.GetString(method.Name);
                if (Allocators.Contains(entry))
                    alloc = entry;
            }
            return (alloc, wait, unseen, callees);
        }
        for (int n = 0; n < il.Length; n++)
        {
            Instruction i = il[n];
            bool throws = n + 1 < il.Length && il[n + 1].Op == 0x7A;
            switch (i.Op)
            {
                case 0x8D: // newarr
                    alloc ??= $"new {m.TypeName(MetadataTokens.EntityHandle(i.Token))}[]";
                    continue;
                case 0x8C: // box
                    alloc ??= $"box {m.TypeName(MetadataTokens.EntityHandle(i.Token))}";
                    continue;
                case 0x29: // calli
                {
                    Callee hook = m.HookCallee(il, n);
                    if (hook is null)
                        unseen ??= "calls a function pointer, code the check can't see";
                    else
                        callees.AddRange(hook.Targets);
                    continue;
                }
                case 0x28 or 0x6F or 0x73: // call, callvirt, newobj
                    break;
                default:
                    continue;
            }
            Callee callee = m.ResolveCallee(i.Token);
            if (throws || (callee.Targets.Count > 0 && callee.Targets.All(t => t.Module.NeverReturns(t.Handle))))
                continue; // a throw's path
            if (i.Op == 0x73 && !IsValueType(m, callee))
                alloc ??= $"new {callee.Name.Split("::")[0]}";
            string name = callee.Name;
            if (name.StartsWith("RuntimeExports::RhpNew", StringComparison.Ordinal) || name.StartsWith("RuntimeExports::NewArray", StringComparison.Ordinal))
                alloc ??= name;
            if (Waits.Contains(name))
                wait ??= name;
            int constrained = n > 0 && il[n - 1].Op == 0xFE16 ? il[n - 1].Token : 0;
            if (m.DirectReason(i.Op, callee, constrained) is { } why)
            {
                // A type parameter's static interface member (a register's
                // FromRaw): one of the analyzed assemblies' implementations,
                // as a handler there only uses their types.
                List<MethodRef> implementations = constrained != 0 && m.IsGenericParameter(constrained) ? Implementations(callee) : null;
                if (implementations is { Count: > 0 })
                    callees.AddRange(implementations);
                else
                    unseen ??= "calls " + why + ", code the check can't see";
                continue;
            }
            callees.AddRange(callee.Targets);
        }
        return (alloc, wait, unseen, callees);
    }

    readonly Dictionary<string, List<MethodRef>> _implementations = new(StringComparer.Ordinal);

    // The static methods implementing an interface's static member, by name:
    // in each type that implements the interface, the method of that name
    // (or the explicit one, Interface<T>.Name).
    List<MethodRef> Implementations(Callee member)
    {
        if (_implementations.TryGetValue(member.Name, out var found))
            return found;
        found = new List<MethodRef>();
        string[] parts = member.Name.Split("::");
        string iface = parts[0], name = parts[1];
        string ifaceShort = iface.Split('`')[0].Split('.')[^1];
        foreach (Module m in _world.Modules)
            foreach (TypeDefinitionHandle th in m.Reader.TypeDefinitions)
            {
                TypeDefinition type = m.Reader.GetTypeDefinition(th);
                bool implements = false;
                foreach (InterfaceImplementationHandle ih in type.GetInterfaceImplementations())
                {
                    string implemented = m.TypeName(m.Reader.GetInterfaceImplementation(ih).Interface);
                    if (implemented.Split('<')[0].Split('`')[0].Split('.')[^1] == ifaceShort)
                        implements = true;
                }
                if (!implements)
                    continue;
                foreach (MethodDefinitionHandle mh in type.GetMethods())
                {
                    string method = m.Reader.GetString(m.Reader.GetMethodDefinition(mh).Name);
                    if (method == name || method.EndsWith("." + name, StringComparison.Ordinal))
                        found.Add(new MethodRef(m, mh));
                }
            }
        _implementations[member.Name] = found;
        return found;
    }

    // Whether a constructor is a value type's (newobj of a struct allocates nothing).
    static bool IsValueType(Module m, Callee ctor)
    {
        foreach (MethodRef t in ctor.Targets)
        {
            MetadataReader r = t.Module.Reader;
            TypeDefinition type = r.GetTypeDefinition(r.GetMethodDefinition(t.Handle).GetDeclaringType());
            if (type.BaseType.IsNil)
                return false;
            string baseName = t.Module.TypeName(type.BaseType);
            return baseName is "System.ValueType" or "System.Enum";
        }
        return false;
    }
}
