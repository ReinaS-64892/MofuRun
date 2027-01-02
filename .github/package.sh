#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
cd "$(dirname "$0")/.."
export MOFU_RID=$1
export Uni="$PWD/Unilacrum"
mkdir -p obj
stage=$(mktemp -d "$PWD/obj/package.XXXXXXXX")
cli="$stage/MofuRun"
native="$PWD/obj/ufbx/$MOFU_RID/bin"
suffix=
case "$MOFU_RID" in
    osx-x64) export ULAC_MACOS_ARCH=x86_64 ;;
    osx-arm64) export ULAC_MACOS_ARCH=arm64 ;;
esac
if [[ $MOFU_RID == win-* ]]; then suffix=.exe; fi
compiler="$native/mofurun-shader$suffix"
if [[ ${MOFU_NATIVE_CACHED:-} != true ]]; then
    case "$MOFU_RID" in
        win-x64) CC=x86_64-w64-mingw32-gcc ./build-ufbx.sh ;;
        win-arm64) CC=aarch64-w64-mingw32-gcc ./build-ufbx.sh ;;
        *) ./build-ufbx.sh ;;
    esac
    ./build-openexr.sh
    metal=$(bash "$Uni/native/metal/build.sh" "$MOFU_RID")
    mkdir -p "$native/metal"
    cp -R "$metal/." "$native/metal/"
    built=$(./build-vkd3d.sh)
    install -m 755 "$built" "$compiler"
fi
dotnet publish src/cli/MofuRun.csproj -c Release -r "$MOFU_RID" --no-self-contained \
    -p:PublishReadyToRun=true -p:ServerGarbageCollection=true -p:UfbxPath="$native" -o "$cli"
for lib in mofurun_ufbx unilacrum_ufbx; do
    test -s "$cli/lib$lib.so"
    case "$MOFU_RID" in
        win-*) mv "$cli/lib$lib.so" "$cli/$lib.dll" ;;
        osx-*) mv "$cli/lib$lib.so" "$cli/lib$lib.dylib" ;;
    esac
done
case "$MOFU_RID" in
    win-*) test -s "$cli/mofurun_openexr.dll" ;;
    osx-*) test -s "$cli/libmofurun_openexr.dylib" ;;
    *) test -s "$cli/libmofurun_openexr.so" ;;
esac
test -s "$cli/licenses/OpenEXR-LICENSE"
install -m 755 "$compiler" "$cli/mofurun-shader$suffix"
cp -R "$native/metal" "$cli/"
for tool in glslang spirv-opt spirv-cross; do test -s "$cli/metal/$tool$suffix"; done
mkdir -p "$cli/checks/LocalAvatar" "$cli/licenses/vkd3d"
cp "$Uni/checks/LocalAvatar/local-test.json" "$cli/checks/LocalAvatar/"
cp "$Uni/native/vkd3d"/{LICENSE,AUTHORS} "$cli/licenses/vkd3d/"
git -C "$Uni/native/vkd3d" rev-parse HEAD > "$cli/licenses/vkd3d/revision"
test -s "$cli/MofuRun$suffix"
grep -q '"System.GC.Server": true' "$cli/MofuRun.runtimeconfig.json"
if [[ $MOFU_RID == osx-* ]]; then
    for binary in "$cli"/{MofuRun,mofurun-shader,libmofurun_openexr.dylib,libmofurun_ufbx.dylib,libunilacrum_ufbx.dylib,metal/glslang,metal/spirv-opt,metal/spirv-cross}; do
        lipo "$binary" -verify_arch "$ULAC_MACOS_ARCH"
    done
fi
if [[ $MOFU_RID != win-* ]]; then
    "$cli/MofuRun" --help
    bash src/tests/metal.sh "$cli/metal"
    bash src/tests/vkd3d.sh "$cli/mofurun-shader"
fi

cp -R unityeditor-integration/BuiltinShaders~ "$cli/"
bash .github/release.sh "$MOFU_RID" "$cli"
