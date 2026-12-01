#!/usr/bin/env bash
# Checks lib/'s XmlWriter and XmlReader against .NET's System.Xml: builds
# lib/XmlWriter.cs, XmlReader.cs and XmlReaderImpl.cs into an ordinary .NET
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
