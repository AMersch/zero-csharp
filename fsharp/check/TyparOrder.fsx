// Compares the order of each function's type parameters in our FSharp.Core
// with the standard one's (the .NET SDK's own FSharp.Core.dll).
//
// Usage: dotnet fsi TyparOrder.fsx <standard FSharp.Core.dll> <our FSharp.Core.dll>
//
// The order is what a call like Array.fold<int, string> binds its type
// arguments to. We declare type parameters explicitly (see TypeArgs.fs), and
// the standard FSharp.Core's order is not always the order of appearance:
// Array.fold is <'T, 'State>, though 'State comes first in its type. Only
// metadata is read, so the two assemblies needn't load. A method whose
// parameters have other names (Map's 'a, 'b, copied from dotnet/fsharp) can't
// be compared this way and is skipped.
open System.IO
open System.Reflection.Metadata
open System.Reflection.PortableExecutable

let genericMethods (path: string) =
    use pe = new PEReader(File.OpenRead path)
    let md = pe.GetMetadataReader()
    let rec typeName (t: TypeDefinition) =
        let name = md.GetString t.Name
        if t.IsNested then typeName (md.GetTypeDefinition(t.GetDeclaringType())) + "." + name
        else md.GetString t.Namespace + "." + name
    [ for th in md.TypeDefinitions do
        let t = md.GetTypeDefinition th
        for mh in t.GetMethods() do
            let m = md.GetMethodDefinition mh
            let typars = [ for g in m.GetGenericParameters() -> md.GetString (md.GetGenericParameter g).Name ]
            if not typars.IsEmpty then
                yield typeName t + "." + md.GetString m.Name, typars ]
    |> Map.ofList

let standard = genericMethods fsi.CommandLineArgs.[1]
let ours = genericMethods fsi.CommandLineArgs.[2]
let wrong =
    [ for KeyValue(name, typars) in ours do
        match standard.TryFind name with
        | Some s when s <> typars && List.sort s = List.sort typars ->
            yield sprintf "  %s: ours <%s>, standard <%s>" name (String.concat ", " typars) (String.concat ", " s)
        | _ -> () ]
if not wrong.IsEmpty then
    eprintfn "Type parameters in another order than the standard FSharp.Core's:"
    for w in wrong do eprintfn "%s" w
    exit 1
