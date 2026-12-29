#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Build the D3DCompiler entry points used by Unilacrum's Compile.c.
set -euo pipefail
cd "$(dirname "$0")"
source_dir=${Uni:-"$PWD/Unilacrum"}/native/vkd3d
if [[ ! -f $source_dir/libs/vkd3d-utils/reflection.c ]]; then
    echo "Missing $source_dir. Run ./fetch.sh or initialize native/vkd3d in the Uni checkout." >&2
    exit 1
fi
revision=$(git -C "$source_dir" rev-parse HEAD)
out="$PWD/obj/vkd3d/$revision"
mkdir -p "$out"
exec 9>"$out/build.lock"
flock 9
dll="$out/d3dcompiler_47.dll"
if [[ -s $dll && $dll -nt $0 ]]; then
    printf '%s\n' "$dll"
    exit 0
fi

# Keep generated files out of the submodule. Only expose platform-neutral
# header trees to MinGW, never the host's libc headers.
work=$(mktemp -d "$out/build.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
{
    git -C "$source_dir" archive "$revision" | tar -x -C "$work"
    cd "$work"
    mkdir headers
    for name in vulkan vk_video spirv; do
        if [[ -d /usr/include/$name ]]; then ln -s "/usr/include/$name" headers/; fi
    done
    ./autogen.sh
    # The shader compiler never creates a Vulkan device.
    CPPFLAGS="-Iheaders ${CPPFLAGS:-}" ./configure --host=x86_64-w64-mingw32 \
        --disable-tests --disable-demos --disable-shared --enable-static \
        CFLAGS="-O2 -g0" SONAME_LIBVULKAN=vulkan-1.dll
    make -j"${JOBS:-$(nproc)}" -f Makefile -f - compiler-libs <<'MAKE'
compiler-libs: $(BUILT_SOURCES)
	$(MAKE) libvkd3d-utils.la
MAKE
    printf '%s\n' EXPORTS D3DCompile D3DReflect D3DStripShader > compiler.def
    x86_64-w64-mingw32-gcc -shared -static -s -Wl,--no-insert-timestamp \
        -o d3dcompiler_47.dll compiler.def -L.libs -lvkd3d-utils -lvkd3d \
        -lvkd3d-shader -lvkd3d-common -ldxguid -luuid
    mv d3dcompiler_47.dll "$dll"
} >&2
printf '%s\n' "$dll"
