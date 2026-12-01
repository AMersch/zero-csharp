#!/usr/bin/env bash
# Checks zerocore's Math additions, Complex, vectors, matrices, Quaternion and
# Plane against .NET's: builds those sources, moved into namespace ZeroTest
# (with Platform's C math functions mapped to .NET's), into an ordinary .NET
# program with Program.cs, which runs both on random and edge values and
# reports the largest difference per operation. This tests the algorithms;
# ./test.sh runs samples/Numerics.cs on each target's own math library.
#
# Usage:  scripts/numerics-fuzz/fuzz-numerics.sh [iterations] [seed]
#         (default 200000 iterations; seed 12345)
# Needs:  the .NET 10 SDK (or newer).
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

cp "$here/Program.cs" "$work/"
for source in "$root/zerocore/System/Math.cs" "$root"/zerocore/System/Numerics/{Complex,Vector2,Vector3,Vector4,Matrix3x2,Matrix4x4,Quaternion,Plane}.cs; do
    # [Intrinsic] is internal to .NET's library; the namespace keeps the
    # types apart from .NET's own.
    perl -pe 'print "using System;\n" if $. == 1; s/^namespace System(\.Numerics)?$/namespace ZeroTest/; s/^\s*\[Intrinsic\]\s*$//' \
        "$source" > "$work/$(basename "$source")"
done
cp "$root/scripts/zerocore-math-shims.cs" "$work/"
cat > "$work/fuzz.csproj" <<'PROJ'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>disable</Nullable>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <ImplicitUsings>disable</ImplicitUsings>
    <NoWarn>CS1718;CS0660;CS0661</NoWarn>
  </PropertyGroup>
</Project>
PROJ
dotnet run --project "$work/fuzz.csproj" -c Release -- "${1:-200000}" "${2:-12345}"
