#!/usr/bin/env bash
# Builds the POSIX variant of the upstream xdelta bridge.
# On NixOS run it from the repo root inside a container so the .so needs glibc <= 2.36:
#   docker run --rm -u "$(id -u):$(id -g)" -e CARGO_HOME=/tmp/cargo -v "$PWD":/src -w /src rust:1-bookworm native/xdelta-shim-linux/build.sh
set -euo pipefail

dir="$(cd "$(dirname "$0")" && pwd)"

cargo build --release --manifest-path "$dir/Cargo.toml"
mkdir -p "$dir/out"
cp "$dir/target/release/libxivlauncher_xdelta_shim.so" "$dir/out/libxivlauncher_xdelta_shim.so"
