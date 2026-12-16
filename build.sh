#!/usr/bin/env bash
# Build and package on Linux, with all tooling and caches scoped to this directory.
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p .build/{tmp,home,nuget,sdk} dist
export HOME="$PWD/.build/home" DOTNET_CLI_HOME="$PWD/.build/home" DOTNET_ROOT="$PWD/.build/sdk"
export TMPDIR="$PWD/.build/tmp" NUGET_PACKAGES="$PWD/.build/nuget"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
if [ ! -x "$DOTNET_ROOT/dotnet" ]; then
    curl -fsSL --retry 3 https://dot.net/v1/dotnet-install.sh -o .build/install.sh
    bash .build/install.sh --version 10.0.405 --install-dir "$DOTNET_ROOT"
fi
export PATH="$DOTNET_ROOT:$PATH"
if [ ! -f "$DOTNET_ROOT/net48/build/.NETFramework/v4.8/mscorlib.dll" ]; then
    curl -fsSL --retry 3 https://api.nuget.org/v3-flatcontainer/microsoft.netframework.referenceassemblies.net48/1.0.3/microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg -o .build/net48.zip
    unzip -oq .build/net48.zip -d "$DOTNET_ROOT/net48"
fi
if [[ "${1:-}" == "--prepare" ]]; then exit 0; fi
dotnet run --project tests --disable-build-servers
dotnet build app --configuration Release --disable-build-servers
python3 - <<'PY'
from pathlib import Path
import shutil
out=Path('dist/拾记')
out.mkdir(exist_ok=True)
for source in [Path('app/bin/Release/net48/拾记.exe'),Path('app/bin/Release/net48/拾记.exe.config'),Path('使用说明.txt'),Path('LICENSE')]:
    shutil.copyfile(source,out/source.name)
    assert source.read_bytes()==(out/source.name).read_bytes()
assert (out/'拾记.exe').read_bytes().startswith(b'MZ')
print('Windows folder verified', out)
PY
