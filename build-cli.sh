#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
cd "$(dirname "$0")"
if [[ ${1:-} == --without-ttce ]]; then
    shift
    export MOFU_TTCE=false
    ./fetch.sh
else
    if [[ ${1:-} == --with-ttce ]]; then shift; fi
    export MOFU_TTCE=true
    ./build-ttce.sh
fi
./build-ufbx.sh
dotnet build src/cli/MofuRun.csproj -c Release "$@"
printf '\nCLI ready. Try:\n  cd %q\n  dotnet run -c Release --no-build -- --help\n' "$PWD/src/cli"
