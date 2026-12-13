namespace XIVLauncher.Accounts.Cred.Providers;

/// <summary>
///     Linux 替换实现: Windows Hello 不可用, CredentialService 会据 IsSupported 回退到其他凭据方式.
/// </summary>
public class WindowsHello : ICredProvider
{
    public WindowsHello(CredData cred) =>
        _ = cred;

    public string GetName() => "WindowsHello";

    public string GetDescription() => "使用生物识别身份验证加密, 可以使用面部、虹膜、指纹或 PIN 码";

    public Task<bool> IsSupported() => Task.FromResult(false);

    public Task ClearCache() => Task.CompletedTask;

    public Task Unregister() => Task.CompletedTask;

    public Task<string?> Encrypt(string? text) =>
        throw new PlatformNotSupportedException("Windows Hello 仅在 Windows 上可用");

    public Task<string?> Decrypt(string? text) =>
        throw new PlatformNotSupportedException("Windows Hello 仅在 Windows 上可用");
}
