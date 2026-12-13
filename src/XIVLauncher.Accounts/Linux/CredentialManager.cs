using System.Text;
using KeySharp;
using Serilog;

namespace XIVLauncher.Accounts.Cred.Providers;

/// <summary>
///     Linux 替换实现: 通过 KeySharp (libsecret / Secret Service) 保存加密口令, 参照 goatcorp CredentialManager.
/// </summary>
public class CredentialManager
(
    CredData cred
) : ICredProvider
{
    private const string SERVICE = "XIVLauncherCN";

    private EncryptionHelper? encryptionHelper;

    public string GetName() => "凭据管理器";

    public string GetDescription() => "系统自带的凭据管理器";

    public Task ClearCache()
    {
        encryptionHelper = null;
        return Task.CompletedTask;
    }

    public Task<string?> Decrypt(string? text)
    {
        encryptionHelper ??= GetEncryptionHelper();
        return Task.FromResult
        (
            text == null ?
                null :
                encryptionHelper.DecryptString(text)
        );
    }

    public Task<string?> Encrypt(string? text)
    {
        encryptionHelper ??= GetEncryptionHelper();
        return Task.FromResult
        (
            text == null ?
                null :
                encryptionHelper.EncryptString(text)
        );
    }

    public EncryptionHelper GetEncryptionHelper() =>
        new(Encoding.UTF8.GetBytes(GetPassword()), Convert.FromBase64String(cred.LoginSalt));

    public string GetPassword()
    {
        try
        {
            return Keyring.GetPassword(cred.PackageName, SERVICE, cred.Account);
        }
        catch (KeyringException ex) when (ex.Type == ErrorType.NotFound)
        {
            Log.Information("[Cred] 密钥环中没有 {Account} 的口令, 生成新口令", cred.Account);
        }

        var password = EncryptionHelper.GetRandomHexString(128);
        Keyring.SetPassword(cred.PackageName, SERVICE, cred.Account, password);
        return password;
    }

    public Task<bool> IsSupported()
    {
        // 写入并读回一个占位条目: 既探测 Secret Service 是否可用, 也让 libsecret 解锁密钥环 (crbug.com/660005)
        const string DUMMY_SERVICE  = "XIVLauncherCN Safe Storage Control";
        const string DUMMY_USER     = "XIVLauncherCN";
        const string DUMMY_PASSWORD = "Otter loves you";

        try
        {
            Keyring.SetPassword(cred.PackageName, DUMMY_SERVICE, DUMMY_USER, DUMMY_PASSWORD);
            return Task.FromResult(Keyring.GetPassword(cred.PackageName, DUMMY_SERVICE, DUMMY_USER) == DUMMY_PASSWORD);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "[Cred] 系统密钥环不可用");
            return Task.FromResult(false);
        }
    }

    public Task Unregister()
    {
        try
        {
            Keyring.DeletePassword(cred.PackageName, SERVICE, cred.Account);
        }
        catch (KeyringException ex) when (ex.Type == ErrorType.NotFound)
        {
            // 已不存在
        }

        return Task.CompletedTask;
    }
}
