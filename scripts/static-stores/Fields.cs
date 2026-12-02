// Finds instance fields that zerocore and lib/ fill with a new object after
// the object was made: a cache filled on first use, or an array replaced by
// a bigger one. The instance version of the static check in Program.cs.
//
// Why: inside an object scope (lib/Arena.cs: AllocateObjectsHere,
// OpenObjectScope) every `new` goes to the scope's arena. An object made
// outside the scope (a certificate, a socket, a heap collection) that makes
// something the first time it is used inside one, and keeps it in a field,
// is left pointing at memory the scope frees when it ends:
//
//   var cert = ...;                       // on the heap, lives for good
//   using (arena.AllocateObjectsHere())
//       cert.GetRSAPublicKey();           // _rsa = RSA.Create(): in the arena
//   cert.GetRSAPublicKey();               // _rsa points at freed memory
//
// The fix is to make the object where its owner lives: in the constructor,
// or under the owner's home allocator (CollectionMemory.NewArray: the
// allocator noted when the owner was made, zerocore/System/Collections/
// Generic/CollectionMemory.cs), or under ObjectAllocator.Lasting() when the
// owner lives for good.
//
// The rule, on each `stfld` (and Interlocked.Exchange/CompareExchange,
// Volatile.Write, stind.ref or stobj through `ldflda`) in an instance method:
//
//   receiver  `this` (stores into other objects aren't followed)
//   field     an instance field that can hold a reference
//   value     newobj of a class, newarr, box, or what a call returned that
//             may be an object (a class, an array, a string, a type
//             parameter: Func<T>.Invoke in a Lazy<object>)
//   method    not a constructor or the creation path (private and assembly
//             methods of the type only constructors call), not a method that
//             calls ObjectAllocator.Lasting/Set or CollectionHome.Enter, nor
//             one only such methods call; not in an async method's or
//             iterator's state machine (<X>d__N: its fields are the method's
//             locals, made by the call that runs it)
//   call      not to a method that routes itself as above (CollectionMemory.
//             NewArray), not a property getter (get_*), and not given one of
//             this method's object arguments: a copy of a value passed in is
//             made where the caller is, as the value itself was
//
// Not reported: arguments (the caller decides where they live), null,
// string literals, values loaded from fields, structs made with newobj.
//
//   List.Capacity = n   _items = CollectionMemory.NewArray(n, _home)  fine
//   BitArray.Length = n m_array = new int[count]                      reported
//   cert.Subject        _subject ??= DistinguishedName.Format(...)    reported
//
// The check follows values through the evaluation stack and locals within
// one method, over its basic blocks until nothing changes: where two ways
// meet (`v = b ? new X() : null`), a new object from either one is kept.
// It doesn't follow calls, so a call result may be an object that already
// existed. It can't tell an owner that lives for one call from one
// that lives for good: allowed-fields.txt says which, one line each, with
// the reason after " # ".

using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

sealed partial class Module
{
    enum Kind { Other, This, Arg, Null, Str, New, Call, Routed, Load, FieldAddr }

    // What a stack slot or a local holds, as far as the check knows.
    readonly record struct Val(Kind Kind, string What = null, int Token = 0, bool OnThis = false);

    // Parameter count, whether it takes `this`, whether it returns
    // something, and whether that may be an object (a class, an array, a
    // string, or a type parameter, which may be any of those).
    (int Params, bool HasThis, bool Returns, bool ReturnsObject) Signature(EntityHandle handle, Dictionary<string, (Module, TypeDefinitionHandle)> types)
    {
        BlobHandle blob;
        switch (handle.Kind)
        {
            case HandleKind.MethodDefinition:
                blob = Reader.GetMethodDefinition((MethodDefinitionHandle)handle).Signature;
                break;
            case HandleKind.MemberReference:
                blob = Reader.GetMemberReference((MemberReferenceHandle)handle).Signature;
                break;
            case HandleKind.MethodSpecification:
                return Signature(Reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method, types);
            case HandleKind.StandaloneSignature:
                blob = Reader.GetStandaloneSignature((StandaloneSignatureHandle)handle).Signature;
                break;
            default:
                return (0, false, false, false);
        }
        BlobReader r = Reader.GetBlobReader(blob);
        SignatureHeader header = r.ReadSignatureHeader();
        if (header.IsGeneric)
            r.ReadCompressedInteger();
        int count = r.ReadCompressedInteger();
        var code = r.ReadSignatureTypeCode();
        while (code is SignatureTypeCode.RequiredModifier or SignatureTypeCode.OptionalModifier)
        {
            r.ReadTypeHandle();
            code = r.ReadSignatureTypeCode();
        }
        bool isObject = code switch
        {
            SignatureTypeCode.String or SignatureTypeCode.Object or SignatureTypeCode.SZArray or SignatureTypeCode.Array => true,
            SignatureTypeCode.TypeHandle => !IsValueType(r.ReadTypeHandle(), types, out _),
            SignatureTypeCode.GenericTypeInstance => r.ReadCompressedInteger() == 0x12,
            // A type parameter (Func<T>.Invoke's T) may be a class: Lazy<object>.
            SignatureTypeCode.GenericTypeParameter or SignatureTypeCode.GenericMethodParameter => true,
            _ => false, // value types, pointers
        };
        return (count, header.IsInstance, code != SignatureTypeCode.Void, isObject);
    }

    // The type a method belongs to.
    EntityHandle MethodParent(EntityHandle handle) => handle.Kind switch
    {
        HandleKind.MethodDefinition => Reader.GetMethodDefinition((MethodDefinitionHandle)handle).GetDeclaringType(),
        HandleKind.MemberReference => Reader.GetMemberReference((MemberReferenceHandle)handle).Parent,
        HandleKind.MethodSpecification => MethodParent(Reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method),
        _ => default,
    };

    MethodDefinitionHandle Definition(int token)
    {
        EntityHandle target = MetadataTokens.EntityHandle(token);
        if (target.Kind == HandleKind.MethodSpecification)
            target = Reader.GetMethodSpecification((MethodSpecificationHandle)target).Method;
        return target.Kind == HandleKind.MethodDefinition ? (MethodDefinitionHandle)target : default;
    }

    // Calls that set where this thread's objects come from: a method making
    // them routes its own allocations, to its owner's home or for good.
    bool SetsAllocator(Instruction i) => IsCall(i) && Method(i.Token) is
        ("System.Runtime.ObjectAllocator", "Lasting" or "Set")
        or ("System.Collections.Generic.CollectionHome", "Enter");

    public void CheckFields(Dictionary<string, (Module, TypeDefinitionHandle)> types, SortedDictionary<string, string> found, HashSet<string> seen)
    {
        var bodies = new Dictionary<MethodDefinitionHandle, (List<Instruction> Il, ImmutableArray<ExceptionRegion> Regions)>();
        foreach (MethodDefinitionHandle mh in Reader.MethodDefinitions)
        {
            MethodDefinition method = Reader.GetMethodDefinition(mh);
            if (method.RelativeVirtualAddress != 0)
            {
                MethodBodyBlock body = _pe.GetMethodBody(method.RelativeVirtualAddress);
                bodies[mh] = (Decode(body.GetILBytes()), body.ExceptionRegions);
            }
        }

        // Who calls what (a delegate made from a method counts as a call).
        var callers = new Dictionary<MethodDefinitionHandle, List<MethodDefinitionHandle>>();
        var delegates = new HashSet<MethodDefinitionHandle>();
        var routed = new HashSet<MethodDefinitionHandle>();
        var creating = new HashSet<MethodDefinitionHandle>();
        foreach (var (mh, b) in bodies)
        {
            if (b.Il.Any(SetsAllocator))
                routed.Add(mh);
            if (Reader.GetString(Reader.GetMethodDefinition(mh).Name) == ".ctor")
                creating.Add(mh);
            foreach (Instruction i in b.Il)
            {
                if (!IsCall(i) && i.Op != 0xFE06 && i.Op != 0xFE07)
                    continue;
                MethodDefinitionHandle callee = Definition(i.Token);
                if (callee.IsNil)
                    continue;
                if (i.Op is 0xFE06 or 0xFE07)
                    delegates.Add(callee);
                if (!callers.TryGetValue(callee, out var list))
                    callers[callee] = list = new();
                list.Add(mh);
            }
        }
        // Routed: also private and assembly methods only routed ones call.
        // The creation path: constructors, then private and assembly instance
        // methods of the same type that only those call.
        Close(routed, callers, delegates, sameType: false);
        Close(creating, callers, delegates, sameType: true);

        foreach (var (mh, b) in bodies)
        {
            MethodDefinition method = Reader.GetMethodDefinition(mh);
            if ((method.Attributes & System.Reflection.MethodAttributes.Static) != 0)
                continue;
            string owner = FullName(method.GetDeclaringType());
            // An async method's or iterator's state machine: its fields are
            // the method's locals, made by the call that runs it.
            if (owner.Contains(">d__", StringComparison.Ordinal))
                continue;
            string where = owner + "::" + Reader.GetString(method.Name);
            bool quiet = creating.Contains(mh) || routed.Contains(mh);
            bool[] objects = method.DecodeSignature(ObjectTypes.Instance, null).ParameterTypes.ToArray();
            foreach (var (field, what) in Stores(b.Il, b.Regions, objects, routed, types))
            {
                string entry = $"{where} -> {field}";
                seen.Add(entry);
                if (!quiet)
                    found.TryAdd(entry, what);
            }
        }
    }

    // Adds, until nothing changes, the private and assembly methods that
    // aren't virtual (nothing outside can call them) and that only methods
    // already in the set call (of the same type, if sameType).
    void Close(HashSet<MethodDefinitionHandle> set, Dictionary<MethodDefinitionHandle, List<MethodDefinitionHandle>> callers,
        HashSet<MethodDefinitionHandle> delegates, bool sameType)
    {
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (var (callee, list) in callers)
            {
                if (set.Contains(callee) || delegates.Contains(callee))
                    continue;
                MethodDefinition def = Reader.GetMethodDefinition(callee);
                var access = def.Attributes & System.Reflection.MethodAttributes.MemberAccessMask;
                if ((def.Attributes & System.Reflection.MethodAttributes.Virtual) != 0
                    || (sameType && (def.Attributes & System.Reflection.MethodAttributes.Static) != 0)
                    || (access != System.Reflection.MethodAttributes.Private && access != System.Reflection.MethodAttributes.Assembly))
                    continue;
                TypeDefinitionHandle owner = def.GetDeclaringType();
                if (list.All(c => set.Contains(c) && (!sameType || Reader.GetMethodDefinition(c).GetDeclaringType() == owner)))
                {
                    set.Add(callee);
                    changed = true;
                }
            }
        }
    }

    // The new objects an instance method stores in its own fields: the
    // field, and what made the object.
    List<(string Field, string What)> Stores(List<Instruction> il, ImmutableArray<ExceptionRegion> regions, bool[] objects,
        HashSet<MethodDefinitionHandle> routed, Dictionary<string, (Module, TypeDefinitionHandle)> types)
    {
        var result = new List<(string, string)>();
        var reported = new HashSet<string>();

        // A worklist over the basic blocks: each block starts from the merge
        // of the states on every edge into it, and is run again when that
        // merge changes. Merging keeps a new object that comes in from any
        // edge (`v = b ? new X() : null; _f = v;`), so the states only grow
        // and the walk ends.
        var index = new Dictionary<int, int>();
        for (int k = 0; k < il.Count; k++)
            index[il[k].Offset] = k;
        var leaders = new HashSet<int> { 0 };
        foreach (Instruction i in il)
        {
            if (i.Op is 0x2B or 0x38 or 0xDD or 0xDE or (>= 0x2C and <= 0x37) or (>= 0x39 and <= 0x44))
                leaders.Add(i.Next + i.Token);
            if (i.Targets != null)
                foreach (int t in i.Targets)
                    leaders.Add(t);
            if (i.Op is (>= 0x2B and <= 0x45) or 0x2A or 0x7A or 0xFE1A or 0xDC or 0xFE11 or 0xDD or 0xDE or 0x27)
                leaders.Add(i.Next);
        }
        var entry = new Dictionary<int, State>();
        var work = new Queue<int>();
        var queued = new HashSet<int>();
        var visits = new Dictionary<int, int>();
        void Enqueue(int offset)
        {
            if (index.ContainsKey(offset) && queued.Add(offset))
                work.Enqueue(offset);
        }
        // Merges a state into a block's entry; runs the block (again) if it changed.
        void Flow(int offset, List<Val> stackIn, Dictionary<int, Val> localsIn)
        {
            if (!entry.TryGetValue(offset, out State known))
            {
                entry[offset] = new State(new List<Val>(stackIn), new Dictionary<int, Val>(localsIn));
                Enqueue(offset);
            }
            else if (known.Merge(stackIn, localsIn))
                Enqueue(offset);
        }
        foreach (ExceptionRegion region in regions)
        {
            bool takesException = region.Kind is ExceptionRegionKind.Catch or ExceptionRegionKind.Filter;
            leaders.Add(region.HandlerOffset);
            leaders.Add(region.TryOffset);
            Flow(region.HandlerOffset, takesException ? [new Val(Kind.Other)] : [], new());
            if (region.Kind == ExceptionRegionKind.Filter)
            {
                leaders.Add(region.FilterOffset);
                Flow(region.FilterOffset, [new Val(Kind.Other)], new());
            }
        }
        Flow(0, [], new());

        List<Val> stack = null;
        Dictionary<int, Val> locals = null;
        bool reachable = true;

        Val Pop() => stack.Count == 0 ? new Val(Kind.Other) : Pop1();
        Val Pop1()
        {
            Val v = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            return v;
        }
        void PopN(int n) { for (int k = 0; k < n; k++) Pop(); }
        void Push(Val v) => stack.Add(v);
        void Branch(int target) => Flow(target, stack, locals);
        // A handler can start from any point of its try block: what the
        // locals hold there flows into it.
        void IntoHandlers(int offset)
        {
            foreach (ExceptionRegion region in regions)
                if (offset >= region.TryOffset && offset < region.TryOffset + region.TryLength)
                {
                    bool takesException = region.Kind is ExceptionRegionKind.Catch or ExceptionRegionKind.Filter;
                    Flow(region.HandlerOffset, takesException ? [new Val(Kind.Other)] : [], locals);
                    if (region.Kind == ExceptionRegionKind.Filter)
                        Flow(region.FilterOffset, [new Val(Kind.Other)], locals);
                }
        }

        void Report(Val receiver, int fieldToken, Val value)
        {
            if (receiver.Kind != Kind.This || !State.Fresh(value))
                return;
            var field = Field(fieldToken, types);
            if (field is { Static: false, References: true } f && reported.Add($"{f.Owner}::{f.Name}"))
                result.Add(($"{f.Owner}::{f.Name}", value.What));
        }

        while (work.Count > 0)
        {
            int start = work.Dequeue();
            queued.Remove(start);
            // A bound for safety; the merge can't grow forever anyway.
            visits[start] = visits.GetValueOrDefault(start) + 1;
            if (visits[start] > 100)
                continue;
            State from = entry[start];
            stack = new List<Val>(from.Stack);
            locals = new Dictionary<int, Val>(from.Locals);
            reachable = true;
            for (int n = index[start]; n < il.Count; n++)
            {
                Instruction i = il[n];
                if (n != index[start] && leaders.Contains(i.Offset))
                {
                    Branch(i.Offset); // falls through into the next block
                    break;
                }
                if (n == index[start] || i.Op is 0x7D or 0x51 or 0x81 or 0x28 or 0x6F or 0x73)
                    IntoHandlers(i.Offset);
                Step(i);
                if (!reachable)
                    break;
            }
            IntoHandlers(start);
        }
        return result;

        void Step(Instruction i)
        {
            int op = i.Op;
            switch (op)
            {
                case >= 0x02 and <= 0x05: Push(Arg(op - 0x02)); break;            // ldarg.0-3
                case 0x0E: case 0xFE09: Push(Arg(i.Token)); break;               // ldarg(.s)
                case >= 0x06 and <= 0x09: Push(Local(op - 0x06)); break;          // ldloc.0-3
                case 0x11: case 0xFE0C: Push(Local(i.Token)); break;             // ldloc(.s)
                case >= 0x0A and <= 0x0D: locals[op - 0x0A] = Pop(); break;       // stloc.0-3
                case 0x13: case 0xFE0E: locals[i.Token] = Pop(); break;          // stloc(.s)
                case 0x10: case 0xFE0B: Pop(); break;                            // starg
                case 0x0F: case 0x12: case 0xFE0A: case 0xFE0D: Push(new Val(Kind.Other)); break; // ldarga, ldloca
                case 0x14: Push(new Val(Kind.Null)); break;                      // ldnull
                case 0x72: Push(new Val(Kind.Str)); break;                       // ldstr
                case >= 0x15 and <= 0x23: Push(new Val(Kind.Other)); break;       // constants
                case 0x25: { Val v = Pop(); Push(v); Push(v); break; }           // dup
                case 0x26: Pop(); break;                                          // pop
                case 0x28: case 0x6F: case 0x29: case 0x73:                       // call, callvirt, calli, newobj
                {
                    EntityHandle target = MetadataTokens.EntityHandle(i.Token);
                    var (count, hasThis, returns, returnsObject) = Signature(target, types);
                    if (op == 0x29)
                        Pop(); // the function pointer
                    var args = new List<Val>();
                    int take = count + (hasThis && op != 0x73 ? 1 : 0);
                    for (int k = 0; k < take; k++)
                        args.Insert(0, Pop());
                    if (op == 0x73)
                    {
                        EntityHandle parent = MethodParent(target);
                        Push(IsValueType(parent, types, out _) ? new Val(Kind.Other) : new Val(Kind.New, "new " + ParentName(parent)));
                        break;
                    }
                    var (owner, name) = op == 0x29 ? ("?", "calli") : Method(i.Token);
                    // Writes through the address of one of this object's fields.
                    if ((owner, name) is ("System.Threading.Interlocked", "Exchange" or "CompareExchange")
                        or ("System.Threading.Volatile", "Write") && args.Count >= 2
                        && args[0] is { Kind: Kind.FieldAddr, OnThis: true } address)
                        Report(new Val(Kind.This), address.Token, args[1]);
                    if (returns)
                    {
                        // A new object, as far as the check knows, unless the
                        // callee routes its own allocations, it's a property
                        // read, or it's given one of this method's arguments:
                        // a copy of a value passed in is made where the
                        // caller is, as the value itself was.
                        MethodDefinitionHandle def = op == 0x29 ? default : Definition(i.Token);
                        bool fresh = returnsObject && !name.StartsWith("get_", StringComparison.Ordinal)
                            && !args.Skip(hasThis ? 1 : 0).Any(a => a.Kind == Kind.Arg);
                        Push(!def.IsNil && routed.Contains(def) ? new Val(Kind.Routed)
                            : fresh ? new Val(Kind.Call, owner + "::" + name) : new Val(Kind.Other));
                    }
                    break;
                }
                case 0x2A: case 0x7A: case 0xFE1A: case 0xDC: case 0xFE11:     // ret, throw, rethrow, endfinally, endfilter
                    stack.Clear(); reachable = false; break;
                case 0x27: stack.Clear(); reachable = false; break;              // jmp
                case 0x2B: case 0x38:                                             // br
                    Branch(i.Next + i.Token); reachable = false; break;
                case 0xDD: case 0xDE:                                             // leave
                    stack.Clear(); Branch(i.Next + i.Token); reachable = false; break;
                case 0x2C: case 0x2D: case 0x39: case 0x3A:                       // brfalse, brtrue
                    Pop(); Branch(i.Next + i.Token); break;
                case >= 0x2E and <= 0x37: case >= 0x3B and <= 0x44:              // compare and branch
                    PopN(2); Branch(i.Next + i.Token); break;
                case 0x45:                                                         // switch
                    Pop(); foreach (int t in i.Targets) Branch(t); break;
                case >= 0x46 and <= 0x50: case 0x71:                              // ldind, ldobj
                    Pop(); Push(new Val(Kind.Load)); break;
                case 0x51:                                                         // stind.ref
                case 0x81:                                                         // stobj
                {
                    Val value = Pop();
                    Val address = Pop();
                    if (address is { Kind: Kind.FieldAddr, OnThis: true })
                        Report(new Val(Kind.This), address.Token, value);
                    break;
                }
                case >= 0x52 and <= 0x57: case 0xDF: case 0x70: PopN(2); break;   // stind, cpobj
                case >= 0x58 and <= 0x64: case >= 0xD6 and <= 0xDB:             // binary arithmetic
                case >= 0xFE01 and <= 0xFE05:                                     // comparisons
                case 0x8F: case >= 0x90 and <= 0x9A: case 0xA3:                   // ldelema, ldelem
                    PopN(2); Push(new Val(op is 0x8F ? Kind.Other : Kind.Load)); break;
                case 0x65: case 0x66: case >= 0x67 and <= 0x6E: case 0x76:      // neg, not, conv
                case >= 0x82 and <= 0x8B: case >= 0xB3 and <= 0xBA:
                case 0xC2: case 0xC3: case 0xC6: case >= 0xD1 and <= 0xD5: case 0xE0:
                case 0x79: case 0x8E: case 0xFE0F: case 0xFE1D: case 0xFE07:     // unbox, ldlen, localloc, refanytype, ldvirtftn
                    Pop(); Push(new Val(Kind.Other)); break;
                case 0x74: case 0x75: case 0xA5: break;                           // castclass, isinst, unbox.any: same value
                case 0x7B: Pop(); Push(new Val(Kind.Load)); break;                // ldfld
                case 0x7C:                                                         // ldflda
                {
                    Val receiver = Pop();
                    Push(new Val(Kind.FieldAddr, Token: i.Token, OnThis: receiver.Kind == Kind.This));
                    break;
                }
                case 0x7D:                                                         // stfld
                {
                    Val value = Pop();
                    Val receiver = Pop();
                    Report(receiver, i.Token, value);
                    break;
                }
                case 0x7E: Push(new Val(Kind.Load)); break;                       // ldsfld
                case 0x7F: case 0xD0: case 0xFE06: case 0xFE00: case 0xFE1C:      // ldsflda, ldtoken, ldftn, arglist, sizeof
                    Push(new Val(Kind.Other)); break;
                case 0x80: Pop(); break;                                           // stsfld
                case 0x8C: Pop(); Push(new Val(Kind.New, "box")); break;           // box
                case 0x8D: Pop(); Push(new Val(Kind.New, "new array")); break;     // newarr
                case >= 0x9B and <= 0xA2: case 0xA4: PopN(3); break;              // stelem
                case 0xFE15: Pop(); break;                                         // initobj
                case 0xFE17: case 0xFE18: PopN(3); break;                         // cpblk, initblk
                default: break;                                                    // nop, prefixes
            }
        }

        // `this`, or a parameter: one that can hold an object was passed in.
        Val Arg(int n) => n == 0 ? new Val(Kind.This) : n - 1 < objects.Length && objects[n - 1] ? new Val(Kind.Arg) : new Val(Kind.Other);
        Val Local(int n) => locals.TryGetValue(n, out Val v) ? v : new Val(Kind.Other);
    }

    // What the stack and the locals hold where a block starts.
    sealed class State(List<Val> stack, Dictionary<int, Val> locals)
    {
        public readonly List<Val> Stack = stack;
        public readonly Dictionary<int, Val> Locals = locals;

        public static bool Fresh(Val v) => v.Kind is Kind.New or Kind.Call;

        // Two values reaching the same place: the same one, or a new object
        // from either side (the first by name, so the merge is stable), or
        // something unknown.
        static Val Join(Val a, Val b)
        {
            if (a == b)
                return a;
            if (Fresh(a) && Fresh(b))
                return string.CompareOrdinal(a.What, b.What) <= 0 ? a : b;
            if (Fresh(a))
                return a;
            if (Fresh(b))
                return b;
            return new Val(Kind.Other);
        }

        // Adds another way in; true if what the block starts from changed.
        public bool Merge(List<Val> stack, Dictionary<int, Val> locals)
        {
            bool changed = false;
            int depth = Math.Min(Stack.Count, stack.Count); // equal in valid IL
            if (Stack.Count != depth)
            {
                Stack.RemoveRange(depth, Stack.Count - depth);
                changed = true;
            }
            for (int k = 0; k < depth; k++)
            {
                Val v = Join(Stack[k], stack[k]);
                if (v != Stack[k])
                {
                    Stack[k] = v;
                    changed = true;
                }
            }
            foreach (var (slot, value) in locals)
            {
                // A local not set on the other way in holds something unknown.
                Val v = Locals.TryGetValue(slot, out Val old) ? Join(old, value) : Join(new Val(Kind.Other), value);
                if (!Locals.TryGetValue(slot, out old) || v != old)
                {
                    Locals[slot] = v;
                    changed = true;
                }
            }
            foreach (int slot in Locals.Keys.ToList())
                if (!locals.ContainsKey(slot))
                {
                    Val v = Join(Locals[slot], new Val(Kind.Other));
                    if (v != Locals[slot])
                    {
                        Locals[slot] = v;
                        changed = true;
                    }
                }
            return changed;
        }
    }

    // Whether a parameter's type is an object: a class, an array, a string,
    // or a type parameter (which may be one). Structs, pointers and refs aren't.
    sealed class ObjectTypes : ISignatureTypeProvider<bool, object>
    {
        public static readonly ObjectTypes Instance = new();
        public bool GetPrimitiveType(PrimitiveTypeCode code) => code is PrimitiveTypeCode.String or PrimitiveTypeCode.Object;
        public bool GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => rawTypeKind == 0x12;
        public bool GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => rawTypeKind == 0x12;
        public bool GetTypeFromSpecification(MetadataReader reader, object context, TypeSpecificationHandle handle, byte rawTypeKind) => rawTypeKind == 0x12;
        public bool GetSZArrayType(bool element) => true;
        public bool GetArrayType(bool element, ArrayShape shape) => true;
        public bool GetByReferenceType(bool element) => false;
        public bool GetPointerType(bool element) => false;
        public bool GetFunctionPointerType(MethodSignature<bool> signature) => false;
        public bool GetGenericInstantiation(bool generic, ImmutableArray<bool> arguments) => generic;
        public bool GetGenericMethodParameter(object context, int index) => true;
        public bool GetGenericTypeParameter(object context, int index) => true;
        public bool GetModifiedType(bool modifier, bool unmodified, bool isRequired) => unmodified;
        public bool GetPinnedType(bool element) => element;
    }
}
