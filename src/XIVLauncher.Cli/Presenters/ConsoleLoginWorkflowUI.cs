using XIVLauncher.Accounts;
using XIVLauncher.Login.Models;
using XIVLauncher.Login.Workflow;
using XIVLauncher.Settings;

namespace XIVLauncher.Cli.Presenters;

public sealed class ConsoleLoginWorkflowUI
(
    ConsoleInteraction console,
    ISettingsStore     settingsStore
) : ILoginWorkflowUI
{
    public void ShowQRCode(byte[] qrBytes) =>
        console.Info($"二维码已保存到: {console.SaveImage(qrBytes, "qrcode")}");

    public void ShowVerificationCode(string code) =>
        console.Info($"确认码: {code}");

    public void ShowLoginMessage(string message) =>
        console.Info(message);

    public string? PromptTextInput(string text, string caption, string initialText)
    {
        var prompt = string.IsNullOrWhiteSpace(caption) ? text : $"{caption}: {text}";
        if (!string.IsNullOrEmpty(initialText))
            prompt += $" [{initialText}]";

        var input = console.ReadLine(prompt + " ");

        return input switch
        {
            null => null,
            ""   => initialText,
            _    => input
        };
    }

    public string? PromptCaptchaInput(LoginCaptchaChallenge challenge)
    {
        while (true)
        {
            if (challenge.ImageBytes != null)
                console.Info($"验证码图片已保存到: {console.SaveImage(challenge.ImageBytes, "captcha")}");

            if (!string.IsNullOrWhiteSpace(challenge.Title))
                console.Info(challenge.Title);

            if (!string.IsNullOrWhiteSpace(challenge.Prompt))
                console.Info(challenge.Prompt);

            var hint  = challenge.RefreshAsync != null ? "请输入验证码 (输入 r 刷新): " : "请输入验证码: ";
            var input = console.ReadLine(hint)?.Trim();

            if (string.IsNullOrEmpty(input))
                return null;

            if (input == "r" && challenge.RefreshAsync != null)
            {
                challenge = challenge.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
                continue;
            }

            return input;
        }
    }

    public NewAccountDeviceProfileChoice PromptNewAccountDeviceProfileChoice() =>
        PromptDeviceProfileChoice("检测到新账号首次登录，需先确认本次使用的设备信息");

    public NewAccountDeviceProfileChoice PromptQRCodeDeviceProfileChoice() =>
        PromptDeviceProfileChoice("扫码登录前需先确认本次使用的设备信息");

    public bool ConfigureTemporaryAccountDeviceProfile(XIVAccount account, IDeviceProfileService deviceProfileService)
    {
        console.Error("命令行版不支持逐账号设备信息");
        return false;
    }

    public void ShowError(string message) =>
        console.Error(message);

    public string? GetSavedWeGamePath() =>
        settingsStore.Settings.Game.WeGamePath?.FullName;

    public void SaveWeGamePath(string path)
    {
        settingsStore.Settings.Game.WeGamePath = new DirectoryInfo(path);
        settingsStore.Save();
    }

    public string? PromptWeGameInstallDirectory(string? currentPath) =>
        console.ReadLine("请输入 WeGame 版最终幻想 14 安装目录: ");

    public Task<bool> TryElevatedCopyVersionDLLAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        console.Error("Linux 不支持 WeGame 登录");
        return Task.FromResult(false);
    }

    private NewAccountDeviceProfileChoice PromptDeviceProfileChoice(string message) =>
        console.Choose(message, ["使用共享设备信息", "取消"], 0) == 0 ?
            NewAccountDeviceProfileChoice.UseShared :
            NewAccountDeviceProfileChoice.Cancel;
}
