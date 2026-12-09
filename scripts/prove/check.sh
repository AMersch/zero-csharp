#!/usr/bin/env bash
# Proves the properties in specs/Specs.cs for every input, with Z3: see
# Program.cs for what a spec is and what is checked.
#
# zerocore is built once per way build.sh builds it (build.sh's --all list),
# because fallbacks live under #if WASM, LLP64 and the rest. The host build
# is proved with 32- and 64-bit native ints, the others with their own.
#
# The F# specs (specs-fs/) are built once, against .NET, as "fsharp".
#
# Usage:  scripts/prove/check.sh [spec]   (one spec by name, or all)
# Env:    PROVE_VARIANTS  only these builds ("host c64 fsharp"; default all)
#         PROVE_TIMEOUT   seconds Z3 gets per question (default 300; out of
#                        time counts as a failure)
# Needs:  the .NET 10 SDK (or newer) and z3 on PATH, or in $Z3
#         (pip install z3-solver, brew install z3, apt install z3).
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
z3=${Z3:-$(command -v z3 || true)}
[ -n "$z3" ] || { echo "z3 not found: pip install z3-solver, or set Z3"; exit 2; }
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# Built outside the repository: its Directory.Build.props makes every
# project a zero-mode one.
cp "$here"/Program.cs "$work/"
cat > "$work/Prove.csproj" <<'PROJ'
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

status=0
ran=0
while read -r variant defines widths; do
    case " ${PROVE_VARIANTS:-$variant} " in *" $variant "*) ;; *) continue ;; esac
    [ "$defines" = - ] && defines=
    out=$work/$variant
    dotnet build "$here/specs/Specs.csproj" -o "$out" -v quiet -nologo \
        "-p:DefineConstants=DEBUG%3BTRACE%3BCONTRACTS_FULL${defines:+%3B$defines}" > "$work/specs.log" 2>&1 \
        || { cat "$work/specs.log"; exit 2; }
    echo "== zerocore for $variant${defines:+ ($defines)}"
    ran=$((ran + 1))
    PROVE_ONLY=${1:-} PROVE_WIDTHS=$widths dotnet "$work/out/Prove.dll" "$z3" \
        "$out/System.Private.CoreLib.dll" "$out/Specs.dll" || status=1
done <<'VARIANTS'
host - 32,64
llp64 LLP64 64
wasm WASM%3BWASM_SIMD 32
dos WASM 32
c64 WASM%3BC64%3BMOS6502 32
arm WASM%3BINTERRUPTS%3BNO_MODULE_INITIALIZERS 32
cx16 WASM%3BMOS6502%3BNO_MODULE_INITIALIZERS 32
VARIANTS
# The F# specs, against .NET (no zerocore inside): once, as "fsharp".
if [[ " ${PROVE_VARIANTS:-fsharp} " == *" fsharp "* ]] && { [ -z "${1:-}" ] || grep -qw -- "$1" "$here"/specs-fs/*.fs; }; then
    mkdir "$work/fs"
    cp "$here"/specs-fs/*.fs "$here"/specs-fs/*.fsproj "$work/fs/"
    dotnet build "$work/fs/Specs.fsproj" -c Release -o "$work/fs/out" -v quiet -nologo > "$work/fs.log" 2>&1 \
        || { cat "$work/fs.log"; exit 2; }
    echo "== F#"
    ran=$((ran + 1))
    PROVE_ONLY=${1:-} PROVE_WIDTHS=64 dotnet "$work/out/Prove.dll" "$z3" \
        "$work/fs/out/Helpers.dll" "$work/fs/out/Specs.dll" || status=1
fi
# Leave zerocore's editor build as it was.
dotnet build "$here/specs/Specs.csproj" -v quiet -nologo > /dev/null 2>&1 || true
# A misspelled PROVE_VARIANTS must not pass by checking nothing.
if [ "$ran" = 0 ]; then
    echo "FAIL no variant named ${PROVE_VARIANTS}" >&2
    exit 1
fi
exit $status
