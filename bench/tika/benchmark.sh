#!/usr/bin/env bash
# Usage: benchmark.sh EMPTY_WORK_DIRECTORY NEW_REPORT_DIRECTORY (Linux x64 or arm64). Env: TIKA_BASE=<commit> adds a paired older managed build; TIKA_STANDARD_REGEX=1 opts the candidate into the Regex prefilter.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
work=$(realpath -m "$1")
out=$(realpath -m "$2")
export TZ=UTC LC_ALL=C
mkdir -p "$work"
mkdir "$out"
cd "$root"
{
    git rev-parse HEAD
    uname -srm
    cat /etc/os-release
    lscpu
    taskset -pc $$
    gcc --version
    dotnet --info
} > "$out/environment.txt"
# Get the Tika pin from the manifest verifier, not a moving tag or the host file tree.
pin=$(cd "$here" && python3 -c 'from prepare import PIN; print(PIN)')
curl -fsSL --retry 2 "https://codeload.github.com/apache/tika/tar.gz/$pin" -o "$work/tika.tar.gz"
python3 "$here/prepare.py" "$work/tika.tar.gz" "$work/files"
"$here/build-native.sh" "$work/native" > "$work/native-build.log" 2>&1 || { tail -60 "$work/native-build.log"; exit 1; }
cp "$work/native/config.h" "$out/native-config.h"
dotnet build "$here/TikaBench.csproj" -c Release
if [[ -n ${TIKA_BASE:-} ]]; then
    base=$(git rev-parse --verify --end-of-options "${TIKA_BASE}^{commit}")
    # Only the library revision differs. The C and .NET workers must inspect identical rules.
    git diff --exit-code --quiet "$base" HEAD -- third_party/file/magic/Magdir || { echo 'Magdir differs'; exit 1; }
    echo "before=$base" | tee -a "$out/environment.txt"
    mkdir -p "$work/before/bench/tika"
    git archive "$base" src tools third_party Directory.Build.props | tar x -C "$work/before"
    cp "$here/"{Program.cs,PublicProbe.cs,TikaBench.csproj} "$work/before/bench/tika/"
    dotnet build "$work/before/bench/tika/TikaBench.csproj" -c Release
fi
policy=()
case ${TIKA_STANDARD_REGEX:-0} in
    0) ;;
    1) policy=(--standard-regex); echo 'afterRegexPrefilter=true' >> "$out/environment.txt" ;;
    both)
        [[ -n ${TIKA_BASE:-} ]] || { echo 'Both-worker mode requires TIKA_BASE'; exit 1; }
        policy=(--standard-regex-both)
        printf '%s\n' beforeRegexPrefilter=true afterRegexPrefilter=true >> "$out/environment.txt" ;;
    *) echo 'Expected TIKA_STANDARD_REGEX=0, 1 or both'; exit 1 ;;
esac
for tfm in net8.0 net10.0; do
    extra=()
    if [[ -n ${TIKA_BASE:-} ]]; then extra=(--before "$work/before/bench/tika/bin/Release/$tfm/TikaBench.dll"); fi
    python3 "$here/run.py" "$work/files" "$work/native/native-worker" "$tfm" "$out/$tfm" "${extra[@]}" "${policy[@]}"
    python3 "$here/report.py" "$out/$tfm"
done
