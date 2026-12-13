using System.Diagnostics;

namespace XIVLauncher.Cli;

/// <summary>
///     进度输出节流: 终端上原地刷新 (最多每 200ms 一次, 阶段变化时换行);
///     非终端只在阶段变化、跨越 10%, 或 (进度不确定时) 状态文本变化时输出一行. 有确定进度时状态文本多为字节计数, 每次都变, 不作为输出依据.
/// </summary>
internal sealed class ProgressReporter(ConsoleInteraction console)
{
    private static readonly TimeSpan TerminalInterval = TimeSpan.FromMilliseconds(200);

    private readonly Lock sync = new();

    private string? lastPhase;
    private string? lastStatus;
    private int     lastDecile = -1;
    private long    lastWriteTimestamp;

    public void Report(string phase, string status, double? percent, string text)
    {
        lock (sync)
        {
            var phaseChanged = phase != lastPhase;

            if (console.IsStderrTerminal)
            {
                if (!phaseChanged && lastWriteTimestamp != 0 && Stopwatch.GetElapsedTime(lastWriteTimestamp) < TerminalInterval)
                    return;

                if (phaseChanged)
                    console.EndProgressLine();

                console.WriteProgress(text);
            }
            else
            {
                var decile = percent is { } p ? (int)Math.Floor(p / 10) : -1;
                var statusChanged = percent == null && status != lastStatus;
                if (!phaseChanged && !statusChanged && decile == lastDecile)
                    return;

                console.WriteLine(text);
                lastDecile = decile;
            }

            lastPhase          = phase;
            lastStatus         = status;
            lastWriteTimestamp = Stopwatch.GetTimestamp();
        }
    }

    public void Reset()
    {
        lock (sync)
        {
            console.EndProgressLine();
            lastPhase          = null;
            lastStatus         = null;
            lastDecile         = -1;
            lastWriteTimestamp = 0;
        }
    }
}
