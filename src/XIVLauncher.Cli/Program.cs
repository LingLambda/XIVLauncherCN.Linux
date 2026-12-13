using CommandLine;
using XIVLauncher.Cli;

var parser = new Parser
(config =>
    {
        config.HelpWriter                = Console.Error;
        config.CaseInsensitiveEnumValues = true;
    }
);

var result = parser.ParseArguments<LoginOptions, LaunchOptions, UpdateOptions, VerifyOptions, RepairOptions, ConfigOptions, WineOptions>(args);

return await result.MapResult
(
    (object parsed) =>
    {
        var options = (GlobalOptions)parsed;

        if (options.Validate() is { } error)
        {
            Console.Error.WriteLine($"[错误] {error}");
            return Task.FromResult(ExitCodes.USAGE);
        }

        return CliHost.RunAsync(options);
    },
    errors => Task.FromResult(errors.IsHelp() || errors.IsVersion() ? ExitCodes.SUCCESS : ExitCodes.USAGE)
);
