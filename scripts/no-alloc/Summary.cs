// The summary the SDK's warning ZERO027 reads (build.sh --sdk-payload writes
// it into the package): for each method a program can call in zerocore,
// lib/ and the F# libraries, whether it may allocate, may wait for a lock,
// or is a member whose code a call can't know (an interface's, an
// overridable one, a delegate's Invoke), with the chain that shows why.
//
// A line: key TAB flags TAB allocation chain TAB wait chain, where key is
// what Sdk/ZeroFSharpNative.cs.txt computes for a member reference:
//
//   Namespace.Outer/Inner::Name(shape)
//
// and shape its Shape(): "g<count>" for a generic method, then the return
// type and each parameter's, classes and structs by namespace and name
// ("System.String"), type parameters as !0 and !!0, pointers, refs and
// arrays as their element code in hex and the type, generic instances as
// <type args>, anything else as its element code. flags: A allocates,
// W may wait, U can't be seen through a callvirt, S a struct's member
// (newobj of its constructor allocates nothing), - none. Then, comma
// separated, the static members it calls on a type parameter, here or in
// what it calls (FromRaw): the SDK follows a program's own type
// argument's implementation of each.

using System.Reflection;
using System.Reflection.Metadata;
using System.Text;

sealed partial class NoAlloc
{
    public List<string> Summary()
    {
        Analyze();
        // The type parameter members each method reaches.
        var members = new Dictionary<MethodRef, HashSet<string>>();
        foreach (var (at, d) in _direct)
            if (d.TypeParameterMembers is not null)
                members[at] = new HashSet<string>(d.TypeParameterMembers, StringComparer.Ordinal);
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (var (at, d) in _direct)
                foreach (MethodRef c in d.Callees.Concat(d.ThrowCallees))
                    if (!c.Equals(at) && members.TryGetValue(c, out HashSet<string> theirs))
                    {
                        if (!members.TryGetValue(at, out HashSet<string> mine))
                            members[at] = mine = new HashSet<string>(StringComparer.Ordinal);
                        foreach (string name in theirs)
                            changed |= mine.Add(name);
                    }
        }
        var lines = new List<string>();
        foreach (Module m in _world.Modules)
            foreach (TypeDefinitionHandle th in m.Reader.TypeDefinitions)
            {
                if (!Visible(m.Reader, th))
                    continue;
                string type = TypeKey(m.Reader, th);
                TypeDefinition definition = m.Reader.GetTypeDefinition(th);
                bool isStruct = !definition.BaseType.IsNil && m.TypeName(definition.BaseType) is "System.ValueType" or "System.Enum";
                foreach (MethodDefinitionHandle mh in m.Reader.GetTypeDefinition(th).GetMethods())
                {
                    MethodDefinition method = m.Reader.GetMethodDefinition(mh);
                    var access = method.Attributes & MethodAttributes.MemberAccessMask;
                    if (access is not (MethodAttributes.Public or MethodAttributes.Family or MethodAttributes.FamORAssem))
                        continue;
                    var at = new MethodRef(m, mh);
                    bool allocates = _allocates.ContainsKey(at), waits = _waits.ContainsKey(at);
                    var callee = new Callee { Name = m.MethodName(mh) };
                    callee.Targets.Add(at);
                    bool unseen = m.DirectReason(0x6F, callee, 0) is not null;
                    string flags = (allocates ? "A" : "") + (waits ? "W" : "") + (unseen ? "U" : "") + (isStruct ? "S" : "");
                    lines.Add(string.Join('\t',
                        type + "::" + m.Reader.GetString(method.Name) + Shape(m.Reader, method.Signature),
                        flags.Length == 0 ? "-" : flags,
                        allocates ? Chain(_allocates, at) : "",
                        waits ? Chain(_waits, at) : "",
                        members.TryGetValue(at, out HashSet<string> reached) ? string.Join(',', reached.Order(StringComparer.Ordinal)) : ""));
                }
            }
        lines.Sort(StringComparer.Ordinal);
        return lines;
    }

    // Public, or nested in public types as public or protected.
    static bool Visible(MetadataReader r, TypeDefinitionHandle th)
    {
        TypeDefinition t = r.GetTypeDefinition(th);
        var visibility = t.Attributes & TypeAttributes.VisibilityMask;
        if (!t.IsNested)
            return visibility == TypeAttributes.Public;
        return visibility is TypeAttributes.NestedPublic or TypeAttributes.NestedFamily or TypeAttributes.NestedFamORAssem
            && Visible(r, t.GetDeclaringType());
    }

    // Namespace.Outer/Inner: the namespace is the outermost type's.
    static string TypeKey(MetadataReader r, TypeDefinitionHandle th)
    {
        var path = new List<string>();
        TypeDefinition t = r.GetTypeDefinition(th);
        while (true)
        {
            path.Insert(0, r.GetString(t.Name));
            if (!t.IsNested)
                break;
            t = r.GetTypeDefinition(t.GetDeclaringType());
        }
        return r.GetString(t.Namespace) + "." + string.Join("/", path);
    }

    // As Shape in Sdk/ZeroFSharpNative.cs.txt, byte for byte.
    static string Shape(MetadataReader r, BlobHandle signature)
    {
        BlobReader blob = r.GetBlobReader(signature);
        int convention = blob.ReadByte();
        var shape = new StringBuilder();
        if ((convention & 0x10) != 0)
            shape.Append('g').Append(blob.ReadCompressedInteger());
        int parameters = blob.ReadCompressedInteger();
        for (int i = 0; i <= parameters; i++)
        {
            shape.Append(i == 0 ? "(" : ",");
            TypeShape(r, ref blob, shape);
        }
        return shape.Append(')').ToString();
    }

    static void TypeShape(MetadataReader r, ref BlobReader blob, StringBuilder shape)
    {
        int element = blob.ReadByte();
        switch (element)
        {
            case 0x11: case 0x12: // VALUETYPE, CLASS
                shape.Append(TypeName(r, blob.ReadTypeHandle()));
                return;
            case 0x13: case 0x1E: // VAR, MVAR
                shape.Append(element == 0x13 ? "!" : "!!").Append(blob.ReadCompressedInteger());
                return;
            case 0x0F: case 0x10: case 0x1D: case 0x45: // PTR, BYREF, SZARRAY, PINNED
                shape.Append(element.ToString("x2")).Append(' ');
                TypeShape(r, ref blob, shape);
                return;
            case 0x1F: case 0x20: // a custom modifier: not part of the shape
                blob.ReadTypeHandle();
                TypeShape(r, ref blob, shape);
                return;
            case 0x15: // GENERICINST: the type, then its arguments
            {
                shape.Append('<');
                TypeShape(r, ref blob, shape);
                int count = blob.ReadCompressedInteger();
                for (int i = 0; i < count; i++)
                {
                    shape.Append(' ');
                    TypeShape(r, ref blob, shape);
                }
                shape.Append('>');
                return;
            }
            default: // a primitive, or an array or function pointer: its kind
                SkipRest(ref blob, element);
                shape.Append(element.ToString("x2"));
                return;
        }
    }

    // What follows an element code already read (II.23.2.12).
    static void SkipRest(ref BlobReader blob, int element)
    {
        switch (element)
        {
            case 0x14: // ARRAY: type, rank, sizes, lower bounds
            {
                SkipType(ref blob);
                blob.ReadCompressedInteger();
                int sizes = blob.ReadCompressedInteger();
                for (int k = 0; k < sizes; k++)
                    blob.ReadCompressedInteger();
                int bounds = blob.ReadCompressedInteger();
                for (int k = 0; k < bounds; k++)
                    blob.ReadCompressedSignedInteger();
                return;
            }
            case 0x1B: // FNPTR: a method signature
            {
                int header = blob.ReadByte();
                if ((header & 0x10) != 0)
                    blob.ReadCompressedInteger();
                int parameters = blob.ReadCompressedInteger();
                SkipType(ref blob);
                for (int k = 0; k < parameters; k++)
                {
                    if (blob.RemainingBytes > 0 && blob.ReadByte() is var b && b != 0x41)
                        blob.Offset--;
                    SkipType(ref blob);
                }
                return;
            }
        }
    }

    static void SkipType(ref BlobReader blob)
    {
        int element = blob.ReadByte();
        switch (element)
        {
            case 0x11: case 0x12: case 0x1F: case 0x20:
                blob.ReadTypeHandle();
                if (element is 0x1F or 0x20)
                    SkipType(ref blob);
                return;
            case 0x13: case 0x1E:
                blob.ReadCompressedInteger();
                return;
            case 0x0F: case 0x10: case 0x1D: case 0x45:
                SkipType(ref blob);
                return;
            case 0x15:
            {
                SkipType(ref blob);
                int count = blob.ReadCompressedInteger();
                for (int k = 0; k < count; k++)
                    SkipType(ref blob);
                return;
            }
            default:
                SkipRest(ref blob, element);
                return;
        }
    }

    // A TypeDef's or TypeRef's namespace and name, as TypeDefOrRefName does.
    static string TypeName(MetadataReader r, EntityHandle handle) => handle.Kind switch
    {
        HandleKind.TypeDefinition => r.GetString(r.GetTypeDefinition((TypeDefinitionHandle)handle).Namespace) + "." + r.GetString(r.GetTypeDefinition((TypeDefinitionHandle)handle).Name),
        HandleKind.TypeReference => r.GetString(r.GetTypeReference((TypeReferenceHandle)handle).Namespace) + "." + r.GetString(r.GetTypeReference((TypeReferenceHandle)handle).Name),
        _ => "?",
    };
}
