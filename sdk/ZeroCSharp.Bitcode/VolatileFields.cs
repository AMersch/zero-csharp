// zero-bitcode check-volatile ASSEMBLY.dll...: refuses `volatile` fields
// (C#'s `volatile`, F#'s [<VolatileField>]) in programs for a target whose
// interrupt handlers are written in C#.
//
// NativeAOT-LLVM's code generator drops the `volatile` of a field access: a
// loop waiting for a handler to set a volatile flag reads it once and spins
// for ever. Volatile.Read and Volatile.Write are right there (zerocore's
// INTERRUPTS build, zero-bitcode arm-ir), so the build stops and says to use
// them, until the code generator is fixed.
//
// A volatile field is one whose signature carries modreq(IsVolatile).
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace ZeroBitcode;

static class VolatileFields
{
    public static void Check(IEnumerable<string> assemblies)
    {
        var found = new List<string>();
        foreach (string path in assemblies)
            found.AddRange(Find(path));
        if (found.Count == 0)
            return;
        throw new ToolFailure("zero-bitcode",
            "error ZERO019: `volatile` fields don't work on this target yet: the compiler drops the keyword, so a loop "
            + "waiting for an interrupt handler would never see the change. Make the field plain and read and write it "
            + "with System.Threading.Volatile.Read and Volatile.Write instead.\n  "
            + string.Join("\n  ", found));
    }

    static IEnumerable<string> Find(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
            yield break;
        MetadataReader md = pe.GetMetadataReader();
        foreach (TypeDefinitionHandle typeHandle in md.TypeDefinitions)
        {
            TypeDefinition type = md.GetTypeDefinition(typeHandle);
            foreach (FieldDefinitionHandle fieldHandle in type.GetFields())
            {
                FieldDefinition field = md.GetFieldDefinition(fieldHandle);
                if (IsVolatile(md, md.GetBlobReader(field.Signature)))
                    yield return $"{Path.GetFileName(path)}: {TypeName(md, type)}.{md.GetString(field.Name)}";
            }
        }
    }

    // FIELD (0x06), then any custom modifiers: CMOD_REQD (0x1f) or CMOD_OPT
    // (0x20), each followed by a TypeDefOrRef coded index.
    static bool IsVolatile(MetadataReader md, BlobReader blob)
    {
        if (blob.ReadByte() != 0x06)
            return false;
        while (blob.RemainingBytes > 0)
        {
            byte kind = blob.ReadByte();
            if (kind != 0x1f && kind != 0x20)
                return false;
            EntityHandle modifier = blob.ReadTypeHandle();
            if (kind == 0x1f && ModifierName(md, modifier) == "System.Runtime.CompilerServices.IsVolatile")
                return true;
        }
        return false;
    }

    static string ModifierName(MetadataReader md, EntityHandle handle) => handle.Kind switch
    {
        HandleKind.TypeReference => Qualified(md, md.GetTypeReference((TypeReferenceHandle)handle).Namespace,
            md.GetTypeReference((TypeReferenceHandle)handle).Name),
        HandleKind.TypeDefinition => TypeName(md, md.GetTypeDefinition((TypeDefinitionHandle)handle)),
        _ => "",
    };

    static string TypeName(MetadataReader md, TypeDefinition type) => Qualified(md, type.Namespace, type.Name);

    static string Qualified(MetadataReader md, StringHandle ns, StringHandle name) =>
        ns.IsNil || md.GetString(ns).Length == 0 ? md.GetString(name) : md.GetString(ns) + "." + md.GetString(name);
}
