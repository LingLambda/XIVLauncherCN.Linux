using XIVLauncher.Accounts;
using XIVLauncher.Application.GameClientFiles;
using XIVLauncher.Application.Login;
using XIVLauncher.Login.Client;
using XIVLauncher.Login.Models;
using XIVLauncher.Login.Workflow;
using XIVLauncher.Settings;

namespace XIVLauncher.Cli.Presenters;

public sealed class ConsoleLoginPresenter
(
    ISettingsStore     settingsStore,
    IAccountService    accountService,
    ConsoleInteraction console
) : ILoginPresenter
{
    private readonly Lock sync = new();

    public bool IsLoggingIn { get; set; }

    public bool IsEnabled { get; set; } = true;

    public LoginFlowCard CurrentCard { get; private set; } = LoginFlowCard.MainPage;

    public LoginType SelectedLoginType { get; set; } = LoginType.QRCode;

    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public bool IsFastLogin => settingsStore.Settings.Game.FastLogin;

    public bool IsReadWeGameInfo => false;

    public GameLaunchContext? CurrentGameLaunchContext { get; set; }

    public bool QrCodeExpired { get; private set; }

    public bool HadError { get; set; }

    public void Invoke(Action action)
    {
        lock (sync)
            action();
    }

    public void SwitchCard(LoginFlowCard card)
    {
        if (card == CurrentCard)
            return;

        CurrentCard = card;

        switch (card)
        {
            case LoginFlowCard.ScanQRCode:
                console.Info("请使用盛趣/叨鱼 App 扫描二维码");
                break;
            case LoginFlowCard.Logining:
                console.Info("正在登录…");
                break;
        }
    }

    public void SetQrCodeExpired() => QrCodeExpired = true;

    public void ResetQrCodeExpired() => QrCodeExpired = false;

    public void ShowSnackbar(string message) => console.Info(message);

    public void Activate() { }

    public void ClearLoginMessage() { }

    public void SetLoginMessage(string message)
    {
        if (!string.IsNullOrWhiteSpace(message))
            console.Info(message);
    }

    public void UpdateDashboard(LoginResult loginResult) =>
        console.Info($"登录成功: {accountService.CurrentAccount?.DisplayName}");

    public void RefreshGameVersion() { }

    public void RefreshAccountSwitcher(string currentAccountID) { }

    public void OnLoginFlowCompleted() { }

    public ILoginWorkflowUI CreateWorkflowInteraction() =>
        new ConsoleLoginWorkflowUI(console, settingsStore);

    public Task<bool> ConfirmGameClientFileTaskAsync(GameClientFileTaskKind kind)
    {
        // 上游在登录流程中以不等待的方式触发文件任务, 命令行版只提示用户运行对应命令
        console.Error
        (
            kind switch
            {
                GameClientFileTaskKind.FreshInstall   => "未检测到有效的游戏安装: 请用 xlcn config set-game-path 指向已安装的游戏",
                GameClientFileTaskKind.Update         => "需要执行 更新: 请运行 xlcn update 后重试",
                GameClientFileTaskKind.Repair         => "需要执行 修复: 请运行 xlcn repair 后重试",
                GameClientFileTaskKind.IntegrityCheck => "需要执行 校验: 请运行 xlcn verify 后重试",
                _                                     => $"需要执行 {kind}: 请运行 xlcn update / repair / verify 后重试"
            }
        );
        return Task.FromResult(false);
    }

    public Task ShowMessageAsync(LoginPresentationRequest request, LoginMessageKind kind, LoginFailureSeverity severity)
    {
        var text = string.IsNullOrWhiteSpace(request.Title) ? request.Message : $"{request.Title}: {request.Message}";

        switch (kind)
        {
            case LoginMessageKind.Error:
                HadError = true;
                console.Error(text);
                break;
            case LoginMessageKind.Warning:
                console.Warn(text);
                break;
            default:
                console.Info(text);
                break;
        }

        return Task.CompletedTask;
    }

    public Task<bool> ConfirmAsync(LoginPresentationRequest request) =>
        Task.FromResult(console.Confirm(request.Message, false));
}
