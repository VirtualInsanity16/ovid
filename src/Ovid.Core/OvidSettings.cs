using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ovid.Core;

/// <summary>What Ovid remembers between runs.</summary>
public sealed class OvidSettings
{
    public string SaveDirectory { get; set; } = DefaultSaveDirectory;
    public FontChoice Font { get; set; } = FontChoice.Typewriter;
    public int AutosaveMinutes { get; set; } = 5;

    public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string DefaultSaveDirectory => Path.Combine(Home, "Documents", "Ovid");
}

/// <summary>Loads and saves <see cref="OvidSettings"/> as JSON, by default in ~/.config/ovid/settings.json.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string FilePath { get; }

    public SettingsStore(string? filePath = null) => FilePath = filePath ?? DefaultPath();

    public static string DefaultPath()
    {
        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        var root = string.IsNullOrWhiteSpace(xdg) ? Path.Combine(OvidSettings.Home, ".config") : xdg;
        return Path.Combine(root, "ovid", "settings.json");
    }

    public OvidSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<OvidSettings>(File.ReadAllText(FilePath), Json);
                if (s != null)
                {
                    if (string.IsNullOrWhiteSpace(s.SaveDirectory)) s.SaveDirectory = OvidSettings.DefaultSaveDirectory;
                    if (s.AutosaveMinutes < 1) s.AutosaveMinutes = 5;
                    return s;
                }
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // A broken settings file should never stop someone from writing: fall back to defaults.
        }
        return new OvidSettings();
    }

    public void Save(OvidSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Json));
        File.Move(tmp, FilePath, overwrite: true);
    }
}
