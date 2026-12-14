#!/usr/bin/env bash
# Builds the standalone Ovid executable into dist/ovid-linux-x64/ and a .tar.gz next to it.
# Needs the .NET 10 SDK. The result does not need .NET installed to run.
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet test tests/Ovid.Tests
rm -rf dist
dotnet publish src/Ovid/Ovid.csproj -c Release -r linux-x64 -o dist/ovid-linux-x64
cp scripts/install.sh README.md dist/ovid-linux-x64/
cp packaging/icons/256x256/ovid.png dist/ovid-linux-x64/
tar -C dist -czf dist/ovid-linux-x64.tar.gz ovid-linux-x64
echo "Built dist/ovid-linux-x64/ovid and dist/ovid-linux-x64.tar.gz"
