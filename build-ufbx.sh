#!/usr/bin/env bash
# Build Unilacrum's optional FBX importer without writing into its checkout.
set -euo pipefail
cd "$(dirname "$0")"
Uni=${Uni:-$(dotnet msbuild -nologo src/cli/MofuRun.csproj -getProperty:Uni)}
source_dir=$(realpath "$Uni/native/ufbx")
build_dir=obj/ufbx${MOFU_RID:+/$MOFU_RID}
mkdir -p "$build_dir"
cp "$source_dir"/{build.sh,*.c,*.h} "$build_dir/"
if [[ -f "$source_dir/upstream/ufbx.h" ]]; then
    export UFBX_SOURCE=${UFBX_SOURCE:-"$source_dir/upstream"}
    export MIKKTSPACE_SOURCE=${MIKKTSPACE_SOURCE:-"$source_dir/MikkTSpace"}
fi
bash "$build_dir/build.sh"

# Build the accessor against the same verified headers as the scene loader.
(
    source_file="$PWD/src/unilacrum/ufbx_texture.c"
    cd "$build_dir"
    compiler=("${CC:-cc}")
    if [[ -n ${ULAC_MACOS_ARCH:-} ]]; then compiler+=(-arch "$ULAC_MACOS_ARCH"); fi
    "${compiler[@]}" -std=c11 -O2 -fPIC -fvisibility=hidden -shared \
        -I"${UFBX_SOURCE:-obj/29903ab594e6c569e41ec1bf683aff23a5356116}" "$source_file" -o bin/libmofurun_ufbx.so
)
