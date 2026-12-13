namespace XIVLauncher.Cli.Commands;

internal static class WineCommand
{
    public static async Task<int> RunAsync(CliContext context, WineOptions options)
    {
        switch (options.Action)
        {
            case "setup":
                await SetupAsync(context).ConfigureAwait(false);
                context.Console.Info("Wine 环境已就绪");
                return ExitCodes.SUCCESS;

            case "winecfg":
            {
                using var process = context.Tools.RunInPrefix("winecfg");
                await process.WaitForExitAsync().ConfigureAwait(false);
                return ExitCodes.SUCCESS;
            }

            case "kill":
                context.Tools.Kill();
                return ExitCodes.SUCCESS;

            default:
                throw new InvalidOperationException($"未知的 wine 操作: {options.Action}");
        }
    }

    /// <summary>
    ///     确保 wine 与 DXVK 已安装、前缀已初始化, 并设置前缀的 Windows 版本.
    /// </summary>
    public static async Task SetupAsync(CliContext context)
    {
        context.Console.Info("正在准备 wine 环境…");
        await context.Tools.EnsureTool(context.TempDirectory).ConfigureAwait(false);

        using var winecfg = context.Tools.RunInPrefix($"winecfg /v {(context.LinuxSettings.SetWin7 ? "win7" : "win10")}");
        await winecfg.WaitForExitAsync().ConfigureAwait(false);
    }
}
