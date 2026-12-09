#!/usr/bin/env bash
# Checks the allocation report (zerocore/Runtime/AllocationReport.cs, #429)
# on Windows itself (CI's windows-native and windows-arm64-native jobs): it
# walks the stack on every heap allocation with Windows' own walker
# (win/runtime.c, ZeroBacktrace), which only the crash trace was checked with
# there. The programs were built elsewhere, with their link maps beside them.
#
# Usage: scripts/check-allocation-report.sh <dir>   (bin/win or bin/win-arm64)
#
# Runs <dir>/alloc/Collections.exe, built with ZERO_ALLOCATION_REPORT=1,
# names its report with <dir>/alloc/Collections.map through zero-bitcode
# name-trace, and fails unless the report has its totals, no site without a
# call site, and a site in Collections' Main, as it has on Linux and macOS.
set -u
dir=$1
tool=bin/tools/zero-bitcode/zero-bitcode.dll
exe=$dir/alloc/Collections.exe
map=$dir/alloc/Collections.map
[ -f "$tool" ] || { echo "FAIL allocation report: no $tool" >&2; exit 1; }
[ -f "$exe" ] || { echo "FAIL allocation report: no $exe" >&2; exit 1; }
[ -f "$map" ] || { echo "FAIL allocation report: no $map" >&2; exit 1; }
status=0
out=$(timeout 120 "./$exe" < /dev/null 2>&1 > /dev/null) || status=$?
named=$(printf '%s\n' "${out//$'\r'/}" | dotnet "$tool" name-trace "$map") || exit 1
echo "$named" | head -20 | sed 's/^/       /'
if [ "$status" != 0 ]; then
    echo "FAIL allocation report: Collections ended with $status"
    exit 1
fi
if [[ "$named" != *"never freed: "* ]]; then
    echo "FAIL allocation report: Collections printed no report"
    exit 1
fi
if [[ "$named" == *"(unknown call site)"* ]]; then
    echo "FAIL allocation report: a site has no frames (the stack walk found none)"
    exit 1
fi
if [[ "$named" != *"at Collections_CollectionsSample_Program__Main +0x"* ]]; then
    echo "FAIL allocation report: no site names Collections' Main"
    exit 1
fi
echo "ok   allocation report names Collections' Main"
