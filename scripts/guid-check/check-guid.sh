#!/usr/bin/env bash
# Checks zerocore's Guid against .NET's: builds zerocore/System/Guid.cs into
# an ordinary .NET program with Program.cs, which compares every member on
# random and edge values, and parses valid, mutated and junk strings (UTF-16
# and UTF-8) with every Parse method, comparing the value, or the exception's
# type and message.
#
# Usage:  scripts/guid-check/check-guid.sh [iterations] [seed]
#         (default 200000 iterations; seed 12345)
# Needs:  the .NET 11 SDK.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

cp "$here/Program.cs" "$root/scripts/zerocore-shims.cs" "$work/"
# In a namespace of its own, so it can't reach .NET's internals by name, with
# the C library found by name and .NET's way to fill a new string.
perl -pe 'print "using System;\n" if $. == 1;
          s/^namespace System$/namespace ZeroTest/;
          s/DllImport\("\*"\)/DllImport("libc")/;
          s/string\.Allocate\(/new string((char)0, /;
          s/ref result\.FirstChar/ref MemoryMarshal.GetReference(result.AsSpan())/' \
    "$root/zerocore/System/Guid.cs" > "$work/Guid.cs"
cat > "$work/check.csproj" <<'EOT'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0</TargetFramework>
    <Nullable>disable</Nullable>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <ImplicitUsings>disable</ImplicitUsings>
    <InvariantGlobalization>true</InvariantGlobalization>
  </PropertyGroup>
</Project>
EOT
dotnet run --project "$work/check.csproj" -c Release -- "${1:-200000}" "${2:-12345}"
