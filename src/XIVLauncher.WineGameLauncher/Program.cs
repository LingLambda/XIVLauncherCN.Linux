using System.Diagnostics;
using Serilog;
using Serilog.Events;
using XIVLauncher.Core;
using XIVLauncher.Game;
using XIVLauncher.Game.Exceptions;

// 在 wine 中以上游 Windows 不加载 Dalamud 时的方式启动游戏: 挂起创建进程, 写入 sdologin 参数修复 (GameArgumentInterop.Fixer) 后恢复,
// 等待游戏窗口出现. 缺少该修复时游戏会调用自带的盛趣登录模块, 在 wine 中无限重试 SDOLInitialize.
//
// 用法: xlcn-game-launcher.exe <工作目录> <游戏 exe> <DPI 感知> <游戏参数>   (路径为 Windows 路径)
// 标准输出只用于向 xlcn 报告启动结果 (协议见 src/XIVLauncher.Game/Linux/NativeACLFix.cs), 日志写入标准错误. 启动成功后等待游戏退出, 以游戏的退出码退出.

Log.Logger = new LoggerConfiguration()
             .MinimumLevel.Verbose()
             .WriteTo.Console(standardErrorFromLevel: LogEventLevel.Verbose)
             .CreateLogger();

if (args.Length != 4 || !Enum.TryParse<DPIAwareness>(args[2], out var dpiAwareness))
{
    Console.Error.WriteLine("用法: xlcn-game-launcher.exe <工作目录> <游戏 exe> <DPI 感知> <游戏参数>");
    return 2;
}

Process? game = null;

try
{
    NativeACLFix.LaunchGame
    (
        args[0],
        args[1],
        args[3],
        new Dictionary<string, string>(),
        dpiAwareness,
        process =>
        {
            game = process;
            new GameArgumentInterop.Fixer(process).Fix();
        }
    );
}
catch (Exception ex)
{
    Log.Error(ex, "启动游戏失败");

    var failure = ex switch
    {
        GameExitedException => $"exited {game!.ExitCode}",
        TimeoutException    => "timeout",
        _                   => $"error {ex.Message.ReplaceLineEndings(" ")}"
    };
    Console.WriteLine($"XLCN_GAME_FAILED {failure}");
    return 1;
}

Console.WriteLine("XLCN_GAME_STARTED");

game!.WaitForExit();
return game.ExitCode;
