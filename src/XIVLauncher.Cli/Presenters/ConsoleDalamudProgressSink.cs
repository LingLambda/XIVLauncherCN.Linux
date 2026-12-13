using XIVLauncher.Core.Utilities;
using XIVLauncher.Dalamud;

namespace XIVLauncher.Cli.Presenters;

public sealed class ConsoleDalamudProgressSink : IDalamudProgressSink
{
    private const string PHASE = "Dalamud";

    private readonly ConsoleInteraction console;
    private readonly ProgressReporter   progress;
    private          string?            lastMessage;

    public ConsoleDalamudProgressSink(ConsoleInteraction console)
    {
        this.console = console;
        progress     = new ProgressReporter(console);
    }

    public void ShowLoading() => console.Info("正在更新 Dalamud…");

    public void HideLoading() => progress.Reset();

    public void SetLoadingMessage(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || Interlocked.Exchange(ref lastMessage, message) == message)
            return;

        console.Info(message);
    }

    public void ReportLoadingProgress(long? size, long downloaded, double? progressPercent)
    {
        if (progressPercent is not { } percent || size is not { } total)
            return;

        var status = $"{APIHelper.BytesToString(downloaded)}/{APIHelper.BytesToString(total)}";
        progress.Report(PHASE, status, percent, $"{PHASE} {percent:F1}% {status}");
    }
}
