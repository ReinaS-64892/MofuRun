#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
cd "$(dirname "$0")/.."
export MOFU_RID=$1
target=$2
unity=$3
export Uni="$PWD/Unilacrum"
mkdir -p obj
stage=$(mktemp -d "$PWD/obj/package.XXXXXXXX")
cli="$stage/MofuRun"
package="$stage/unityeditor-integration"
native="$PWD/obj/ufbx/$MOFU_RID/bin"
suffix=
case "$MOFU_RID" in
    win-x64) CC=x86_64-w64-mingw32-gcc ./build-ufbx.sh; suffix=.exe ;;
    win-arm64) CC=aarch64-w64-mingw32-gcc ./build-ufbx.sh; suffix=.exe ;;
    *) ./build-ufbx.sh ;;
esac
compiler=$(./build-vkd3d.sh)
dotnet publish src/cli/MofuRun.csproj -c Release -r "$MOFU_RID" --self-contained \
    -p:PublishReadyToRun=true -p:ServerGarbageCollection=true -p:UfbxPath="$native" -o "$cli"
for lib in mofurun_ufbx unilacrum_ufbx; do
    test -s "$cli/lib$lib.so"
    case "$MOFU_RID" in
        win-*) mv "$cli/lib$lib.so" "$cli/$lib.dll" ;;
        osx-*) mv "$cli/lib$lib.so" "$cli/lib$lib.dylib" ;;
    esac
done
install -m 755 "$compiler" "$cli/mofurun-shader$suffix"
mkdir -p "$cli/checks/LocalAvatar" "$cli/licenses/vkd3d"
cp "$Uni/checks/LocalAvatar/local-test.json" "$cli/checks/LocalAvatar/"
cp "$Uni/native/vkd3d"/{LICENSE,AUTHORS} "$cli/licenses/vkd3d/"
git -C "$Uni/native/vkd3d" rev-parse HEAD > "$cli/licenses/vkd3d/revision"
test -s "$cli/MofuRun$suffix"
grep -q '"System.GC.Server": true' "$cli/MofuRun.runtimeconfig.json"
if [[ $MOFU_RID != win-* ]]; then
    "$cli/MofuRun" --help
    bash src/tests/vkd3d.sh "$cli/mofurun-shader"
fi

mkdir -p artifacts
if [[ $unity == true ]]; then
    git ls-files -z unityeditor-integration | tar -cf - --null -T - | tar -x -C "$stage"
    mkdir -p "$package/Binary~"
    cp -R "$cli" "$package/Binary~/$target"
    tar -czf "artifacts/MofuRun-UnityIntegration-$target.tar.gz" -C "$stage" unityeditor-integration
fi
cp -R unityeditor-integration/BuiltinShaders~ "$cli/"
tar -czf "artifacts/MofuRun-CLI-$target.tar.gz" -C "$stage" MofuRun
