using Microsoft.Extensions.DependencyInjection;
using XIVLauncher.Accounts;
using XIVLauncher.Application.Login;
using XIVLauncher.Cli.Presenters;
using XIVLauncher.Game;
using XIVLauncher.Login.Models;

namespace XIVLauncher.Cli.Commands;

/// <summary>
///     login 与 launch 共用的登录流程, 返回登录成功后的游戏启动上下文.
/// </summary>
internal sealed class LoginFlow(CliContext context)
{
    private readonly ILoginUseCase         loginUseCase   = context.Services.GetRequiredService<ILoginUseCase>();
    private readonly ConsoleLoginPresenter presenter      = context.Services.GetRequiredService<ConsoleLoginPresenter>();
    private readonly IAccountService       accountService = context.Services.GetRequiredService<IAccountService>();
    private readonly ConsoleInteraction    console        = context.Console;

    public async Task<GameLaunchContext?> RunAsync(LoginMethod method, string? user)
    {
        switch (method)
        {
            case LoginMethod.Auto:
            {
                var account = string.IsNullOrWhiteSpace(user) ?
                                  accountService.CurrentAccount :
                                  accountService.FindAccount(user, XIVAccountType.Sdo);

                // 与 WPF 启动时的自动登录条件一致: 已保存登录会话且开启快速登录
                if (account is { AccountType: XIVAccountType.Sdo, QuickLoginEnabled: true, LoginSessionSecret.Length: > 0 })
                {
                    console.Info($"正在恢复 {account.DisplayName} 的登录会话…");

                    if (await LoginAsync(LoginType.Slide, account.UserName, string.Empty, true).ConfigureAwait(false) is { } restored)
                        return restored;

                    console.Info("自动登录未完成, 改用扫码登录");
                }

                return await LoginWithQrCodeAsync(user).ConfigureAwait(false);
            }

            case LoginMethod.Qr:
                return await LoginWithQrCodeAsync(user).ConfigureAwait(false);

            case LoginMethod.Password:
            {
                if (ResolveUser(user) is not { } username)
                    return null;

                var password = console.ReadSecret("密码: ");
                if (password == null)
                    return null;

                return await LoginAsync(LoginType.Static, username, password, false).ConfigureAwait(false);
            }

            case LoginMethod.Push:
                return ResolveUser(user) is { } pushUser ?
                           await LoginAsync(LoginType.Slide, pushUser, string.Empty, false).ConfigureAwait(false) :
                           null;

            case LoginMethod.Quick:
                return ResolveUser(user) is { } quickUser ?
                           await LoginAsync(LoginType.QuickLogin, quickUser, string.Empty, false).ConfigureAwait(false) :
                           null;

            default:
                throw new ArgumentOutOfRangeException(nameof(method), method, null);
        }
    }

    private async Task<GameLaunchContext?> LoginWithQrCodeAsync(string? user)
    {
        while (true)
        {
            if (await LoginAsync(LoginType.QRCode, user ?? string.Empty, string.Empty, false).ConfigureAwait(false) is { } result)
                return result;

            if (!presenter.QrCodeExpired || !console.IsInteractive || !console.Confirm("二维码已过期, 重新获取?", true))
                return null;
        }
    }

    private async Task<GameLaunchContext?> LoginAsync(LoginType loginType, string username, string password, bool automatic)
    {
        presenter.Invoke
        (() =>
            {
                presenter.CurrentGameLaunchContext = null;
                presenter.SelectedLoginType        = loginType;
                presenter.Username                 = username;
                presenter.Password                 = password;
            }
        );

        await loginUseCase.StartLoginAsync
        (
            new LoginRequest
            {
                LoginType         = loginType,
                Username          = username,
                Password          = password,
                QuickLoginEnabled = presenter.IsFastLogin,
                ReadWeGameInfo    = false,
                Action            = LoginAfterAction.Start,
                IsAutomaticLogin  = automatic
            }
        ).ConfigureAwait(false);

        return presenter.CurrentGameLaunchContext;
    }

    private string? ResolveUser(string? user)
    {
        if (!string.IsNullOrWhiteSpace(user))
            return user.Trim();

        var current = accountService.CurrentAccount is { AccountType: XIVAccountType.Sdo } account ? account.UserName : null;

        if (!console.IsInteractive)
        {
            if (!string.IsNullOrWhiteSpace(current))
                return current;

            console.Error("需要通过 --user 指定账号");
            return null;
        }

        var input = console.ReadLine(string.IsNullOrWhiteSpace(current) ? "账号: " : $"账号 [{current}]: ")?.Trim();

        var resolved = string.IsNullOrEmpty(input) ? current : input;
        if (string.IsNullOrWhiteSpace(resolved))
            console.Error("未输入账号");

        return string.IsNullOrWhiteSpace(resolved) ? null : resolved;
    }
}
