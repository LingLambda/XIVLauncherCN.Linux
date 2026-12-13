# 项目结构与运作方式

本文说明 xlcn 如何复用上游代码、一次启动经过哪些组件、数据放在哪里, 以及常见修改应该改哪里。命令用法见 [README](../README.md)。

## 1. 总体思路

xlcn 是国服启动器 [Soil (AtmoOmen/FFXIVQuickLauncher)](https://github.com/AtmoOmen/FFXIVQuickLauncher) 的 Linux 命令行前端:

- **业务逻辑全部来自上游。** 登录、账号与凭据、补丁下载与应用、完整性校验、Dalamud 更新与启动流程, 都直接编译上游源码, 本仓库不复制、不修改。
- **本仓库只补三样东西:**
  1. 少数 Windows 专属文件的 Linux 替换实现;
  2. wine 运行环境 (移植自 goatcorp / ottercorp 的 XIVLauncher.Core);
  3. 取代上游 WPF 界面的命令行界面。
- 上游以 git 子模块的形式放在 `upstream/`, 固定在某个提交上, **永远不在其中修改**。所有差异都放在本仓库。

## 2. 目录

| 路径 | 内容 |
|---|---|
| `upstream/` | 上游子模块 (只读) |
| `src/XIVLauncher.<名称>/` | 与上游同名的"覆盖项目", 编译上游对应目录的源码, `Linux/` 下是替换实现 |
| `src/XIVLauncher.Linux/` | 本仓库独有: wine 环境、DXVK、Linux 设置、进程查找 |
| `src/XIVLauncher.Cli/` | 命令行前端 `xlcn`: 组合根、命令、控制台界面 |
| `src/XIVLauncher.WineGameLauncher/` | 在 wine 中运行的 Windows 程序 `xlcn-game-launcher.exe` |
| `native/xdelta-shim-linux/` | V3 补丁用的原生差分模块 (Rust + 上游 C 代码) |
| `build/*.props` | 把原生模块和 `xlcn-game-launcher.exe` 复制进 xlcn 输出目录的 MSBuild 片段 |
| `tests/XIVLauncher.Linux.Tests/` | 原生差分模块的测试 |
| `nix/`, `flake.nix`, `flake.lock` | Nix 打包与 NixOS 模块 |
| `scripts/upstream-status.sh` | 同步上游前的只读检查 |
| `Directory.Build.props` | 引入上游的 `Directory.Build.props`, 定义 `$(UpstreamSrc)` 与 `$(RepoRoot)` |
| `Directory.Packages.props` | NuGet 包版本 (集中管理) |

## 3. 覆盖项目: 如何编译上游代码

每个覆盖项目 (如 `src/XIVLauncher.Game/XIVLauncher.Game.csproj`) 都用通配符包含上游同名目录的全部源码, 再用 `Compile Remove` 排除少数 Windows 专属文件, 由 `Linux/` 下**同名、同命名空间、同公开接口**的类代替:

```xml
<Compile Include="$(UpstreamSrc)XIVLauncher.Game/**/*.cs" Exclude="…/bin/**;…/obj/**" LinkBase="Upstream" />
<Compile Remove="$(UpstreamSrc)XIVLauncher.Game/NativeACLFix.cs" />
```

上游的其他代码照常调用这些类, 不知道它们已被替换。目前替换的上游文件:

| 上游文件 | Linux 实现 | 原因 |
|---|---|---|
| `XIVLauncher.Accounts/Cred/Providers/CredentialManager.cs` | `src/XIVLauncher.Accounts/Linux/CredentialManager.cs` | 上游用 Windows 凭据管理器; 这里改用 KeySharp (libsecret / Secret Service) 保存加密口令 |
| `XIVLauncher.Accounts/Cred/Providers/WindowsHello.cs` | `src/XIVLauncher.Accounts/Linux/WindowsHello.cs` | Windows Hello 不可用, `IsSupported` 返回 false, 上游会自动回退到其他方式 |
| `XIVLauncher.Dalamud/DalamudInjector.cs` | `src/XIVLauncher.Dalamud/Linux/DalamudInjector.cs` | 在 wine 中运行 `Dalamud.Injector.exe` (见 5.2) |
| `XIVLauncher.Game/NativeACLFix.cs` | `src/XIVLauncher.Game/Linux/NativeACLFix.cs` | 不加载 Dalamud 时, 交给 wine 中的 `xlcn-game-launcher.exe` 启动游戏 (见 5.3) |

另有两个**不替换文件**的 Linux 补充:
- `src/XIVLauncher.Dalamud/Linux/LinuxDalamudCompatibilityCheck.cs`: 实现上游的接口, 在组合根中注册;
- `src/XIVLauncher.Linux/LinuxPlatform.cs`: 进程级静态状态。上游以静态方式调用 `NativeACLFix.LaunchGame` 和 `new DalamudInjector()`, 没有依赖注入入口, 替换实现只能从这里拿到 wine 环境。它在 `CliHost.RunAsync` 中初始化一次。

不需要的上游项目 (WPF 界面 `XIVLauncher`、Windows 原生模块 `XIVLauncher.XdeltaShim` / `VCDIFFShim`、`ApkalluCaller`) 没有对应的覆盖项目, 也就不参与编译。

## 4. 各部分说明

### 4.1 命令行前端 (`src/XIVLauncher.Cli`)

- `Program.cs` / `Options.cs`: 用 CommandLineParser 解析参数。全局参数 (`--roaming-path`、`--account`、`-v`) 定义在 `GlobalOptions` 上。
- `CliHost.cs`: 组合根, 对应上游 `XIVLauncher/Startup/StartupHost`, 依次完成:
  1. 确定数据目录, 初始化日志;
  2. 读取上游设置 `launcherConfig.json` 与 Linux 设置 `linuxConfig.json`;
  3. 创建 wine 环境 `CompatibilityTools`, 初始化 `LinuxPlatform`;
  4. 注册服务: 库服务的注册**复制自上游 `StartupHost.BuildServices`**, 再加上控制台界面;
  5. 初始化凭据存储, 然后分派到具体命令。
- `Commands/`: 每个子命令一个文件。`LoginFlow` 负责自动登录: 先恢复已保存的会话, 失败时改用扫码。
- `Presenters/`: 实现上游定义的界面接口 (`ILoginPresenter`、`IGameLaunchPresenter`、`IGameFileTaskPresenter` 等)。上游用例通过这些接口询问用户、报告进度; WPF 中是对话框, 这里是终端提示与进度行。
- `ConsoleInteraction.cs`: 终端输入输出。二维码和验证码图片保存到 `$XDG_RUNTIME_DIR/xlcn/`, 并用 `xdg-open` 打开 (查看器的输出会被丢弃)。
- `CliLogging.cs`: Serilog 配置。完整日志写入 `output.log`, 终端只显示警告及以上 (`-v` 时显示全部)。两条在 Linux 上必然出现的上游警告只写入日志文件 (见第 8 节); 测试 SID 与加密启动参数按上游规则脱敏。
- `ExitCodes.cs`: 0 成功, 1 失败或被拒绝, 2 参数错误。

### 4.2 wine 环境 (`src/XIVLauncher.Linux`)

- `Wine/CompatibilityTools.cs`: 下载 wine-xiv、初始化前缀、在前缀中运行程序 (`RunInPrefix`)、`winepath` 路径转换、`winedbg` 进程查询、`wineserver -k`。wine 和游戏的输出写入 `wine.log`。
- `Wine/Dxvk.cs`: 下载 DXVK 并安装到前缀。解压调用系统的 `tar`。
- wine-xiv 和 DXVK 都从 `https://s3.ffxiv.wang/xlcore/deps/…` 下载, 地址与版本是 `CompatibilityTools` / `Dxvk` 中的常量。
- `LinuxSettings.cs` / `LinuxSettingsStore.cs`: `linuxConfig.json` 的内容, 包括 wine 类型 (托管或自定义路径)、esync/fsync、gamemode、DXVK HUD 与帧率限制、`WINEDEBUG`、额外环境变量。
- `WineGameProcesses.cs`: 通过 `/proc/<pid>/comm` 查找正在运行的 `ffxiv_dx11.exe`。

### 4.3 游戏启动小程序 (`src/XIVLauncher.WineGameLauncher`)

一个 win-x64 自包含、单文件、裁剪后约 11 MB 的控制台程序, 只链接五个上游文件 (`NativeACLFix`、`GameArgumentInterop`、`ExistingProcess`、`DPIAwareness`、`GameExitedException`)。

- `build/WineGameLauncher.props` 在构建 xlcn 前先还原并发布它, 再把 exe 复制到 xlcn 的输出目录。xlcn 自己的发布参数 (`RuntimeIdentifier` 等) 会被移除, 不传给它。
- `ILLink.Descriptors.xml`: 保留 `ExistingProcess` 通过反射调用的方法, 防止被裁剪掉。

### 4.4 原生差分模块 (`native/xdelta-shim-linux`)

V3 补丁调用上游的 `NativeXdeltaBridge`, 它按文件名 `xivlauncher_xdelta_shim.dll` 加载原生库。本模块:

- 在 `build.rs` 中编译上游的 `XIVLauncher.XdeltaShim/src/xdelta_bridge.c` 和其中附带的 xdelta3;
- `compat/windows.h`、`compat/bcrypt.h` 是 POSIX 下的最小替代, MD5 由 `compat/md5.c` 提供;
- `src/lib.rs` 直接 `include!` 上游的 Rust 导出, 另加一个测试专用的编码函数。

产物是 `.so`, 但以 `xivlauncher_xdelta_shim.dll` 的文件名放进输出目录 (`build/NativeShim.props`); `dlopen` 不关心扩展名。`tests/` 中的 3 个测试覆盖复制应用、原地应用和源文件缺失三种情况。

## 5. 一次 `xlcn launch` 的过程

```mermaid
flowchart TD
  A[xlcn launch] --> B[CliHost: 设置 / wine 环境 / 服务 / 凭据]
  B --> C[WineCommand.SetupAsync: 确保 wine-xiv、前缀、DXVK]
  C --> D[后台更新 Dalamud]
  C --> E[LoginFlow: 恢复会话或扫码]
  E --> F[上游 GameLaunchUseCase: 检查更新、等待 Dalamud 就绪]
  F -->|加载 Dalamud| G[Linux DalamudInjector]
  F -->|--no-dalamud| H[Linux NativeACLFix]
  G --> G1[wine: Dalamud.Injector.exe 创建并注入游戏]
  H --> H1[wine: xlcn-game-launcher.exe 创建游戏并写入 sdologin 修复]
  G1 --> I[等待游戏退出]
  H1 --> I
```

### 5.1 登录与凭据

登录由上游 `LoginUseCase` / `LoginWorkflowService` 完成, 登录方式由 `--method` 决定。

凭据分两层保存:
- 会话与口令用上游 `EncryptionHelper` 加密后存在 `accounts.db` / `cred.json`;
- 加密用的随机口令存在系统钥匙环 (KeySharp → libsecret) 中, 按 `PackageName + "XIVLauncherCN" + 账号` 索引。

钥匙环里的口令一旦丢失或换了一个钥匙环, 已保存的会话就无法解密。上游会记录 `Failed to decrypt text` 错误, `auto` 登录随后改用扫码。之前在 flatpak 中运行时出现过这种情况: flatpak 用的是沙盒私有的钥匙环。

### 5.2 加载 Dalamud (`DalamudInjector`)

1. 用 `winepath` 把游戏、配置、插件、资源、运行时等路径转换成 Windows 路径。`DALAMUD_RUNTIME` / `DOTNET_ROOT` 强制设为 wine 路径。
2. 在前缀中运行 `Dalamud.Injector.exe launch …`。注入器负责以挂起状态创建游戏、写入 sdologin 修复 (Dalamud 自带的 `FfxivArgLauncher`) 并注入 Dalamud。
3. 从注入器输出中读出游戏的 wine pid, 再用 `winedbg "info procmap"` 换算成 Linux pid。**这需要带 procmap 补丁的 wine-xiv**, 否则返回 0, 启动失败。
4. 上游要在游戏退出后读取退出码, 但 .NET 在 Linux 上读不到非子进程的退出码。所以返回一个 `tail --pid=<游戏 pid> -f /dev/null` 子进程代替游戏进程: 游戏退出时它以 0 退出。

不传给注入器的参数:
- `HandleOwner`: 依赖 Windows 句柄继承;
- `MANAGED_RESTART`: 依赖上游 `RestartMonitor` 的 WMI 查询, Linux 上不可用。

### 5.3 不加载 Dalamud (`NativeACLFix` + `xlcn-game-launcher.exe`)

国服游戏启动后会向盛趣登录模块 (`sdologinentry64.sdo.dll`) 要登录凭据, 而 XIVLauncher 把凭据放在命令行参数 `DEV.TestSID` / `XL.SndaId` 中。上游 Windows 的做法是:
1. 以挂起状态创建游戏进程;
2. 用 `GameArgumentInterop.Fixer` 改写游戏内部取凭据的函数, 让它改为读取命令行参数;
3. 再恢复运行。

不做这一步, 游戏在 wine 中会无限重试 `SDOLInitialize`。

上述操作需要 Windows 进程 API, 所以在 wine 中由 `xlcn-game-launcher.exe` 执行上游的同一段代码。它与 xlcn 之间通过标准输出通信 (定义在 `src/XIVLauncher.Game/Linux/NativeACLFix.cs`):

| 输出 | 含义 |
|---|---|
| `XLCN_GAME_STARTED` | 游戏窗口已出现 |
| `XLCN_GAME_FAILED exited <退出码>` | 游戏在窗口出现前退出 |
| `XLCN_GAME_FAILED timeout` | 30 秒内没有出现窗口 |
| `XLCN_GAME_FAILED error <消息>` | 启动器自身出错 |

启动成功后, 小程序会一直等到游戏退出, 并以游戏的退出码退出。因此 xlcn 直接把它当作游戏进程来等待。

### 5.4 补丁、校验与修复

`update` / `verify` / `repair` 直接调用上游 `GameClientFileUseCase` 及对应的 Handler, 进度经 `ConsoleGameFileTaskPresenter` 交给 `ProgressReporter` 显示:
- 在终端中原地刷新一行;
- 输出被重定向时, 只在阶段变化、每跨过 10%, 或 (进度不确定时) 状态文本变化时打印一行。

`launch` 前同样会检查更新, 有更新时先询问, `-y` 则直接安装。

## 6. 数据目录

默认是 `${XDG_DATA_HOME:-~/.local/share}/XIVLauncherCN`, 可用 `--roaming-path` 修改。

| 路径 | 内容 |
|---|---|
| `launcherConfig.json` | 上游设置 (游戏目录、补丁目录、Dalamud 开关、凭据存储方式等) |
| `linuxConfig.json` | Linux / wine 设置 |
| `accounts.db`, `cred.json` | 账号与加密的凭据 |
| `compatibilitytool/beta/<wine-xiv 版本>/` | 下载的 wine-xiv |
| `compatibilitytool/dxvk/<DXVK 版本>/` | 下载的 DXVK |
| `wineprefix/` | wine 前缀 |
| `addon/Hooks/<版本>/` | Dalamud |
| `runtime/` | Dalamud 使用的 .NET 运行时 (Windows 版, 在 wine 中运行) |
| `dalamudAssets/`, `installedPlugins/`, `pluginConfigs/`, `dalamud*.json/log` | Dalamud 资源、插件与日志 |
| `patches/` | 默认的补丁下载目录 |
| `output.log` | xlcn 日志 (上游与本仓库代码) |
| `wine.log` | wine、DXVK 与游戏的输出 |

wine-xiv 和 DXVK 都只在对应版本的目录不存在时才下载。所以修改 `CompatibilityTools` / `Dxvk` 中的版本常量后, 下次运行会自动下载新版本; 旧目录不会被删除。

## 7. Nix 打包

- `flake.nix`:
  - 输出 `packages.x86_64-linux.xlcn`、`overlays.default`、`nixosModules.xlcn`;
  - 设置 `inputs.self.submodules = true`, 让源码包含 `upstream/`;
  - 只允许 steam 相关的非自由软件。
- `nix/xdelta-shim.nix`: 用 `rustPlatform.buildRustPackage` 编译原生模块。源码只取 `native/xdelta-shim-linux` 和上游的 `XIVLauncher.XdeltaShim`。
- `nix/package.nix`: 用 `buildDotnetModule` 构建 xlcn:
  - NuGet 包锁定在 `nix/deps.json`;
  - `xlcn-game-launcher.exe` 需要的 win-x64 运行时包取自 SDK 的 `targetPackages`, 版本随 nixpkgs 中的 SDK 变化, 不写入 `deps.json`;
  - 小程序不是 xlcn 的项目引用, 所以在 `postConfigure` 中单独还原; 否则 `fetch-deps` 不会记录它的包;
  - `preBuild` 把编译好的原生模块放到 `build/NativeShim.props` 期望的位置;
  - 生成的 `bin/xlcn` 包装脚本通过 `steam-run` 启动程序 (与 nixpkgs 的 `xivlauncher` 相同), 让下载的 wine-xiv 能在 FHS 环境中运行; `PATH` 中加入 `tar`、`gzip`、`xz`、`coreutils` (`tail`) 和 `xdg-utils`。
- `steam-run` 环境中的 `/tmp` 是私有的, 宿主看不到; `$XDG_RUNTIME_DIR` 和家目录是共享的。

改动 NuGet 包引用或升级上游子模块后, 重新生成依赖清单:

```sh
nix build .#xlcn.fetch-deps && ./result nix/deps.json
```

## 8. Linux 上的已知差异

| 现象 | 原因与处理 |
|---|---|
| Dalamud 更新时上游调用 `Resources/7zr.exe` 失败 | Linux 上没有这个文件, 上游回退到 SharpCompress。该警告只写入日志 |
| SharpCompress 解压 Dalamud 报字典过大 | `latest.7z` 使用 192 MiB 的 LZMA2 字典, 超过默认的 64 MiB 上限; `CliHost` 将上限调到 1536 MiB |
| 上游 `RestartMonitor` 每 200 ms 报 WMI 查询失败 | 查找崩溃处理器用的是 Windows 专用查询, Linux 上必然失败。该警告只写入日志 |
| 补丁原地应用总是回退为写完整副本 | 结果正确, 但打大补丁时需要能容纳一份完整副本的磁盘空间。原因尚未查明 |
| 不支持的功能 | WeGame 登录、向已运行的游戏注入 Dalamud、辅助程序、为不可写的游戏目录提权打补丁、全新安装游戏、启动器自更新 |

## 9. 常见修改

**新增子命令:**
1. 在 `Options.cs` 中加一个带 `[Verb]` 的选项类;
2. 在 `Program.cs` 的解析列表中加入它;
3. 在 `Commands/` 中实现;
4. 在 `CliHost.RunAsync` 的 `switch` 中分派。

**修改终端交互或进度显示:** 改 `Presenters/` 中对应的 Presenter 或 `ConsoleInteraction`。不要去改上游用例。

**替换另一个上游文件:**
1. 在覆盖项目的 csproj 中加一行 `Compile Remove`;
2. 在该项目的 `Linux/` 下实现同名、同命名空间的类, 保持公开接口不变。

`scripts/upstream-status.sh` 会自动读取所有 `Compile Remove`, 不需要额外登记。

**新增或升级 NuGet 包:**
1. 在 `Directory.Packages.props` 中写版本, 在 csproj 中写 `PackageReference`;
2. 重新生成 `nix/deps.json`。

**更换 wine-xiv 或 DXVK 版本:** 修改 `CompatibilityTools` 中的 `WINE_XIV_RELEASE_URL` / `WINE_XIV_RELEASE_NAME`, 或 `Dxvk` 中的 `DXVK_DOWNLOAD` / `DXVK_NAME`。新的 wine 必须支持 `winedbg "info procmap"`, 否则无法加载 Dalamud。

**同步上游:**
1. 运行 `scripts/upstream-status.sh [<提交>]`, 它会列出:
   - 被替换的上游文件是否有改动 (有的话, 要把改动移植到 `Linux/` 下的实现);
   - 包与项目引用的差异;
   - 尚无覆盖项目的上游新项目;
   - 可能影响兼容头或 Linux 运行器的改动。
2. 切换子模块后:
   - 构建并运行测试;
   - 重新生成 `nix/deps.json`;
   - 执行 `nix build .#xlcn`。
3. 如果上游 `StartupHost.BuildServices` 有变化, 同步修改 `CliHost.BuildServices`。
4. 如果上游的界面接口有变化, 同步修改 `Presenters/`。

**修改 `xlcn-game-launcher.exe` 的协议:** 协议的两端分别在 `src/XIVLauncher.WineGameLauncher/Program.cs` 与 `src/XIVLauncher.Game/Linux/NativeACLFix.cs`, 需要一起改。

## 10. 排错

- 加 `-v` 在终端查看详细日志。完整日志在 `output.log`, wine 和游戏的输出在 `wine.log`。
- 不加载 Dalamud 时, `wine.log` 中应有 `Found sdoLogin Address`。如果反复出现 `SDOLInitialize`, 说明 sdologin 修复没有生效。
- 加载 Dalamud 失败时, 依次查看 `dalamud.injector.log`、`dalamud.boot.log`, 以及 `output.log` 中 `[DUPDATE]` 和 `Dalamud.Injector output` 相关的行。
- 构建与测试:

  ```sh
  dotnet build XIVLauncherCN.Linux.slnx -c Release
  dotnet test tests/XIVLauncher.Linux.Tests -c Release
  nix build .#xlcn
  ```

  不用 Nix 构建时, 需要先编译原生模块: 运行 `native/xdelta-shim-linux/build.sh`。也可以通过 `-p:XdeltaShimLinuxPath=<路径>` 指定一个现成的模块, 例如 `nix build .#xlcn` 产物中的 `lib/xlcn/xivlauncher_xdelta_shim.dll`。
