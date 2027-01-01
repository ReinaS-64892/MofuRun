#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Build a native HLSL compiler with the pinned vkd3d shader and reflection code.
set -euo pipefail
cd "$(dirname "$0")"
source_dir=${Uni:-"$PWD/Unilacrum"}/native/vkd3d
if [[ ! -f $source_dir/libs/vkd3d-utils/reflection.c ]]; then
    echo "Missing $source_dir. Run ./fetch.sh or initialize native/vkd3d in the Uni checkout." >&2
    exit 1
fi
revision=$(git -C "$source_dir" rev-parse HEAD)
host=()
cflags="-O2 -g0"
libs=(-lm -ldl -pthread)
suffix=
out="$PWD/obj/vkd3d/$revision"
if [[ ${MOFU_RID:-} == win-* ]]; then
    case "$MOFU_RID" in
        win-x64) triplet=x86_64-w64-mingw32 ;;
        win-arm64) triplet=aarch64-w64-mingw32 ;;
        *) echo "Unsupported Windows target: $MOFU_RID" >&2; exit 1 ;;
    esac
    host=(--host="$triplet")
    libs=(-static -lm -lpthread -lole32 -luuid)
    suffix=.exe
    out="$out/$MOFU_RID"
elif [[ $OSTYPE == darwin* ]]; then
    if [[ -n ${ULAC_MACOS_ARCH:-} ]]; then
        out="$out/$ULAC_MACOS_ARCH"
        cflags+=" -arch $ULAC_MACOS_ARCH"
        if [[ $ULAC_MACOS_ARCH != "$(uname -m)" ]]; then
            host=(--build="$(uname -m)-apple-darwin" --host="$ULAC_MACOS_ARCH-apple-darwin")
        fi
    fi
    libs=(-lm -pthread -framework Foundation -framework Metal -framework QuartzCore)
fi
mkdir -p "$out"
if [[ $OSTYPE != darwin* ]]; then
    exec 9>"$out/build.lock"
    flock 9
fi
driver="$PWD/src/unilacrum/shaders/compile.c"
compiler="$out/mofurun-shader$suffix"
if [[ -x $compiler && $compiler -nt $0 && $compiler -nt $driver ]]; then
    printf '%s\n' "$compiler"
    exit 0
fi

if [[ ${MOFU_DEPS_CHECKED:-} != 1 ]]; then
    bash ./check-build-deps.sh vkd3d --quiet || true
fi
# Stage the executable on the cache filesystem for an atomic rename.
stage=$(mktemp -d "$out/build.XXXXXXXX")
work=$stage
trap 'rm -rf -- "$work" "$stage"' EXIT
# Libtool splits absolute .la paths at whitespace, including in physical paths.
if [[ $stage == *[[:space:]]* || $(cd "$stage" && pwd -P) == *[[:space:]]* ]]; then
    if [[ ${TMPDIR:-} != /* || $TMPDIR == *[[:space:]]* ]]; then export TMPDIR=/tmp; fi
    work=$(mktemp -d "$TMPDIR/mofurun-vkd3d.XXXXXXXX")
fi
{
    # vkd3d needs an IDL generator at build time. Without a system widl,
    # build only the host tool, without installing Wine or a cross compiler.
    if [[ -z ${WIDL:-} ]] && ! command -v widl >/dev/null; then
        archive="$out/mingw-w64-v13.0.0.tar.gz"
        if [[ ! -f $archive ]]; then
            curl -fsSL --retry 3 https://codeload.github.com/mingw-w64/mingw-w64/tar.gz/refs/tags/v13.0.0 \
                -o "$work/widl.tar.gz"
            mv "$work/widl.tar.gz" "$archive"
        fi
        echo "1a910473313a329316025fa4563160deae378884e4b8ee573d1d03ac006b2e61  $archive" | sha256sum -c -
        tar -xzf "$archive" -C "$work" --strip-components=2 mingw-w64-13.0.0/mingw-w64-tools/widl
        (cd "$work/widl" && ./configure --target=x86_64-w64-mingw32 && make -j"${JOBS:-$(nproc)}")
        export WIDL="$work/widl/widl"
    fi
    git -C "$source_dir" archive "$revision" | tar -x -C "$work"
    cd "$work"
    if [[ $suffix == .exe ]]; then
        mkdir headers
        ln -s /usr/include/{vulkan,vk_video,spirv} headers/
        export CPPFLAGS="-I$work/headers ${CPPFLAGS:-}"
        # LLVM-MinGW cannot resolve dllimport references between our static archives.
        if [[ $MOFU_RID == win-arm64 ]]; then
            CPPFLAGS+=" -DLIBVKD3D_SOURCE -DLIBVKD3D_SHADER_SOURCE"
        fi
        export SONAME_LIBVULKAN=vulkan-1.dll
        export CC="$triplet-gcc"
    fi
    # widl must run on the host. Only the libraries and driver target Intel.
    if [[ -n ${ULAC_MACOS_ARCH:-} ]]; then export CC=clang; fi
    ./autogen.sh
    CROSSCC32=no CROSSCC64=no ./configure "${host[@]}" --disable-tests --disable-demos \
        --disable-shared --enable-static CFLAGS="$cflags"
    make -j"${JOBS:-$(nproc)}" -f Makefile -f - compiler-libs <<'MAKE'
compiler-libs: $(BUILT_SOURCES)
	$(MAKE) libvkd3d-utils.la
MAKE
    compiler_cmd=("${CC:-cc}")
    if [[ -n ${ULAC_MACOS_ARCH:-} ]]; then compiler_cmd+=(-arch "$ULAC_MACOS_ARCH"); fi
    "${compiler_cmd[@]}" -std=c11 -O2 -Iinclude "$driver" -o "$stage/mofurun-shader$suffix" \
        -L.libs -lvkd3d-utils -lvkd3d -lvkd3d-shader -lvkd3d-common "${libs[@]}"
    mv "$stage/mofurun-shader$suffix" "$compiler"
} >&2
printf '%s\n' "$compiler"
