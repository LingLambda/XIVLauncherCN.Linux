using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using XIVLauncher.Accounts;
using XIVLauncher.Application.Diagnostics;
using XIVLauncher.Application.GameClientFiles;
using XIVLauncher.Application.GameLaunch;
using XIVLauncher.Application.Login;
using XIVLauncher.Cli.Commands;
using XIVLauncher.Cli.Presenters;
using XIVLauncher.Core;
using XIVLauncher.Dalamud;
using XIVLauncher.Game;
using XIVLauncher.Linux;
using XIVLauncher.Linux.Wine;
using XIVLauncher.Login.Client;
using XIVLauncher.Login.WeGame;
using XIVLauncher.Login.Workflow;
using XIVLauncher.Settings;

namespace XIVLauncher.Cli;

/// <summary>
///     组合根. 初始化顺序参照上游 XIVLauncher/Startup/StartupHost.RunAsync (去掉 Velopack、WPF 静态依赖与 SerilogEventSink).
/// </summary>
public static class CliHost
{
    private const string BUILD_ORIGIN = "LingLambda/XIVLauncherCN.Linux";

    // Dalamud 的 latest.7z 使用 64 MiB 以上的 LZMA2 字典, 超出 SharpCompress 默认上限 (64 MiB).
    // Windows 上由 Resources/7zr.exe 解压, 不经过该上限; Linux 上没有 7zr.exe, 总是回退到 SharpCompress.
    // 上限只是允许值, 解码时按压缩包声明的字典大小分配内存.
    private const long LZMA_DICTIONARY_LIMIT = 1536L * 1024 * 1024;

    public static string Version { get; } =
        typeof(CliHost).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    public static async Task<int> RunAsync(GlobalOptions options)
    {
        var console = new ConsoleInteraction { AssumeYes = options.AssumeYes };

        var dataRoot = string.IsNullOrWhiteSpace(options.RoamingPath) ? DefaultDataRoot() : Path.GetFullPath(options.RoamingPath);
        Directory.CreateDirectory(dataRoot);

        var appPaths = AppPaths.Create(dataRoot);
        CliLogging.Setup(appPaths.LogPath, options.Verbose);

        SharpCompress.Common.DictionarySizeLimits.Lzma  = LZMA_DICTIONARY_LIMIT;
        SharpCompress.Common.DictionarySizeLimits.Lzma2 = LZMA_DICTIONARY_LIMIT;

        try
        {
            Log.Information("========================================================");
            Log.Information("xlcn {Version} 启动: {Command}", Version, options.GetType().Name);

            var settingsStore = new JsonSettingsStore(appPaths);
            settingsStore.Load();

            var patchPaths = appPaths.WithPatchPath(settingsStore.Settings.Game.PatchPath);

            if (!string.IsNullOrEmpty(options.Account))
                settingsStore.Update(settings => settings.Account.CurrentAccountID = options.Account);

            var linuxSettingsStore = new LinuxSettingsStore(patchPaths);
            var linux              = linuxSettingsStore.Load();

            using var tools = new CompatibilityTools
            (
                new WineSettings
                (
                    linux.WineStartupType,
                    linux.WineBinPath,
                    linux.WineDebug,
                    new FileInfo(Path.Combine(dataRoot, "wine.log")),
                    new DirectoryInfo(Path.Combine(dataRoot, "wineprefix")),
                    linux.EsyncOn,
                    linux.FsyncOn,
                    linux.ExtraEnv
                ),
                linux.DxvkHud,
                linux.GameModeOn,
                linux.DxvkAsyncOn,
                linux.DxvkFrameLimit,
                new DirectoryInfo(Path.Combine(dataRoot, "compatibilitytool"))
            );

            LinuxPlatform.Initialize(tools, new DirectoryInfo(Path.Combine(patchPaths.RoamingPath, "runtime")));

            await using var services = BuildServices(patchPaths, settingsStore, console, linuxSettingsStore, tools);

            if (!await InitializeAccountsAsync(services, settingsStore, console).ConfigureAwait(false))
                return ExitCodes.FAILED;

            var context = new CliContext(services, dataRoot, patchPaths, settingsStore, linuxSettingsStore, linux, tools, console);

            return options switch
            {
                LoginOptions login       => await LoginCommand.RunAsync(context, login).ConfigureAwait(false),
                LaunchOptions launch     => await LaunchCommand.RunAsync(context, launch).ConfigureAwait(false),
                UpdateOptions            => await FileTaskCommand.RunAsync(context, GameClientFileTaskKind.Update).ConfigureAwait(false),
                VerifyOptions            => await FileTaskCommand.RunAsync(context, GameClientFileTaskKind.IntegrityCheck).ConfigureAwait(false),
                RepairOptions            => await FileTaskCommand.RunAsync(context, GameClientFileTaskKind.Repair).ConfigureAwait(false),
                ConfigOptions config     => ConfigCommand.Run(context, config),
                WineOptions wine         => await WineCommand.RunAsync(context, wine).ConfigureAwait(false),
                _                        => throw new InvalidOperationException($"未处理的命令: {options.GetType().Name}")
            };
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "xlcn 运行失败");
            console.Error(ex.Message);
            return ExitCodes.FAILED;
        }
        finally
        {
            await Log.CloseAndFlushAsync().ConfigureAwait(false);
        }
    }

    private static string DefaultDataRoot()
    {
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (string.IsNullOrEmpty(dataHome))
            dataHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");

        return Path.Combine(dataHome, AppPaths.APPLICATION_FOLDER_NAME);
    }

    private static ServiceProvider BuildServices
    (
        AppPaths           appPaths,
        ISettingsStore     settingsStore,
        ConsoleInteraction console,
        LinuxSettingsStore linuxSettingsStore,
        CompatibilityTools tools
    )
    {
        var services = new ServiceCollection();

        // 以下库服务注册复制自上游 StartupHost.BuildServices
        services.AddSingleton(appPaths);
        services.AddSingleton(settingsStore);
        services.AddSingleton<IAccountSettingsStore>(serviceProvider => serviceProvider.GetRequiredService<ISettingsStore>());

        services.AddSingleton<AccountRepository>();
        services.AddSingleton<ICredentialService, CredentialService>();
        services.AddSingleton<IDeviceProfileService, DeviceProfileService>();
        services.AddSingleton<IAccountService, AccountService>();

        services.AddSingleton<ILoginClient, LoginClient>();
        services.AddSingleton<IWeGameTokenCaptureCoordinator, WeGameTokenCaptureCoordinator>();
        services.AddSingleton<LoginWorkflowService>();
        services.AddSingleton<IGameLauncher, GameLauncher>();

        services.AddSingleton(new LauncherBuildInfo(Version, string.Empty, BUILD_ORIGIN, false));

        services.AddSingleton<IDiagnosticsService, DiagnosticsService>();

        services.AddSingleton(_ => CreateDalamudHostPaths(appPaths));
        services.AddSingleton<IDalamudProgressSink, ConsoleDalamudProgressSink>();
        services.AddSingleton<IDalamudGameVersionProvider, CliDalamudGameVersionProvider>();
        services.AddSingleton<IDalamudTroubleshootingProvider, CliDalamudTroubleshootingProvider>();
        services.AddSingleton<IDalamudCompatibilityCheck, LinuxDalamudCompatibilityCheck>();
        services.AddSingleton<IDalamudService, DalamudService>();

        services.AddSingleton<CompanionAppCoordinator>();
        services.AddSingleton<DalamudLaunchCoordinator>();
        services.AddSingleton<GameUpdateMonitorService>();

        services.AddSingleton<GameFreshInstallHandler>();
        services.AddSingleton<GameRepairHandler>();
        services.AddSingleton<GameIntegrityCheckHandler>();
        services.AddSingleton<GameUpdateHandler>();
        services.AddSingleton<GameClientFileUseCase>();
        services.AddSingleton<IGameLaunchUseCase, GameLaunchUseCase>();
        services.AddSingleton<ILoginUseCase, LoginUseCase>();

        // 命令行宿主
        services.AddSingleton(console);
        services.AddSingleton<ConsoleLoginPresenter>();
        services.AddSingleton<ILoginPresenter>(serviceProvider => serviceProvider.GetRequiredService<ConsoleLoginPresenter>());
        services.AddSingleton<ConsoleGameLaunchPresenter>();
        services.AddSingleton<IGameLaunchPresenter>(serviceProvider => serviceProvider.GetRequiredService<ConsoleGameLaunchPresenter>());
        services.AddSingleton<IGameFileTaskPresenter, ConsoleGameFileTaskPresenter>();
        services.AddSingleton(linuxSettingsStore);
        services.AddSingleton(tools);

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
    }

    /// <summary>
    ///     复制自上游 StartupHost.InitializeAccountsAsync.
    /// </summary>
    private static async Task<bool> InitializeAccountsAsync(IServiceProvider services, ISettingsStore settingsStore, ConsoleInteraction console)
    {
        var accountService = services.GetRequiredService<IAccountService>();

        accountService.Load();

        var applyResult = await accountService.InitializeCredProviderAsync(settingsStore.Settings.Account.CredType).ConfigureAwait(false);

        if (!applyResult.Succeeded)
        {
            console.Error(applyResult.UserMessage ?? "自动登录加密方式初始化失败");
            return false;
        }

        if (applyResult.WasFallbackApplied)
        {
            Log.Warning("凭据存储方式 {Requested} 不可用, 已回退到 {Applied}", applyResult.RequestedCredType, applyResult.AppliedCredType);
            settingsStore.Update(settings => settings.Account.CredType = applyResult.AppliedCredType);
        }

        settingsStore.Save();
        return true;
    }

    private static DalamudHostPaths CreateDalamudHostPaths(AppPaths appPaths) =>
        new
        (
            new DirectoryInfo(Path.Combine(appPaths.RoamingPath, "addon")),
            new DirectoryInfo(Path.Combine(appPaths.RoamingPath, "runtime")),
            new DirectoryInfo(Path.Combine(appPaths.RoamingPath, "dalamudAssets")),
            new DirectoryInfo(appPaths.RoamingPath),
            new DirectoryInfo(appPaths.RoamingPath),
            new DirectoryInfo(AppContext.BaseDirectory)
        );
}
