# XIVLauncherCN.Linux

基于 [Soil (AtmoOmen/FFXIVQuickLauncher)](https://github.com/AtmoOmen/FFXIVQuickLauncher) 的国服 FFXIV 启动器 Linux 逻辑核心与命令行前端 `xlcn`。项目结构与运作方式见 [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)。

- 上游以 git 子模块形式放在 `upstream/`, **从不修改**。各 `src/<项目>/<项目>.csproj` 通过通配符编译上游源码, 只用同名 Linux 实现替换少数 Windows 专属文件 (`Compile Remove` 行, 位于各项目的 `Linux/` 目录)。
- wine 环境采用 goatcorp / ottercorp XIVLauncher.Core 的托管 wine-xiv + DXVK 方案。
- 支持盛趣账号登录 (扫码 / 密码 / 一键 / 快速登录)、V3 补丁更新、完整性校验与修复, 以及在 wine 中启动游戏并加载 Dalamud。

不支持: WeGame 登录、向已运行的游戏注入 Dalamud、辅助程序、为不可写的游戏目录提权打补丁、全新安装游戏、启动器自更新。

## Nix

仓库是一个 flake, 提供 `packages.x86_64-linux.xlcn` (即 `default`)、`nixosModules.xlcn` (即 `default`) 与 `overlays.default`。与 nixpkgs 的 `xivlauncher` 相同, xlcn 通过 `steam-run` 运行, 以便下载的 wine-xiv 能在 NixOS 上运行; `steam` 是非自由软件, 使用 NixOS 模块或 overlay 时需要在系统中允许它 (例如 `nixpkgs.config.allowUnfree = true`)。

```sh
nix run git+https://github.com/LingLambda/XIVLauncherCN.Linux -- config show
```

在 NixOS 配置中使用:

```nix
# flake.nix
inputs.xlcn = {
  url = "git+https://github.com/LingLambda/XIVLauncherCN.Linux";
  inputs.nixpkgs.follows = "nixpkgs";
};

# NixOS 配置
imports = [ inputs.xlcn.nixosModules.xlcn ];
programs.xlcn.enable = true;
```

模块用系统的 `pkgs` 构建 xlcn; `programs.xlcn.package` 可替换为其他包。不使用模块时, 也可以直接安装 `inputs.xlcn.packages.${pkgs.stdenv.hostPlatform.system}.default`。

NuGet 依赖锁定在 `nix/deps.json` 中。修改包引用或升级上游子模块后需要重新生成:

```sh
nix build .#xlcn.fetch-deps && ./result nix/deps.json
```

## 构建

```sh
git clone --recursive https://github.com/LingLambda/XIVLauncherCN.Linux.git
cd XIVLauncherCN.Linux
```

### 1. 原生差分模块

V3 补丁使用上游的 xdelta 桥接 C 代码, 在 `native/xdelta-shim-linux` 中以 POSIX 兼容头编译。为了兼容较老的 glibc, 推荐在容器中构建 (在仓库根目录运行):

```sh
docker run --rm -u "$(id -u):$(id -g)" -e CARGO_HOME=/tmp/cargo -v "$PWD":/src -w /src \
    rust:1-bookworm native/xdelta-shim-linux/build.sh
```

产物为 `native/xdelta-shim-linux/out/libxivlauncher_xdelta_shim.so`, 构建 .NET 项目时会以 `xivlauncher_xdelta_shim.dll` 的文件名复制到输出目录 (上游按此文件名加载)。

### 2. .NET

需要 .NET 10 SDK。

构建 `xlcn` 时会同时发布 `src/XIVLauncher.WineGameLauncher`, 生成 `xlcn-game-launcher.exe` 并复制到 xlcn 的输出目录。这是一个在 wine 中运行的 Windows 程序 (首次构建需要从 NuGet 下载 win-x64 运行时包): 不加载 Dalamud 时, 由它以挂起方式创建游戏进程, 写入上游的 sdologin 参数修复后再恢复运行。缺少这一步时, 游戏会调用自带的盛趣登录模块, 在 wine 中无法登录。

```sh
dotnet build XIVLauncherCN.Linux.slnx -c Release
dotnet test tests/XIVLauncher.Linux.Tests -c Release
```

发布自包含版本 (运行时需要 `tar`、`libsecret` 与 Secret Service):

```sh
dotnet publish src/XIVLauncher.Cli -c Release -r linux-x64 --sc -o ~/build/xlcn
```

## 使用

数据目录默认为 `${XDG_DATA_HOME:-~/.local/share}/XIVLauncherCN`, 可用 `--roaming-path` 修改。所有命令都支持 `--account <账号 ID>` 切换当前账号, 以及 `-v` 输出详细日志。

| 命令 | 说明 |
|---|---|
| `xlcn config show` | 显示路径、设置与已保存的账号 |
| `xlcn config set-game-path <目录>` | 设置游戏目录 (目录下需有 `game/ffxiv_dx11.exe`) |
| `xlcn wine setup` | 下载 wine-xiv 与 DXVK, 初始化 wine 前缀 |
| `xlcn wine winecfg` / `xlcn wine kill` | 打开 winecfg / 结束前缀中的所有 wine 进程 |
| `xlcn login [--method auto\|qr\|password\|push\|quick] [--user <账号>]` | 只登录, 不启动游戏 |
| `xlcn launch [--method …] [--user …] [--no-dalamud\|--no-plugins\|--no-third] [-y]` | 登录并启动游戏 |
| `xlcn update [-y]` / `xlcn verify [-y]` / `xlcn repair [-y]` | 安装更新 / 校验完整性 / 修复游戏文件 |

`auto` 登录会先尝试恢复已保存的登录会话, 失败时改用扫码。二维码与验证码图片保存在运行时目录下的 `xlcn/` 中, 有图形会话时会自动打开。

wine 相关设置 (esync/fsync、gamemode、DXVK HUD 与帧率限制、额外环境变量等) 保存在数据目录的 `linuxConfig.json` 中。

退出码: 0 成功, 1 操作失败或被拒绝, 2 参数错误。

## 同步上游

```sh
scripts/upstream-status.sh            # 与 origin/HEAD 比较
scripts/upstream-status.sh <提交>     # 与指定提交比较
```

脚本只读, 会列出: 被替换的上游文件是否有改动 (需要移植到 `Linux/` 下的替换实现)、包与项目引用的差异、尚无覆盖项目的上游新项目, 以及可能影响兼容头或 Linux 运行器的改动。

升级子模块:

```sh
git -C upstream checkout <提交>
git add upstream
dotnet build XIVLauncherCN.Linux.slnx -c Release
dotnet test tests/XIVLauncher.Linux.Tests -c Release
nix build .#xlcn.fetch-deps && ./result nix/deps.json
nix build .#xlcn
```

## TODO

与上游 Soil 相比尚缺的功能, 大致按优先级排列:

- [ ] `install <目录>`: 全新安装游戏 (上游 `GameFreshInstallHandler`)
- [ ] `news`: 公告 / 话题 / 横幅 (上游 `NewsService`)
- [ ] `open pay|shop|gifts|risingstones|supply`: 以已登录状态打开充值、商城、礼包站、石之家、补给站 (上游 `LoginChannelContext` 换取网页登录票据)
- [ ] `config set <键> <值>`: 修改 `launcherConfig.json` / `linuxConfig.json` 中的设置, 目前只能手动编辑
- [ ] `config show` 显示 Dalamud 状态 (版本、线上哈希)
- [ ] `account remove`: 删除账号
- [ ] 为指定账号生成 `.desktop` 快捷方式 (上游 `CreateDesktopShortcut`)
- [ ] `diag pack`: 生成诊断包 (上游 `DiagnosticsService.CreatePackAsync`)
- [ ] 补丁原地应用总是回退为写完整副本, 原因待查
- [ ] 逐账号设备信息 (上游 `AccountDeviceProfileWindow`)
- [ ] 向已运行的游戏注入 Dalamud
- [ ] 辅助程序 (随游戏启动 ACT 等, 上游 `CompanionAppManager`)

不计划支持: WeGame 登录、启动器自更新 (由 Nix 负责)。

## 许可证

GPL-3.0, 与上游相同。wine 运行环境部分移植自 goatcorp XIVLauncher.Core (GPL-3.0)。
