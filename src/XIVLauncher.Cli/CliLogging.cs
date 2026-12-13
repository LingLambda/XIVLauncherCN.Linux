using System.Text.RegularExpressions;
using Serilog;
using Serilog.Enrichers.Sensitive;
using Serilog.Events;

namespace XIVLauncher.Cli;

internal static class CliLogging
{
    // RestartMonitor 每 200ms 通过 WMI 查找崩溃处理器, 在 Linux 上必然失败; 只写入日志文件, 不刷屏到终端
    private const string CRASH_HANDLER_QUERY_FAILED_TEMPLATE = "查询 Dalamud 崩溃处理器进程失败";

    public static void Setup(string logPath, bool verbose)
    {
        var fileLevel    = verbose ? LogEventLevel.Verbose : LogEventLevel.Information;
        var consoleLevel = verbose ? LogEventLevel.Verbose : LogEventLevel.Warning;

        Log.Logger = new LoggerConfiguration()
                     .MinimumLevel.Is(fileLevel)
                     .Enrich.WithSensitiveDataMasking
                     (o =>
                         {
                             o.MaskingOperators =
                             [
                                 new SeEncryptedArgsMaskingOperator(),
                                 new SeTestSidMaskingOperator()
                             ];
                         }
                     )
                     .WriteTo.Async(a => a.File(logPath, shared: true))
                     .WriteTo.Logger
                     (console => console
                                 .Filter.ByExcluding(e => e.MessageTemplate.Text == CRASH_HANDLER_QUERY_FAILED_TEMPLATE)
                                 .WriteTo.Console(restrictedToMinimumLevel: consoleLevel, standardErrorFromLevel: LogEventLevel.Verbose)
                     )
                     .CreateLogger();
    }

    // 以下两个脱敏规则复制自上游 XIVLauncher/Support/LogInit.cs
    private class SeTestSidMaskingOperator() : RegexMaskingOperator(TEST_SID_PATTERN, RegexOptions.IgnoreCase | RegexOptions.Compiled)
    {
        private const string TEST_SID_PATTERN =
            @"(?:DEV\.TestSID=\S+)|(ULS21-[a-z0-9]+)";

        protected override bool ShouldMaskInput(string input) =>
            input != "DEV.TestSID=0";
    }

    private class SeEncryptedArgsMaskingOperator() : RegexMaskingOperator(ENCRYPTED_ARGS_PATTERN, RegexOptions.IgnoreCase | RegexOptions.Compiled)
    {
        private const string ENCRYPTED_ARGS_PATTERN =
            @"(?:\/\/\*\*sqex[0-9]+\S+\/\/)";
    }
}
