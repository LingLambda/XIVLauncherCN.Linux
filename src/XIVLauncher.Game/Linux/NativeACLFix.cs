using System.Diagnostics;
using Serilog;
using XIVLauncher.Core;
using XIVLauncher.Game.Exceptions;
using XIVLauncher.Linux;

namespace XIVLauncher.Game;

/// <summary>
///     Linux 替换实现: 不加载 Dalamud 时启动游戏.
///     上游在 beforeResume 中对挂起的游戏进程写入 sdologin 参数修复 (GameArgumentInterop.Fixer), 这需要 Windows 进程 API,
///     因此交给在 wine 中运行的 xlcn-game-launcher.exe (src/XIVLauncher.WineGameLauncher), 它执行上游 Windows 的同一路径.
///     调用方传入的 beforeResume 只能在 Windows 进程上执行, 这里不调用.
/// </summary>
/// <remarks>
///     协议: 启动器在游戏窗口出现后向标准输出写入 <c>XLCN_GAME_STARTED</c>, 失败时写入
///     <c>XLCN_GAME_FAILED exited &lt;退出码&gt;</c>、<c>XLCN_GAME_FAILED timeout</c> 或 <c>XLCN_GAME_FAILED error &lt;消息&gt;</c>;
///     启动成功后启动器等待游戏退出, 并以游戏的退出码退出, 因此返回的启动器进程可代替游戏进程等待与读取退出码.
/// </remarks>
public static class NativeACLFix
{
    private const string GAME_LAUNCHER_EXE = "xlcn-game-launcher.exe";
    private const string STARTED           = "XLCN_GAME_STARTED";
    private const string FAILED_PREFIX     = "XLCN_GAME_FAILED ";

    // 启动器自身等待游戏窗口最多 30 秒, 另留出 wine 启动的时间
    private static readonly TimeSpan LaunchResultTimeout = TimeSpan.FromMinutes(2);

    public static Process LaunchGame
    (
        string                      workingDir,
        string                      exePath,
        string                      arguments,
        IDictionary<string, string> envVars,
        DPIAwareness                dpiAwareness,
        Action<Process>             beforeResume
    )
    {
        var tools = LinuxPlatform.Compatibility;
        if (!tools.IsToolReady)
            throw new InvalidOperationException("Wine 环境未就绪, 请先运行 xlcn wine setup");

        var launcher = Path.Combine(AppContext.BaseDirectory, GAME_LAUNCHER_EXE);
        if (!File.Exists(launcher))
            throw new FileNotFoundException("缺少游戏启动器", launcher);

        string wineWorkingDir = "", wineExePath = "";
        Parallel.Invoke
        (
            () => wineWorkingDir = tools.ToWinePath(workingDir),
            () => wineExePath    = tools.ToWinePath(exePath)
        );

        var process = tools.RunInPrefix
        (
            [launcher, wineWorkingDir, wineExePath, dpiAwareness.ToString(), arguments],
            workingDir,
            envVars,
            redirectOutput: true,
            writeLog: true
        );

        string result;

        try
        {
            result = ReadLaunchResult(process);
        }
        catch
        {
            process.Kill(true);
            process.Dispose();
            throw;
        }

        if (result == STARTED)
            return process;

        process.WaitForExit();
        var exitCode = process.ExitCode;
        process.Dispose();

        var failure = result[FAILED_PREFIX.Length..];
        Log.Error("[GameLauncher] 启动游戏失败: {Failure}", failure);

        throw failure.Split(' ', 2) switch
        {
            ["exited", var code] => new GameExitedException(int.Parse(code)),
            ["timeout"]          => new TimeoutException("等待游戏窗口出现超时"),
            [_, var message]     => new InvalidOperationException($"启动游戏失败: {message}"),
            _                    => new InvalidOperationException($"启动游戏失败 (启动器退出码 {exitCode})")
        };
    }

    /// <summary>
    ///     读取启动器标准输出直到出现启动结果; 其余输出 (包括游戏继承的标准输出) 在后台持续排空并记录.
    ///     输出结束仍无结果时视为启动器异常退出.
    /// </summary>
    private static string ReadLaunchResult(Process launcher)
    {
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = Task.Run
        (async () =>
            {
                try
                {
                    while (await launcher.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
                    {
                        if (line == STARTED || line.StartsWith(FAILED_PREFIX, StringComparison.Ordinal))
                            result.TrySetResult(line);
                        else
                            Log.Verbose("[GameLauncher] {Line}", line);
                    }

                    result.TrySetResult($"{FAILED_PREFIX}error 游戏启动器意外退出");
                }
                catch (Exception ex)
                {
                    result.TrySetException(ex);
                }
            }
        );

        return result.Task.WaitAsync(LaunchResultTimeout).GetAwaiter().GetResult();
    }
}
