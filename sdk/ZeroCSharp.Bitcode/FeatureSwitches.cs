// zero-bitcode feature-switches OUT ASSEMBLY.dll...: the names of the
// [FeatureSwitchDefinition] attributes in the assemblies, one per line, for
// the SDK's check of ZeroNativeSource Feature names (ZERO024).
//
// A ZeroNativeSource's Feature turns its switch on; the C# that calls the
// source checks a property marked [FeatureSwitchDefinition("Name")]. When the
// two names differ, nothing turns on: ILC leaves the call out, the linker
// the source's routines, and the program runs the C# fallback without a word.
// Checking the names (and not what the link kept) leaves a routine that a
// program doesn't call, a library's say, out without an error.
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace ZeroBitcode;

static class FeatureSwitches
{
    const string Attribute = "System.Diagnostics.CodeAnalysis.FeatureSwitchDefinitionAttribute";

    public static void Run(string[] args)
    {
        if (args.Length < 1)
            throw Tools.Fail("usage: feature-switches OUT ASSEMBLY.dll...");
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string path in args[1..])
            if (File.Exists(path))
                names.UnionWith(Find(path));
        Files.WriteText(args[0], string.Concat(names.Select(name => name + "\n")));
    }

    static IEnumerable<string> Find(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
            return [];
        MetadataReader md = pe.GetMetadataReader();
        var found = new List<string>();
        foreach (CustomAttributeHandle handle in md.CustomAttributes)
        {
            CustomAttribute attribute = md.GetCustomAttribute(handle);
            if (AttributeType(md, attribute.Constructor) != Attribute)
                continue;
            // Prolog 0x0001, then the name as a SerString.
            BlobReader value = md.GetBlobReader(attribute.Value);
            if (value.Length >= 2 && value.ReadUInt16() == 1 && value.ReadSerializedString() is string name)
                found.Add(name);
        }
        return found;
    }

    static string AttributeType(MetadataReader md, EntityHandle constructor)
    {
        EntityHandle type = constructor.Kind switch
        {
            HandleKind.MemberReference => md.GetMemberReference((MemberReferenceHandle)constructor).Parent,
            HandleKind.MethodDefinition => md.GetMethodDefinition((MethodDefinitionHandle)constructor).GetDeclaringType(),
            _ => default,
        };
        return type.Kind switch
        {
            HandleKind.TypeReference => Qualified(md, md.GetTypeReference((TypeReferenceHandle)type).Namespace,
                md.GetTypeReference((TypeReferenceHandle)type).Name),
            HandleKind.TypeDefinition => Qualified(md, md.GetTypeDefinition((TypeDefinitionHandle)type).Namespace,
                md.GetTypeDefinition((TypeDefinitionHandle)type).Name),
            _ => "",
        };
    }

    static string Qualified(MetadataReader md, StringHandle ns, StringHandle name) =>
        ns.IsNil || md.GetString(ns).Length == 0 ? md.GetString(name) : md.GetString(ns) + "." + md.GetString(name);
}
