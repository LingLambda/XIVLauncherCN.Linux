{
  lib,
  callPackage,
  buildDotnetModule,
  dotnetCorePackages,
  steam,
  libsecret,
  glib,
  gnutar,
  gzip,
  xz,
  coreutils,
  xdg-utils,
  version,
}:

let
  xdeltaShim = callPackage ./xdelta-shim.nix { inherit version; };

  # 与 nixpkgs 的 xivlauncher 相同: 下载的 wine-xiv 需要 FHS 环境才能运行
  steam-run =
    (steam.override {
      extraPkgs = pkgs: [ pkgs.libunwind ];
      extraProfile = ''
        unset TZ
      '';
    }).run;

  wineGameLauncher = "src/XIVLauncher.WineGameLauncher/XIVLauncher.WineGameLauncher.csproj";
  dotnet-sdk = dotnetCorePackages.sdk_10_0;
in
buildDotnetModule {
  pname = "xlcn";
  inherit version;

  src = lib.fileset.toSource {
    root = ../.;
    fileset = lib.fileset.unions [
      ../Directory.Build.props
      ../Directory.Packages.props
      ../global.json
      ../build
      ../src
      ../upstream
    ];
  };

  projectFile = "src/XIVLauncher.Cli/XIVLauncher.Cli.csproj";
  # 生成: nix build .#xlcn.fetch-deps && ./result nix/deps.json
  nugetDeps = ./deps.json;

  inherit dotnet-sdk;
  dotnet-runtime = dotnetCorePackages.runtime_10_0;

  # xlcn-game-launcher.exe 的 win-x64 运行时包: 取自 SDK, 版本随 nixpkgs 中的 SDK 变化, 不写入 deps.json
  buildInputs = dotnet-sdk.targetPackages.win-x64;

  # 构建 xlcn 时会发布 win-x64 的 xlcn-game-launcher.exe (build/WineGameLauncher.props);
  # 它不是 xlcn 的项目引用, 需要单独还原, fetch-deps 才会记录它的包
  postConfigure = ''
    dotnet restore ${wineGameLauncher} \
        -p:ContinuousIntegrationBuild=true \
        -p:Deterministic=true
  '';

  preBuild = ''
    install -Dm644 ${xdeltaShim}/lib/libxivlauncher_xdelta_shim.so \
        native/xdelta-shim-linux/out/libxivlauncher_xdelta_shim.so
  '';

  executables = [ "xlcn" ];

  # KeySharp 的 libskeychain.so
  runtimeDeps = [
    libsecret
    glib
  ];

  makeWrapperArgs = [
    "--prefix"
    "PATH"
    ":"
    (lib.makeBinPath [
      gnutar
      gzip
      xz
      coreutils
      xdg-utils
    ])
  ];

  postFixup = ''
    substituteInPlace $out/bin/xlcn \
        --replace-fail 'exec "' 'exec ${steam-run}/bin/steam-run "'
  '';

  meta = {
    description = "国服 FFXIV 启动器 XIVLauncherCN 的 Linux 命令行前端";
    homepage = "https://github.com/LingLambda/XIVLauncherCN.Linux";
    license = lib.licenses.gpl3Only;
    platforms = [ "x86_64-linux" ];
    mainProgram = "xlcn";
  };
}
