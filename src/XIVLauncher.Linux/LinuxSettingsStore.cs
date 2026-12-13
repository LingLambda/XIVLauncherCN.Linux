using System.Text.Json;
using System.Text.Json.Serialization;
using XIVLauncher.Core;

namespace XIVLauncher.Linux;

public sealed class LinuxSettingsStore(AppPaths paths)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters    = { new JsonStringEnumConverter() }
    };

    public string FilePath { get; } = Path.Combine(paths.RoamingPath, "linuxConfig.json");

    public LinuxSettings Load()
    {
        if (!File.Exists(FilePath))
        {
            var defaults = new LinuxSettings();
            Save(defaults);
            return defaults;
        }

        try
        {
            return JsonSerializer.Deserialize<LinuxSettings>(File.ReadAllText(FilePath), JsonOptions) ??
                   throw new JsonException("内容为 null");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"无法解析 {FilePath}: {ex.Message}", ex);
        }
    }

    public void Save(LinuxSettings settings)
    {
        Directory.CreateDirectory(paths.RoamingPath);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, JsonOptions));
    }
}
