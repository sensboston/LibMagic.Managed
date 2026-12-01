#!/usr/bin/env bash
# Linux consumer outside the checkout. The local feed alone supplies our packages.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
feed=$(cd "${1:?Pass the local feed directory}" && pwd)
major=${2:?Pass SDK major (8 or 10)}
work=$(mktemp -d)
server=
cleanup() { if [[ -n $server ]]; then kill "$server" || true; fi; rm -rf "$work"; }
trap cleanup EXIT
cd "$work"
cp -r "$here"/{Desktop,Browser,Program.cs} .
cp "$here/Consumer.props" Directory.Build.props
export SmokeFramework=net$major.0 NUGET_PACKAGES=$work/cache
printf '{"sdk":{"version":"%s.0.100","rollForward":"latestFeature","allowPrerelease":false}}\n' "$major" > global.json
cat > NuGet.Config <<CONFIG
<configuration><packageSources><clear/><add key="local" value="$feed"/><add key="sdk" value="https://api.nuget.org/v3/index.json"/></packageSources>
<packageSourceMapping><packageSource key="local"><package pattern="LibMagic.Managed"/><package pattern="LibMagic.Managed.Database"/></packageSource>
<packageSource key="sdk"><package pattern="Microsoft.*"/><package pattern="runtime.*"/></packageSource></packageSourceMapping></configuration>
CONFIG
dotnet --version
dotnet run -c Release --project Desktop
for mode in Trimmed Aot; do
  dotnet publish Desktop -c Release -r linux-x64 --self-contained true -p:Publish$mode=true -o "publish/$mode"
  "publish/$mode/Smoke"
done
# Install the workload against this TFM's SDK, not the runner's newest SDK.
# Supplied SDK packs and browser driver are test tools, never library dependencies.
dotnet workload install wasm-tools --skip-manifest-update --source https://api.nuget.org/v3/index.json
dotnet publish Browser -c Release -o publish/wasm
npm install --prefix driver --no-audit --no-fund --no-save playwright-core@1.56.1
export CHROME_BIN=${CHROME_BIN:-$(command -v google-chrome)} NODE_PATH=$work/driver/node_modules
python3 -u -c 'from http.server import ThreadingHTTPServer,SimpleHTTPRequestHandler as H; import os; os.chdir("publish/wasm/wwwroot"); s=ThreadingHTTPServer(("127.0.0.1",0),H); print(s.server_port,flush=True); s.serve_forever()' >port &
server=$!
for i in {1..50}; do [[ -s port ]] && break; sleep .1; done
node "$here/browser.cjs" "http://127.0.0.1:$(cat port)/"
