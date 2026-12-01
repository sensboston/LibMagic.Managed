#!/usr/bin/env bash
# Run from a checkout; benchmark setup uses the same vendored bytes on every host.
set -euo pipefail
export LIBMAGIC_WORKTREE=$(cd "$(dirname "$0")/.." && pwd)
cd "$LIBMAGIC_WORKTREE/bench"
tfm=${1:-net8.0}
filter=${2:-'*'}
export TZ=UTC LC_ALL=C
exec dotnet run -c Release -f "$tfm" --project Benchmarks.csproj -- --filter "$filter" \
  --job short --iterationTime 150 --warmupCount 3 --iterationCount 5 --artifacts "${BENCH_ARTIFACTS:-$LIBMAGIC_WORKTREE/artifacts/bench/$tfm}"
