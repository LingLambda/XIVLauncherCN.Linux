using Microsoft.Extensions.DependencyInjection;
using XIVLauncher.Accounts;
using XIVLauncher.Application.GameClientFiles;
using XIVLauncher.Game;
using XIVLauncher.GamePatch.Repair;

namespace XIVLauncher.Cli.Commands;

internal static class FileTaskCommand
{
    public static async Task<int> RunAsync(CliContext context, GameClientFileTaskKind kind)
    {
        var console     = context.Console;
        var accountType = context.Services.GetRequiredService<IAccountService>().CurrentAccount?.AccountType ?? XIVAccountType.Sdo;
        var gamePath    = context.SettingsStore.Settings.Game.GetGamePath(accountType);

        if (gamePath is not { Exists: true })
        {
            console.Error($"游戏目录无效: {gamePath?.FullName ?? "(未设置)"}. 请用 xlcn config set-game-path 指向已安装的游戏");
            return ExitCodes.FAILED;
        }

        // 目录不可写时上游会改用 runas 提权进程 + SharedMemory 打补丁, 在 Linux 上不可用
        if (kind is GameClientFileTaskKind.Update or GameClientFileTaskKind.Repair && GameRepairer.AdminAccessRequired(gamePath.FullName))
        {
            console.Error($"游戏目录不可写: {gamePath.FullName} (Linux 版不支持提权打补丁, 请修正目录权限)");
            return ExitCodes.FAILED;
        }

        var result = await context.Services.GetRequiredService<GameClientFileUseCase>()
                                  .RunAsync(kind, accountType, CancellationToken.None)
                                  .ConfigureAwait(false);

        if (result.Status != GameClientFileTaskResultStatus.Success)
            return ExitCodes.FAILED;

        console.Info("可运行 xlcn launch 启动游戏");
        return ExitCodes.SUCCESS;
    }
}
