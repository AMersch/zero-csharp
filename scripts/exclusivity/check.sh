#!/usr/bin/env bash
# Reports code in zerocore and lib/ that keeps a view of a collection's
# storage (a member marked [StorageView]: CollectionsMarshal.AsSpan,
# ArenaList.AsSpan, ISeqSource.TryGetSpan) while it runs code of the
# caller's, which may grow the collection and move or free that storage.
# See Program.cs for the rules, allowed.txt for the exceptions and why each
# is fine.
#
# Usage:  scripts/exclusivity/check.sh [bin]   (default: bin, after ./build.sh)
#         scripts/exclusivity/check.sh --self-test
#                 builds test/Cases.cs, whose methods make each mistake on
#                 purpose (and a few that are fine), and checks that exactly
#                 the reports in test/expected.txt come out
# Needs:  the .NET 10 SDK (or newer).
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
bin=${1:-$root/bin}
[ "$bin" = --self-test ] && bin=
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# Built outside the repository: its Directory.Build.props makes every
# project a zero-mode one.
cp "$here"/*.cs "$work/"
cat > "$work/Exclusivity.csproj" <<'PROJ'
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

if [ "${1:-}" = --self-test ]; then
    dotnet build "$here/test/Cases.csproj" -v quiet -nologo > "$work/cases.log" 2>&1 || { cat "$work/cases.log"; exit 2; }
    cases=$here/test/obj/Cases/bin/Debug/net10.0
    : > "$work/none.txt"
    dotnet "$work/out/Exclusivity.dll" "$work/none.txt" \
        "$cases/System.Private.CoreLib.dll" "$cases/BflatLib.dll" "$cases/Cases.dll" \
        | grep '^Cases::' > "$work/reports.txt" || true
    if diff -u "$here/test/expected.txt" "$work/reports.txt"; then
        echo "ok: the self-test's $(wc -l < "$here/test/expected.txt" | tr -d ' ') reports, and nothing on the cases that are fine"
        exit 0
    fi
    echo "the self-test's reports differ from test/expected.txt (- expected, + got)"
    exit 1
fi

dotnet "$work/out/Exclusivity.dll" "$here/allowed.txt" \
    "$bin/System.Private.CoreLib.dll" "$bin/BflatLib.dll"
