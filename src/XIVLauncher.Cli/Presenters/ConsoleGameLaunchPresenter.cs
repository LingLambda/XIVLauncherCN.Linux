using XIVLauncher.Application.GameLaunch;

namespace XIVLauncher.Cli.Presenters;

public sealed class ConsoleGameLaunchPresenter(ConsoleInteraction console) : IGameLaunchPresenter
{
    public bool HadError { get; private set; }

    public Task ShowMessageAsync(string title, string message, GameLaunchMessageKind kind)
    {
        switch (kind)
        {
            case GameLaunchMessageKind.Error:
                HadError = true;
                console.Error(message);
                break;
            case GameLaunchMessageKind.Warning:
                console.Warn(message);
                break;
            default:
                console.Info(message);
                break;
        }

        return Task.CompletedTask;
    }

    public Task<bool> ConfirmGamePatchInstallAsync() =>
        Task.FromResult(console.Confirm("检测到游戏更新, 是否立即安装?", true));

    public Task<bool> ConfirmContinueWithoutDalamudAsync(string message)
    {
        console.Warn(message);
        return Task.FromResult(console.Confirm("不加载 Dalamud 继续启动?", false));
    }

    public Task<GameLaunchFailureChoice> ShowLaunchFailuresAsync(IReadOnlyList<GameLaunchFailure> failures)
    {
        HadError = true;

        foreach (var failure in failures)
        {
            console.Error(failure.Summary);

            if (!string.IsNullOrWhiteSpace(failure.Actionable))
                console.WriteLine($"    => {failure.Actionable}");

            if (!string.IsNullOrWhiteSpace(failure.Description))
                console.WriteLine(failure.Description);
        }

        List<(string Text, GameLaunchFailureChoice Choice)> options =
        [
            ("重试", GameLaunchFailureChoice.Retry),
            ("关闭", GameLaunchFailureChoice.Close)
        ];

        if (failures.Any(f => f.CanTerminateProcessesAndRetry))
            options.Add(("结束相关进程后重试", GameLaunchFailureChoice.TerminateProcessesAndRetry));

        var index = console.Choose("启动游戏失败", options.Select(o => o.Text).ToList(), 1);
        return Task.FromResult(options[index].Choice);
    }

    public Task<GameExitChoice> ConfirmRestartAfterAbnormalExitAsync(uint exitCode)
    {
        var index = console.Choose($"游戏异常退出 (0x{exitCode:X}), 是否重启?", ["重启", "关闭", "不再询问"], 1);

        return Task.FromResult
        (
            index switch
            {
                0 => GameExitChoice.Restart,
                2 => GameExitChoice.DontAskAgain,
                _ => GameExitChoice.Close
            }
        );
    }

    public Task ShowCompanionAppFailureAsync(Exception exception)
    {
        console.Warn($"启动辅助程序失败: {exception.Message}");
        return Task.CompletedTask;
    }

    public void SetBusy(bool isBusy) { }

    public void SetLoggingIn(bool isLoggingIn) { }

    public void HideLauncher() => console.Info("游戏已启动, 等待游戏退出…");

    public void ActivateLauncher() { }

    public void RefreshGameVersion() { }
}
