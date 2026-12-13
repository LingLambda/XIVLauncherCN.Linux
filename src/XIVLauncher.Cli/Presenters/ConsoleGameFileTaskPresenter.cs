using XIVLauncher.Application.GameClientFiles;
using XIVLauncher.Linux;

namespace XIVLauncher.Cli.Presenters;

public sealed class ConsoleGameFileTaskPresenter(ConsoleInteraction console) : IGameFileTaskPresenter
{
    public IGameFileTaskSession CreateSession() =>
        new ConsoleGameFileTaskSession(console);

    public Task<bool> EnsureGameFilesNotInUseAsync(DirectoryInfo gamePath, Func<int, string> messageFactory)
    {
        while (true)
        {
            var pids = WineGameProcesses.FindGameProcessIds();
            if (pids.Count == 0)
                return Task.FromResult(true);

            console.Warn(messageFactory(pids.Count));
            console.WriteLine($"    ffxiv_dx11.exe (PID: {string.Join(", ", pids)})");

            switch (console.Choose("游戏文件正在被使用", ["刷新", "忽略", "取消"], 2))
            {
                case 0:
                    continue;
                case 1:
                    return Task.FromResult(true);
                default:
                    return Task.FromResult(false);
            }
        }
    }
}

public sealed class ConsoleGameFileTaskSession : IGameFileTaskSession
{
    private readonly ConsoleInteraction console;
    private readonly ProgressReporter   progress;

    private Action? cancelHandler;
    private int     cancelPresses;

    public ConsoleGameFileTaskSession(ConsoleInteraction console)
    {
        this.console = console;
        progress     = new ProgressReporter(console);
        Console.CancelKeyPress += OnCancelKeyPress;
    }

    public void Show() { }

    public void ApplySnapshot(GameClientFileTaskSnapshot snapshot)
    {
        var percent = snapshot.IsProgressIndeterminate ? (double?)null : snapshot.Progress;
        progress.Report(snapshot.PhaseText, snapshot.StatusText, percent, Compose(snapshot, percent));
    }

    public void SetCancelHandler(Action? handler) => cancelHandler = handler;

    public Task<GameClientFileTaskWindowAction> WaitForChoiceAsync(GameClientFileTaskSnapshot snapshot)
    {
        PrintSnapshot(snapshot);

        var buttons = new List<(string Text, GameClientFileTaskWindowAction Action)>();
        if (snapshot is { IsPrimaryButtonVisible: true, IsPrimaryButtonEnabled: true })
            buttons.Add((snapshot.PrimaryButtonText, GameClientFileTaskWindowAction.Primary));
        if (snapshot is { IsSecondaryButtonVisible: true, IsSecondaryButtonEnabled: true })
            buttons.Add((snapshot.SecondaryButtonText, GameClientFileTaskWindowAction.Secondary));
        if (snapshot is { IsCloseButtonVisible: true, IsCloseButtonEnabled: true })
            buttons.Add((snapshot.CloseButtonText, GameClientFileTaskWindowAction.Close));

        if (buttons.Count == 0)
            return Task.FromResult(GameClientFileTaskWindowAction.Close);

        var preferred    = console.AssumeYes ? GameClientFileTaskWindowAction.Primary : GameClientFileTaskWindowAction.Close;
        var defaultIndex = buttons.FindIndex(b => b.Action == preferred);
        if (defaultIndex < 0)
            defaultIndex = console.AssumeYes ? 0 : buttons.Count - 1;

        var index = console.Choose("请选择操作", buttons.Select(b => b.Text).ToList(), defaultIndex);
        return Task.FromResult(buttons[index].Action);
    }

    public Task WaitForCloseAsync(GameClientFileTaskSnapshot snapshot)
    {
        PrintSnapshot(snapshot);
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        Console.CancelKeyPress -= OnCancelKeyPress;
        progress.Reset();
        return ValueTask.CompletedTask;
    }

    private void PrintSnapshot(GameClientFileTaskSnapshot snapshot)
    {
        progress.Reset();

        foreach (var text in new[] { snapshot.Title, snapshot.PhaseText, snapshot.DetailText, snapshot.StatusText })
        {
            if (!string.IsNullOrWhiteSpace(text))
                console.WriteLine(text);
        }
    }

    private void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs e)
    {
        // 第一次 Ctrl+C 请求取消任务; 第二次不拦截, 直接结束进程
        if (Interlocked.Increment(ref cancelPresses) > 1)
            return;

        e.Cancel = true;
        console.Warn("正在取消… (再按一次 Ctrl+C 强制退出)");
        cancelHandler?.Invoke();
    }

    private static string Compose(GameClientFileTaskSnapshot snapshot, double? percent)
    {
        IEnumerable<string> parts =
        [
            snapshot.PhaseText,
            percent is { } p ? $"{p:F1}%" : "",
            snapshot.StatusText,
            snapshot.SpeedText,
            snapshot.EtaText
        ];

        return string.Join(' ', parts.Where(part => !string.IsNullOrWhiteSpace(part)));
    }
}
