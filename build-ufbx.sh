#!/usr/bin/env bash
# Build Unilacrum's optional FBX importer without writing into its checkout.
set -euo pipefail
cd "$(dirname "$0")"
Uni=${Uni:-$(dotnet msbuild -nologo src/cli/MofuRun.csproj -getProperty:Uni)}
source_dir=$(realpath "$Uni/native/ufbx")
build_dir=obj/ufbx${MOFU_RID:+/$MOFU_RID}
mkdir -p "$build_dir"
cp "$source_dir"/{build.sh,*.c,*.h} "$build_dir/"
# Reuse verified sources if Unilacrum has already downloaded them. The
# original build script verifies the hashes before compiling in either case.
ufbx="$source_dir/obj/29903ab594e6c569e41ec1bf683aff23a5356116"
mikk="$source_dir/obj/3e895b49d05ea07e4c2133156cfa94369e19e409"
if [[ -f "$ufbx/LICENSE" ]]; then export UFBX_SOURCE=${UFBX_SOURCE:-$ufbx}; fi
if [[ -f "$mikk/mikktspace.h" ]]; then export MIKKTSPACE_SOURCE=${MIKKTSPACE_SOURCE:-$mikk}; fi
bash "$build_dir/build.sh"

# Build the accessor against the same verified headers as the scene loader.
(
    source_file="$PWD/src/unilacrum/ufbx_texture.c"
    cd "$build_dir"
    "${CC:-cc}" -std=c11 -O2 -fPIC -fvisibility=hidden -shared \
        -I"${UFBX_SOURCE:-obj/${ufbx##*/}}" "$source_file" -o bin/libmofurun_ufbx.so
)
