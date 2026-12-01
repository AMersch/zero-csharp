#!/usr/bin/env bash
# Checks lib/'s XmlWriter, XmlReader and LINQ to XML against .NET's: builds
# lib/XmlWriter.cs, XmlReader.cs, XmlReaderImpl.cs and XDocument.cs into an ordinary .NET
# program (in a namespace of its own) with Program.cs, which makes random
# sequences of writer calls and random documents to read, right and wrong,
# with random settings, on both, and compares the text written, everything
# the reader says, and the type and message of each exception.
#
# Usage:  scripts/xml-check/check-xml.sh [iterations] [seed]
#         (default 20000 iterations; seed 12345)
# Needs:  the .NET 11 SDK (or newer): the messages are .NET 11's.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

cp "$here/Program.cs" "$work/"
for f in XmlWriter XmlReader XmlReaderImpl; do
    perl -pe 's/^namespace System\.Xml$/namespace ZeroXml/' "$root/lib/$f.cs" > "$work/$f.cs"
done
perl -pe 's/^namespace System\.Xml\.Linq$/namespace ZeroXml.Linq/' "$root/lib/XDocument.cs" > "$work/XDocument.cs"
# Zero mode's ObjectAllocator.Lasting(), which XNamespace's tables use, as a no-op.
cat > "$work/Shims.cs" <<'EOT'
namespace System.Runtime
{
    internal static class ObjectAllocator
    {
        internal struct LastingScope : IDisposable { public void Dispose() { } }
        internal static LastingScope Lasting() => default;
    }
}
EOT
# The LINQ to XML check, twice: over .NET's and over lib/'s.
perl -pe 's/LINQ_NS/System.Xml.Linq/; s/XML_NS/System.Xml/; s/LinqCheckTWIN/LinqCheckNet/' "$here/LinqCheck.template.cs" > "$work/LinqCheckNet.cs"
perl -pe 's/LINQ_NS/ZeroXml.Linq/; s/XML_NS/ZeroXml/; s/LinqCheckTWIN/LinqCheckZero/' "$here/LinqCheck.template.cs" > "$work/LinqCheckZero.cs"
cat > "$work/check.csproj" <<'EOT'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0</TargetFramework>
    <Nullable>disable</Nullable>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <ImplicitUsings>disable</ImplicitUsings>
    <InvariantGlobalization>true</InvariantGlobalization>
    <NoWarn>CS8981;CS0162;CS0414;CS0169</NoWarn>
  </PropertyGroup>
</Project>
EOT
dotnet run --project "$work/check.csproj" -c Release -- "${1:-20000}" "${2:-12345}"
