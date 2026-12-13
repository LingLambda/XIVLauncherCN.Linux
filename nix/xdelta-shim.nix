{
  lib,
  rustPlatform,
  version,
}:

# V3 补丁使用的原生差分模块; build.rs 会编译 upstream/ 中的 xdelta 桥接 C 代码
rustPlatform.buildRustPackage {
  pname = "xivlauncher-xdelta-shim-linux";
  inherit version;

  src = lib.fileset.toSource {
    root = ../.;
    fileset = lib.fileset.unions [
      ../native/xdelta-shim-linux/Cargo.toml
      ../native/xdelta-shim-linux/Cargo.lock
      ../native/xdelta-shim-linux/build.rs
      ../native/xdelta-shim-linux/compat
      ../native/xdelta-shim-linux/src
      ../upstream/src/XIVLauncher.XdeltaShim
    ];
  };

  cargoRoot = "native/xdelta-shim-linux";
  buildAndTestSubdir = "native/xdelta-shim-linux";
  cargoLock.lockFile = ../native/xdelta-shim-linux/Cargo.lock;

  doCheck = false;
}
