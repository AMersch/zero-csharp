#!/usr/bin/env bash
# Remakes samples/NameConstraints.cs: new test chains (make-certs.sh), what
# .NET 11 on Linux says about each (Program.cs, in the .NET SDK's Docker
# image, which uses the image's OpenSSL), and the sample from both
# (make-sample.py). Then: ./test.sh --update, and read the diff.
#
# Usage: scripts/name-constraints/run.sh   (OPENSSL=... for OpenSSL 3.4+)
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
"$here/make-certs.sh" "$work"
mkdir "$work/check"
cp "$here/Program.cs" "$work/check/"
cat > "$work/check/check.csproj" <<'EOT'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
</Project>
EOT
docker run --rm -v "$work":/w -w /w/check mcr.microsoft.com/dotnet/sdk:11.0 \
    sh -c 'dotnet run -v q -- /w 2>&1; openssl version >&2' > "$work/dotnet.txt"
python3 "$here/make-sample.py" "$work" > "$here/../../samples/NameConstraints.cs"
echo "samples/NameConstraints.cs: $(grep -c . "$work/cases.txt") cases"
