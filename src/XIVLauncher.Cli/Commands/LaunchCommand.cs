using Microsoft.Extensions.DependencyInjection;
using XIVLauncher.Application.GameLaunch;
using XIVLauncher.Dalamud;
using XIVLauncher.Login.Models;

namespace XIVLauncher.Cli.Commands;

internal static class LaunchCommand
{
    public static async Task<int> RunAsync(CliContext context, LaunchOptions options)
    {
        await WineCommand.SetupAsync(context).ConfigureAwait(false);

        // 与 WPF 启动时一致: 后台更新 Dalamud, DalamudSession.EnsureReadyAsync 会等待其完成
        if (context.SettingsStore.Settings.Dalamud.Enabled && !options.NoDalamud)
            context.Services.GetRequiredService<IDalamudService>().RunUpdater();

        var launchContext = await new LoginFlow(context).RunAsync(options.Method, options.User).ConfigureAwait(false);
        if (launchContext == null)
            return ExitCodes.FAILED;

        var action = options switch
        {
            { NoDalamud: true } => LoginAfterAction.StartWithoutDalamud,
            { NoPlugins: true } => LoginAfterAction.StartWithoutPlugins,
            { NoThird: true }   => LoginAfterAction.StartWithoutThird,
            _                   => LoginAfterAction.Start
        };

        var launched = await context.Services.GetRequiredService<IGameLaunchUseCase>()
                                    .LaunchGameWithRetryLoopAsync(launchContext, action)
                                    .ConfigureAwait(false);

        return launched ? ExitCodes.SUCCESS : ExitCodes.FAILED;
    }
}
