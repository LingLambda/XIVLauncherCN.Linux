using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Serilog;
using XIVLauncher.Linux;
using XIVLauncher.Linux.Wine;

namespace XIVLauncher.Dalamud;

/// <summary>
///     Linux 替换实现: 在 wine 前缀中运行 Dalamud.Injector, 参照 goatcorp UnixDalamudRunner.
/// </summary>
public class DalamudInjector : IDalamudRunner
{
    private static readonly TimeSpan InjectorOutputTimeout = TimeSpan.FromSeconds(30);

    public static void Inject
    (
        FileInfo                    runner,
        int                         gamePid,
        IDictionary<string, string> environment,
        DalamudStartInfo            startInfo,
        bool                        safeMode       = false,
        bool                        noThirdPlugins = false,
        bool                        elevate        = false
    ) =>
        throw new PlatformNotSupportedException("Linux 版暂不支持向已运行的游戏注入 Dalamud");

    public Process? Run
    (
        FileInfo                    runner,
        bool                        fakeLogin,
        bool                        noPlugins,
        bool                        noThirdPlugins,
        FileInfo                    gameEXE,
        string                      gameArgs,
        IDictionary<string, string> environment,
        DalamudLoadMethod           loadMethod,
        DalamudStartInfo            dalamudStartInfo
    )
    {
        if (gameEXE == null)
            throw new ArgumentNullException(nameof(gameEXE), "Game path was null");

        if (dalamudStartInfo == null)
            throw new ArgumentNullException(nameof(dalamudStartInfo), "StartInfo was null");

        if (dalamudStartInfo.TroubleshootingPackData == null)
            throw new ArgumentNullException(nameof(dalamudStartInfo), "TS data was null");

        try
        {
            var tools = LinuxPlatform.Compatibility;
            if (!tools.IsToolReady)
                throw new InvalidOperationException("Wine 环境未就绪, 请先运行 xlcn wine setup");

            string gameExePath = "", workingDirectory = "", configurationPath = "", loggingPath = "",
                   pluginDirectory = "", assetDirectory = "", launcherDirectory = "", runtimePath = "";

            Parallel.Invoke
            (
                () => gameExePath       = ToWinePath(tools, gameEXE.FullName),
                () => workingDirectory  = ToWinePath(tools, dalamudStartInfo.WorkingDirectory),
                () => configurationPath = ToWinePath(tools, dalamudStartInfo.ConfigurationPath),
                () => loggingPath       = ToWinePath(tools, dalamudStartInfo.LoggingPath),
                () => pluginDirectory   = ToWinePath(tools, dalamudStartInfo.PluginDirectory),
                () => assetDirectory    = ToWinePath(tools, dalamudStartInfo.AssetDirectory),
                () => launcherDirectory = ToWinePath(tools, dalamudStartInfo.LauncherDirectory),
                () => runtimePath       = ToWinePath(tools, LinuxPlatform.DalamudRuntimeDirectory.FullName)
            );

            // 上游已按 Linux 路径写入这两个键 (宿主环境如 NixOS 的 DOTNET_ROOT 在 wine 内同样无效), 这里无条件覆盖为 wine 路径
            environment["DALAMUD_RUNTIME"] = runtimePath;
            environment["DOTNET_ROOT"]     = runtimePath;

            var launchArguments = new List<string>
            {
                DalamudInjectorArgs.LAUNCH,
                DalamudInjectorArgs.Mode(loadMethod == DalamudLoadMethod.EntryPoint ? "entrypoint" : "inject"),
                DalamudInjectorArgs.Game(gameExePath),
                DalamudInjectorArgs.WorkingDirectory(workingDirectory),
                DalamudInjectorArgs.ConfigurationPath(configurationPath),
                DalamudInjectorArgs.LoggingPath(loggingPath),
                DalamudInjectorArgs.PluginDirectory(pluginDirectory),
                DalamudInjectorArgs.AssetDirectory(assetDirectory),
                DalamudInjectorArgs.ClientLanguage(4),
                DalamudInjectorArgs.DelayInitialize(dalamudStartInfo.DelayInitializeMs),
                DalamudInjectorArgs.TsPackB64(Convert.ToBase64String(Encoding.UTF8.GetBytes(dalamudStartInfo.TroubleshootingPackData))),
                DalamudInjectorArgs.LauncherDirectory(launcherDirectory)
            };

            // 不传 HandleOwner (Windows 句柄继承) 与 MANAGED_RESTART (其退出码协议依赖 RestartMonitor 的 WMI 查询, Linux 上不可用)
            if (loadMethod == DalamudLoadMethod.ACLonly)
                launchArguments.Add(DalamudInjectorArgs.WITHOUT_DALAMUD);

            if (fakeLogin)
                launchArguments.Add(DalamudInjectorArgs.FAKE_ARGUMENTS);

            if (noPlugins)
                launchArguments.Add(DalamudInjectorArgs.NO_PLUGIN);

            if (noThirdPlugins)
                launchArguments.Add(DalamudInjectorArgs.NO_THIRD_PARTY);

            launchArguments.Add("--");
            launchArguments.Add(gameArgs);

            // 注入器进程由 ReadPidLine 的后台读取任务在输出结束后释放
            var injector = tools.RunInPrefix
            (
                $"\"{runner.FullName}\" {string.Join(" ", launchArguments)}",
                runner.DirectoryName ?? "",
                environment,
                redirectOutput: true,
                writeLog: true
            );

            var output = ReadPidLine(injector);
            Log.Information("=> Dalamud.Injector output: {Output}", output);

            DalamudConsoleOutput? consoleOutput;

            try
            {
                consoleOutput = JsonSerializer.Deserialize<DalamudConsoleOutput>(output);
            }
            catch (JsonException ex)
            {
                Log.Error(ex, "=> Couldn't parse Dalamud output: {Output}", output);
                return null;
            }

            if (consoleOutput == null)
            {
                Log.Error("=> Couldn't parse Dalamud output: {Output}", output);
                return null;
            }

            var unixPid = tools.GetUnixProcessId(consoleOutput.Pid);

            if (unixPid == 0)
            {
                Log.Error("无法获取游戏的 Linux 进程 ID (需要带 winedbg procmap 补丁的 wine-xiv)");
                return null;
            }

            using (var gameProcess = Process.GetProcessById(unixPid))
                Log.Verbose("=> Got game process {Name} with Unix pid {UnixPid} and Wine pid {WinePid}", gameProcess.ProcessName, unixPid, consoleOutput.Pid);

            // 上游在游戏退出后读取 ExitCode, 而 .NET 在 Linux 上无法获取非子进程的退出码.
            // 因此返回一个子进程监视器: tail --pid 在游戏退出时以 0 退出, Dalamud 路径下不会触发 TreatNonZeroExitCodeAsFailure.
            var watcher = new ProcessStartInfo("tail") { UseShellExecute = false };
            watcher.ArgumentList.Add($"--pid={unixPid}");
            watcher.ArgumentList.Add("-f");
            watcher.ArgumentList.Add("/dev/null");

            return Process.Start(watcher) ?? throw new DalamudRunnerException("无法启动游戏进程监视器");
        }
        catch (Exception ex) when (ex is not DalamudRunnerException)
        {
            throw new DalamudRunnerException("Error trying to start Dalamud.", ex);
        }
    }

    private static string ToWinePath(CompatibilityTools tools, string unixPath) =>
        tools.UnixToWinePath(unixPath) ?? throw new InvalidOperationException($"无法转换为 wine 路径: {unixPath}");

    /// <summary>
    ///     读取注入器标准输出, 返回第一行包含 pid 的输出; 之后的输出继续在后台排空并记录, 结束后释放进程对象.
    /// </summary>
    private static string ReadPidLine(Process injector)
    {
        var pidLine = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = Task.Run
        (async () =>
            {
                try
                {
                    while (await injector.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
                    {
                        Log.Verbose("[Dalamud.Injector] {Line}", line);

                        if (line.Contains("pid"))
                            pidLine.TrySetResult(line);
                    }

                    pidLine.TrySetException(new DalamudRunnerException("Timed out reading injector output stream"));
                }
                catch (Exception ex)
                {
                    pidLine.TrySetException(new DalamudRunnerException("Timed out reading injector output stream", ex));
                }
                finally
                {
                    await injector.WaitForExitAsync().ConfigureAwait(false);
                    injector.Dispose();
                }
            }
        );

        if (!pidLine.Task.Wait(InjectorOutputTimeout))
            throw new DalamudRunnerException("Timed out reading injector output stream");

        return pidLine.Task.GetAwaiter().GetResult();
    }
}
