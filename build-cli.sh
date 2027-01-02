#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
cd "$(dirname "$0")"
if [[ ${1:-} == --check-deps ]]; then exec bash ./check-build-deps.sh cli; fi
if [[ ${1:-} == --without-ttce ]]; then
    echo "Avatar builds require TTCE-Wgpu. Remove --without-ttce." >&2
    exit 2
fi
if [[ ${1:-} == --with-ttce ]]; then shift; fi
source ./check-build-deps.sh cli --advisory
./build-ttce.sh
./build-ufbx.sh
./build-openexr.sh
dotnet build src/cli/MofuRun.csproj -c Release "$@"
printf '\nCLI ready. Try:\n  cd %q\n  dotnet run -c Release --no-build -- --help\n' "$PWD/src/cli"
