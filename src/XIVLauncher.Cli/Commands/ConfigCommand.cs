using Microsoft.Extensions.DependencyInjection;
using XIVLauncher.Accounts;
using XIVLauncher.Core.Utilities;

namespace XIVLauncher.Cli.Commands;

internal static class ConfigCommand
{
    public static int Run(CliContext context, ConfigOptions options) =>
        options.Action switch
        {
            "show"          => Show(context),
            "set-game-path" => SetGamePath(context, options.Path!),
            _               => throw new InvalidOperationException($"未知的 config 操作: {options.Action}")
        };

    private static int Show(CliContext context)
    {
        var settings       = context.SettingsStore.Settings;
        var accountService = context.Services.GetRequiredService<IAccountService>();

        Console.WriteLine($"数据目录:       {context.DataRoot}");
        Console.WriteLine($"启动器配置:     {context.AppPaths.ConfigPath}");
        Console.WriteLine($"Linux 配置:     {context.LinuxSettingsStore.FilePath}");
        Console.WriteLine($"游戏目录:       {settings.Game.GamePath?.FullName ?? "(未设置)"}");
        Console.WriteLine($"补丁目录:       {context.AppPaths.PatchPath.FullName}");
        Console.WriteLine($"Dalamud:        {(settings.Dalamud.Enabled ? "启用" : "禁用")}");
        Console.WriteLine($"凭据存储:       {settings.Account.CredType}");
        Console.WriteLine("账号:");

        if (accountService.Accounts.Count == 0)
            Console.WriteLine("  (无)");

        foreach (var account in accountService.Accounts)
        {
            var marker = account.ID == accountService.CurrentAccountID ? "*" : " ";
            Console.WriteLine($"  {marker} {account.ID}  {account.DisplayName}");
        }

        return ExitCodes.SUCCESS;
    }

    private static int SetGamePath(CliContext context, string path)
    {
        var fullPath = Path.GetFullPath(path);

        if (!GameHelpers.IsValidGamePath(fullPath))
        {
            context.Console.Error($"不是有效的游戏目录 (缺少 game/ffxiv_dx11.exe): {fullPath}");
            return ExitCodes.FAILED;
        }

        context.SettingsStore.Update(settings => settings.Game.GamePath = new DirectoryInfo(fullPath));
        context.Console.Info($"游戏目录已设置为: {fullPath}");
        return ExitCodes.SUCCESS;
    }
}
