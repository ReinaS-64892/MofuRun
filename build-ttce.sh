#!/usr/bin/env bash
# Build the optional Linux CPU/GPU backend outside the upstream checkout.
set -euo pipefail
cd "$(dirname "$0")"
if [[ $(uname -sm) != 'Linux x86_64' ]]; then
    echo "This DXC archive requires Linux x86_64." >&2
    exit 1
fi
./fetch.sh
if [[ -n ${CARGO_TARGET_DIR:-} ]]; then export CARGO_TARGET_DIR="$(realpath -m "$CARGO_TARGET_DIR")"; fi
out="$PWD/obj/ttt"
crate="$out/ttce-wgpu-rust-core"
mkdir -p "$out"/{TTCE-Wgpu,bin} "$crate"

# Upstream build.rs writes the bindings to a sibling directory. Keep its
# layout and compare with the managed-only binding generator.
cp -R upstream/TTCE-Wgpu/ttce-wgpu-rust-core/{src,build.rs,Cargo.toml} "$crate/"
cp src/ttce/Cargo.lock "$crate/"
(cd "$crate" && cargo build --release --locked)
python3 src/ttce/bindings/generate.py
cmp "$out/TTCE-Wgpu/TTCEWgpuRustCore.g.cs" "$out/bindings/TTCE-Wgpu/TTCEWgpuRustCore.g.cs"
cargo metadata --manifest-path "$crate/Cargo.toml" --offline --locked --format-version 1 \
    --filter-platform x86_64-unknown-linux-gnu | python3 src/ttce/notices.py > "$out/bin/TTCE-Rust.txt"
cp "${CARGO_TARGET_DIR:-$crate/target}/release/libttce_wgpu_rust_core.so" "$out/bin/"

archive="$out/dxc.tar.gz"
if [[ ! -f $archive ]]; then
    curl --fail --location --retry 3 --output "$archive.part" \
        https://github.com/microsoft/DirectXShaderCompiler/releases/download/v1.10.2611/linux_dxc_2026_11_25.x86_x64.tar.gz
    mv "$archive.part" "$archive"
fi
echo "71ee050836a94a9086dd8dfae37c7aa82e7bec55743f4601c3c38d6fb648f005  $archive" | sha256sum --check -
mkdir -p "$out/dxc"
tar -xzf "$archive" -C "$out/dxc"
cp "$out/dxc/lib/libdxcompiler.so" "$out/bin/"
for name in LLVM MS; do
    cp "$out/dxc/LICENSE-$name.txt" "$out/bin/DXC-LICENSE-$name.txt"
done
