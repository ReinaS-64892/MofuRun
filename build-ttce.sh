#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Build the pinned native backend outside the upstream checkout.
set -euo pipefail
cd "$(dirname "$0")"
if [[ ${1:-} != --prepared ]]; then ./fetch.sh; fi
host=$(rustc -vV | tr -d '\r' | sed -n 's/^host: //p')
case "$host" in
    x86_64-unknown-linux-gnu) rid=linux-x64 ;;
    aarch64-unknown-linux-gnu) rid=linux-arm64 ;;
    x86_64-apple-darwin) rid=osx-x64 ;;
    aarch64-apple-darwin) rid=osx-arm64 ;;
    x86_64-pc-windows-msvc) rid=win-x64 ;;
    aarch64-pc-windows-msvc) rid=win-arm64 ;;
    *) echo "Unsupported TTCE host: $host" >&2; exit 1 ;;
esac
platform=$host
if [[ $rid == osx-arm64 && ${MOFU_RID:-} == osx-x64 ]]; then
    rid=osx-x64
    platform=x86_64-apple-darwin
elif [[ ${MOFU_RID:-$rid} != "$rid" ]]; then
    echo "Expected native Rust toolchain for $MOFU_RID, found $host" >&2
    exit 1
fi
case "$rid" in
    win-*) core=ttce_wgpu_rust_core.dll ;;
    osx-*) core=libttce_wgpu_rust_core.dylib ;;
    linux-*) core=libttce_wgpu_rust_core.so ;;
esac

out="$PWD/obj/ttt"
crate="$out/ttce-wgpu-rust-core"
mkdir -p "$out"/{TTCE-Wgpu,bin} "$crate"
# Upstream build.rs writes the bindings to a sibling directory.
cp -R upstream/TTCE-Wgpu/ttce-wgpu-rust-core/{src,build.rs,Cargo.toml} "$crate/"
cp src/ttce/Cargo.lock "$crate/"
target=${CARGO_TARGET_DIR:-$crate/target}
build=(cargo build --manifest-path "$crate/Cargo.toml" --target-dir "$target" --release --locked)
if [[ $platform != "$host" ]]; then
    build+=(--target "$platform")
    target="$target/$platform"
fi
"${build[@]}"
python3 src/ttce/bindings/generate.py
cmp "$out/TTCE-Wgpu/TTCEWgpuRustCore.g.cs" "$out/bindings/TTCE-Wgpu/TTCEWgpuRustCore.g.cs"
cargo metadata --manifest-path "$crate/Cargo.toml" --offline --locked --format-version 1 \
    --filter-platform "$platform" | python3 -X utf8 src/ttce/notices.py > "$out/bin/TTCE-Rust.txt"
cp "$target/release/$core" "$out/bin/"

# CI caches DXC independently of the Rust core.
if [[ ${2:-} != --core-only ]]; then python3 src/ttce/dxc.py "$rid" "$out"; fi
