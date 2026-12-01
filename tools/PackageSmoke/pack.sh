#!/usr/bin/env bash
# Pack only the two runtime projects, never test utilities or the Magdir compiler.
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
feed=${1:?Pass an empty local feed directory}
mkdir -p "$feed"
feed=$(cd "$feed" && pwd)
cd "$root"
for id in LibMagic.Managed.Database LibMagic.Managed; do
  dotnet pack "src/$id/$id.csproj" -c Release -p:PackageVersion=0.0.0-smoke -o "$feed"
done
python3 tools/PackageSmoke/verify.py "$feed"
