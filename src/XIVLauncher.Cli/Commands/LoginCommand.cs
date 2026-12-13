namespace XIVLauncher.Cli.Commands;

internal static class LoginCommand
{
    public static async Task<int> RunAsync(CliContext context, LoginOptions options)
    {
        var launchContext = await new LoginFlow(context).RunAsync(options.Method, options.User).ConfigureAwait(false);
        return launchContext != null ? ExitCodes.SUCCESS : ExitCodes.FAILED;
    }
}
