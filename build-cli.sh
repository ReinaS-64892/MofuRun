#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
cd "$(dirname "$0")"
if [[ ${1:-} == --with-ttce ]]; then
    shift
    ./build-ttce.sh
else
    ./fetch.sh
fi
./build-ufbx.sh
dotnet build src/cli/MofuRun.csproj -c Release "$@"
printf '\nCLI ready. Try:\n  cd %q\n  dotnet run -c Release --no-build -- --help\n' "$PWD/src/cli"
