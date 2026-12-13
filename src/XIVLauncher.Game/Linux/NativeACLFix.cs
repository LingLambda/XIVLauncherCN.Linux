using System.Diagnostics;
using Serilog;
using XIVLauncher.Core;
using XIVLauncher.Linux;

namespace XIVLauncher.Game;

/// <summary>
///     Linux 替换实现: 不加载 Dalamud 时直接通过 wine 启动游戏. wine64 进程即游戏进程, 且为本进程的子进程, 可读取退出码.
/// </summary>
public static class NativeACLFix
{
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

        // beforeResume 仅用于对挂起的 Windows 进程做 WeGame 参数内存修复, 对 wine 启动的进程不适用; DPI 感知由 wine 处理
        Log.Debug("[NativeACLFix] Linux 下跳过 beforeResume 回调 (DPI 感知: {DpiAwareness})", dpiAwareness);

        return tools.RunInPrefix($"\"{exePath}\" {arguments}", workingDir, envVars, writeLog: true);
    }
}
