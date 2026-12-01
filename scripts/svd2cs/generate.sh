#!/usr/bin/env bash
# Writes lib/Rp2350Registers.cs from the RP2350's SVD file, the pico-sdk's
# (pinned below by version and sha256), with svd2cs (Program.cs here): see
# lib/Registers.cs for what the generated types are.
#
# Usage:  scripts/svd2cs/generate.sh [OUT.cs [--checks CHECKS.cs]]
#         (default: lib/Rp2350Registers.cs; --checks: the list check.sh uses)
# Needs:  the .NET 10 SDK (or newer), curl.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
out=${1:-$root/lib/Rp2350Registers.cs}
[ $# -gt 0 ] && shift

SDK_VERSION=2.3.1
SVD_URL=https://raw.githubusercontent.com/raspberrypi/pico-sdk/$SDK_VERSION/src/rp2350/hardware_regs/RP2350.svd
SVD_SHA256=e75578fbc6aee06ddf875fd2fe71d7ab59fc19fb406c7eed58849a6c8cf491fd

cache=$root/tools/svd
svd=$cache/RP2350-$SDK_VERSION.svd
if [ ! -f "$svd" ]; then
    mkdir -p "$cache"
    curl -sfL "$SVD_URL" -o "$svd.part"
    mv "$svd.part" "$svd"
fi
actual=$(shasum -a 256 "$svd" | cut -d' ' -f1)
if [ "$actual" != "$SVD_SHA256" ]; then
    echo "svd2cs: $svd has sha256 $actual, not $SVD_SHA256" >&2
    exit 1
fi

# Built outside the repository: its Directory.Build.props makes every
# project a zero-mode one.
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cp "$here/Program.cs" "$work/"
cat > "$work/Svd2Cs.csproj" <<'PROJ'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <RollForward>Major</RollForward>
  </PropertyGroup>
</Project>
PROJ
dotnet run --project "$work/Svd2Cs.csproj" -v q -- "$svd" "$out" Rp2350 --fixes rp2350 "$@"
