using System;
using System.IO;
using System.Text.Json;

namespace NexusDock;

public sealed class ConfigService
{
    private readonly string _dir = EnsureDataDirectory();

    private static string EnsureDataDirectory()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string current = Path.Combine(appData, "NexusDock");
        string legacy = Path.Combine(appData, "HenryDock");

        try
        {
            Directory.CreateDirectory(current);

            if (Directory.Exists(legacy))
            {
                foreach (string fileName in new[] { "config.json", "docks.json", "startup-dock.txt" })
                {
                    string from = Path.Combine(legacy, fileName);
                    string to = Path.Combine(current, fileName);

                    if (File.Exists(from) && !File.Exists(to))
                        File.Copy(from, to);
                }
            }
        }
        catch { }

        return current;
    }

    public string ConfigPath => Path.Combine(_dir, "config.json");

    public DockConfig Load()
    {
        try
        {
            if (!File.Exists(ConfigPath))
                return new DockConfig();

            return JsonSerializer.Deserialize<DockConfig>(
                File.ReadAllText(ConfigPath)) ?? new DockConfig();
        }
        catch
        {
            return new DockConfig();
        }
    }

    public void Save(DockConfig config)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(
            ConfigPath,
            JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
    }
}
