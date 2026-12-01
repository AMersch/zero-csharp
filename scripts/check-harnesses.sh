#!/usr/bin/env bash
# Builds every harness that compares zerocore or lib/ with .NET
# (scripts/*-check and scripts/*-fuzz) and runs each for a few iterations.
# The harnesses compile zerocore's own files into an ordinary .NET program,
# so a change there can break one without any test noticing: decimal-fuzz
# went unbuilt for a while that way. A short run is enough to keep them
# building and to catch a gross mismatch; run one by hand, with its default
# iterations, to check a change for real.
#
# Not here: preinit-check (it reads the log of a ./test.sh build) and
# crypto-fuzz (CI runs it in the bflat job already).
#
# collation-check isn't held to no differences: its tables come from one
# machine's ICU and a few hundred of its millions of checks have never
# matched (see its script), and another ICU differs in more. It fails above
# COLLATION_LIMIT percent of its checks (default 1; about 0.013% differ on
# the macOS the tables came from), which a real regression in sorting or
# searching passes. It runs a tenth of the iterations, as each is one per
# culture and set of options.
#
# Usage:  scripts/check-harnesses.sh [iterations]   (default 200)
#         HARNESSES="decimal-fuzz parse-check" scripts/check-harnesses.sh
# Needs:  the .NET 10 and 11 SDKs (the harnesses target one or the other).
set -uo pipefail
cd "$(dirname "$0")/.."
iterations=${1:-200}

if [ -n "${HARNESSES:-}" ]; then
    names=($HARNESSES)
else
    names=()
    for dir in scripts/*-check scripts/*-fuzz; do
        name=$(basename "$dir")
        case "$name" in preinit-check|crypto-fuzz) continue ;; esac
        names+=("$name")
    done
fi

failed=()
for name in "${names[@]}"; do
    script=$(ls "scripts/$name"/check-*.sh "scripts/$name"/fuzz-*.sh 2>/dev/null | head -1)
    if [ -z "$script" ]; then
        echo "FAIL $name: no check-*.sh or fuzz-*.sh"
        failed+=("$name")
        continue
    fi
    start=$SECONDS
    log=$(mktemp)
    count=$iterations
    [ "$name" = collation-check ] && count=$(( (iterations + 9) / 10 ))
    if "$script" "$count" > "$log" 2>&1; then
        echo "ok   $name ($((SECONDS - start)) s)"
    elif [ "$name" = collation-check ] && summary=$(grep -E "^ *[0-9]+ of [0-9]+ checks failed" "$log") \
        && read -r bad _ all _ <<< "$summary" && [ $((bad * 100)) -le $((all * ${COLLATION_LIMIT:-1})) ]; then
        echo "ok   $name ($((SECONDS - start)) s; known differences: $bad of $all, under ${COLLATION_LIMIT:-1}%)"
    else
        # What failed (the harnesses mark it OVER, FAIL or with an error),
        # then the end of the log.
        echo "FAIL $name ($((SECONDS - start)) s):"
        grep -v -E "warning (CS|NU|IL)" "$log" | grep -E "OVER|FAIL|error|  \.NET: |  zero: " | head -40 | sed 's/^/    /'
        echo "    ..."
        grep -v -E "warning (CS|NU|IL)" "$log" | tail -12 | sed 's/^/    /'
        failed+=("$name")
    fi
    rm -f "$log"
done

if [ ${#failed[@]} -gt 0 ]; then
    echo "${#failed[@]} of ${#names[@]} harnesses failed: ${failed[*]}"
    exit 1
fi
echo "All ${#names[@]} harnesses built and ran."
