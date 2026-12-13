{
  description = "国服 FFXIV 启动器 XIVLauncherCN 的 Linux 命令行前端 xlcn";

  # upstream/ 是 git 子模块, 构建需要它的源码
  inputs.self.submodules = true;
  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";

  outputs =
    { self, nixpkgs }:
    let
      system = "x86_64-linux";
      inherit (nixpkgs) lib;
      version = "0-unstable-${lib.substring 0 8 (self.lastModifiedDate or "19700101")}";
      xlcnFor = pkgs: pkgs.callPackage ./nix/package.nix { inherit version; };
      # xlcn 通过 steam-run 运行, 只放行 steam 相关的非自由软件
      pkgs = import nixpkgs {
        inherit system;
        config.allowUnfreePredicate =
          pkg:
          builtins.elem (lib.getName pkg) [
            "steam"
            "steam-unwrapped"
          ];
      };
    in
    {
      packages.${system} = rec {
        xlcn = xlcnFor pkgs;
        default = xlcn;
      };

      # 以下两者使用调用方的 nixpkgs; 需要允许 steam 这一非自由软件
      overlays.default = final: _prev: { xlcn = xlcnFor final; };

      nixosModules = rec {
        xlcn =
          {
            config,
            lib,
            pkgs,
            ...
          }:
          let
            cfg = config.programs.xlcn;
          in
          {
            options.programs.xlcn = {
              enable = lib.mkEnableOption "国服 FFXIV 命令行启动器 xlcn";
              package = lib.mkOption {
                type = lib.types.package;
                default = xlcnFor pkgs;
                defaultText = lib.literalMD "用系统的 `pkgs` 构建的 xlcn";
                description = "要安装的 xlcn 包。";
              };
            };

            config = lib.mkIf cfg.enable { environment.systemPackages = [ cfg.package ]; };
          };
        default = xlcn;
      };
    };
}
