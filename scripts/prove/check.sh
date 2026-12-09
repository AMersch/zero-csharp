#!/usr/bin/env bash
# Proves the properties in specs/Specs.cs for every input, with Z3: see
# Program.cs for what a spec is and what is checked.
#
# zerocore is built once per way build.sh builds it (build.sh's --all list),
# because fallbacks live under #if WASM, LLP64 and the rest. The host build
# is proved with 32- and 64-bit native ints, the others with their own.
#
# Usage:  scripts/prove/check.sh [spec]   (one spec by name, or all)
# Env:    PROVE_VARIANTS  only these zerocore builds ("host c64"; default all)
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
# Every name asked for must be a variant: a typo beside a good name would
# otherwise check less than asked, and pass.
known=" host llp64 wasm dos c64 arm cx16 "
for v in ${PROVE_VARIANTS:-}; do
    case "$known" in *" $v "*) ;; *) echo "FAIL no variant named $v" >&2; exit 1 ;; esac
done
while read -r variant defines widths; do
    case " ${PROVE_VARIANTS:-$variant} " in *" $variant "*) ;; *) continue ;; esac
    [ "$defines" = - ] && defines=
    out=$work/$variant
    dotnet build "$here/specs/Specs.csproj" -o "$out" -v quiet -nologo \
        "-p:DefineConstants=DEBUG%3BTRACE${defines:+%3B$defines}" > "$work/specs.log" 2>&1 \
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
# Leave zerocore's editor build as it was.
dotnet build "$here/specs/Specs.csproj" -v quiet -nologo > /dev/null 2>&1 || true
# A misspelled PROVE_VARIANTS must not pass by checking nothing.
if [ "$ran" = 0 ]; then
    echo "FAIL no variant named ${PROVE_VARIANTS}" >&2
    exit 1
fi
exit $status
