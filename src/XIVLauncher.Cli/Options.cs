using CommandLine;

namespace XIVLauncher.Cli;

public enum LoginMethod
{
    Auto,
    Qr,
    Password,
    Push,
    Quick
}

public abstract class GlobalOptions
{
    [Option("roaming-path", HelpText = "数据目录 (默认 $XDG_DATA_HOME/XIVLauncherCN)")]
    public string? RoamingPath { get; set; }

    [Option("account", HelpText = "切换当前账号 (账号 ID)")]
    public string? Account { get; set; }

    [Option('v', "verbose", HelpText = "输出详细日志")]
    public bool Verbose { get; set; }

    /// <summary>
    ///     对参数做语法以外的校验, 返回错误信息; null 表示合法.
    /// </summary>
    public virtual string? Validate() => null;

    public virtual bool AssumeYes => false;
}

public interface ILoginOptions
{
    LoginMethod Method { get; }

    string? User { get; }
}

[Verb("login", HelpText = "登录账号 (不启动游戏)")]
public sealed class LoginOptions : GlobalOptions, ILoginOptions
{
    [Option("method", Default = LoginMethod.Auto, HelpText = "登录方式: auto | qr | password | push | quick")]
    public LoginMethod Method { get; set; }

    [Option("user", HelpText = "盛趣账号")]
    public string? User { get; set; }
}

[Verb("launch", HelpText = "登录并启动游戏")]
public sealed class LaunchOptions : GlobalOptions, ILoginOptions
{
    [Option("method", Default = LoginMethod.Auto, HelpText = "登录方式: auto | qr | password | push | quick")]
    public LoginMethod Method { get; set; }

    [Option("user", HelpText = "盛趣账号")]
    public string? User { get; set; }

    [Option("no-dalamud", HelpText = "不加载 Dalamud")]
    public bool NoDalamud { get; set; }

    [Option("no-plugins", HelpText = "不加载任何插件")]
    public bool NoPlugins { get; set; }

    [Option("no-third", HelpText = "不加载第三方插件")]
    public bool NoThird { get; set; }

    [Option('y', "yes", HelpText = "所有确认均选择默认的肯定答案")]
    public bool Yes { get; set; }

    public override bool AssumeYes => Yes;
}

public abstract class FileTaskOptions : GlobalOptions
{
    [Option('y', "yes", HelpText = "所有确认均选择默认的肯定答案")]
    public bool Yes { get; set; }

    public override bool AssumeYes => Yes;
}

[Verb("update", HelpText = "检查并安装游戏更新")]
public sealed class UpdateOptions : FileTaskOptions;

[Verb("verify", HelpText = "校验游戏文件完整性")]
public sealed class VerifyOptions : FileTaskOptions;

[Verb("repair", HelpText = "修复游戏文件")]
public sealed class RepairOptions : FileTaskOptions;

[Verb("config", HelpText = "查看或修改配置: show | set-game-path <目录>")]
public sealed class ConfigOptions : GlobalOptions
{
    [Value(0, MetaName = "action", Required = true, HelpText = "show | set-game-path")]
    public string Action { get; set; } = "";

    [Value(1, MetaName = "path", HelpText = "游戏目录 (set-game-path)")]
    public string? Path { get; set; }

    public override string? Validate() =>
        Action switch
        {
            "show"                                                   => null,
            "set-game-path" when !string.IsNullOrWhiteSpace(Path)     => null,
            "set-game-path"                                          => "config set-game-path 需要目录参数",
            _                                                        => $"未知的 config 操作: {Action} (可用: show, set-game-path)"
        };
}

[Verb("wine", HelpText = "管理 wine 环境: setup | winecfg | kill")]
public sealed class WineOptions : GlobalOptions
{
    [Value(0, MetaName = "action", Required = true, HelpText = "setup | winecfg | kill")]
    public string Action { get; set; } = "";

    public override string? Validate() =>
        Action is "setup" or "winecfg" or "kill" ? null : $"未知的 wine 操作: {Action} (可用: setup, winecfg, kill)";
}
