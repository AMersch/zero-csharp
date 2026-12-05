#!/usr/bin/env bash
# Reports catch blocks in zerocore and lib/ as compiled for zero mode, where
# they never run (a throw jumps back to Catch.Run or ends the program). See
# Program.cs for why, allowed.txt for the exceptions.
#
# Usage:  scripts/dead-catches/check.sh [bin]   (default: bin, after ./build.sh)
# Needs:  the .NET 10 SDK (or newer).
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
bin=${1:-$root/bin}
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# Built outside the repository: its Directory.Build.props makes every
# project a zero-mode one.
cp "$here"/*.cs "$work/"
cat > "$work/DeadCatches.csproj" <<'PROJ'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>disable</Nullable>
    <RollForward>Major</RollForward>
  </PropertyGroup>
</Project>
PROJ
dotnet build "$work" -c Release -o "$work/out" -v quiet -nologo > "$work/build.log" 2>&1 || { cat "$work/build.log"; exit 2; }
dotnet "$work/out/DeadCatches.dll" "$here/allowed.txt" \
    "$bin/System.Private.CoreLib.dll" "$bin/BflatLib.dll"
