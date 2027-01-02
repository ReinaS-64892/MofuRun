#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
cd "$(dirname "$0")"
root="$PWD/obj/openexr"
build="$root/${MOFU_RID:-host}"
out="$build/bin"
mkdir -p "$build" "$out"

fetch_source() {
    local name=$1 version=$2 expected=$3
    local archive="$root/$name-$version.tar.gz" source="$root/$name-$version"
    if [[ ! -f "$archive" ]]; then
        curl -fsSL --retry 3 "https://codeload.github.com/AcademySoftwareFoundation/$name/tar.gz/refs/tags/v$version" -o "$archive.tmp"
        mv "$archive.tmp" "$archive"
    fi
    if command -v sha256sum >/dev/null; then
        echo "$expected  $archive" | sha256sum -c -
    else
        echo "$expected  $archive" | shasum -a 256 -c -
    fi
    if [[ ! -f "$source/.complete" ]]; then
        tar xzf "$archive" -C "$root"
        touch "$source/.complete"
    fi
}
fetch_source openexr 3.5.5 c31d62f76cec06f738d4521f4062b51977e3cf6fb2644a1d505de3d291d78e2d
fetch_source Imath 3.2.3 e10c12b3f21f45bf08e09d4215d9c7691368d747beebd840de0b6fefed2df9f8
exr="$root/openexr-3.5.5"
imath="$root/Imath-3.2.3"
args=()
case ${MOFU_RID:-} in
    win-*)
        arch=x86_64
        if [[ $MOFU_RID == win-arm64 ]]; then arch=aarch64; fi
        args+=(-DCMAKE_SYSTEM_NAME=Windows -DCMAKE_SYSTEM_PROCESSOR="$arch"
            -DCMAKE_C_COMPILER="$arch-w64-mingw32-gcc" -DCMAKE_CXX_COMPILER="$arch-w64-mingw32-g++"
            -DCMAKE_RC_COMPILER="$arch-w64-mingw32-windres") ;;
    osx-*) args+=(-DCMAKE_OSX_ARCHITECTURES="$ULAC_MACOS_ARCH") ;;
esac
cmake -S src/openexr -B "$build" -G Ninja -DCMAKE_BUILD_TYPE=Release \
    -DOPENEXR_SOURCE="$exr" -DFETCHCONTENT_SOURCE_DIR_IMATH="$imath" "${args[@]}"
cmake --build "$build" --target mofurun_openexr --parallel "${CMAKE_BUILD_PARALLEL_LEVEL:-4}"
case ${MOFU_RID:-$OSTYPE} in
    win-*|msys*|cygwin*) binary=mofurun_openexr.dll ;;
    osx-*|darwin*) binary=libmofurun_openexr.dylib ;;
    *) binary=libmofurun_openexr.so ;;
esac
cp "$build/libmofurun_openexr.so" "$out/$binary"
cp "$exr/LICENSE.md" "$out/OpenEXR-LICENSE"
cp "$imath/LICENSE.md" "$out/Imath-LICENSE"
cp "$exr/external/zstd/LICENSE" "$out/zstd-LICENSE"
cp "$exr/external/OpenJPH/LICENSE" "$out/OpenJPH-LICENSE"
cp "$exr/external/deflate/COPYING" "$out/libdeflate-LICENSE"
