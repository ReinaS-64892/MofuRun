#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
cd "$(dirname "$0")"
if [[ ${1:-} == --check-deps ]]; then exec bash ./check-build-deps.sh cli; fi
if [[ ${1:-} == --without-ttce ]]; then
    shift
    export MOFU_TTCE=false
else
    if [[ ${1:-} == --with-ttce ]]; then shift; fi
    export MOFU_TTCE=true
fi
source ./check-build-deps.sh cli --advisory
if [[ $MOFU_TTCE == true ]]; then ./build-ttce.sh; else ./fetch.sh; fi
./build-ufbx.sh
./build-openexr.sh
dotnet build src/cli/MofuRun.csproj -c Release "$@"
printf '\nCLI ready. Try:\n  cd %q\n  dotnet run -c Release --no-build -- --help\n' "$PWD/src/cli"
