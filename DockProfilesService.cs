using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace NexusDock;

public sealed class DockProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Nova dock";
    public List<DockItem> Items { get; set; } = new();
}

public sealed class DockProfilesState
{
    public string ActiveDockId { get; set; } = "";
    public List<DockProfile> Docks { get; set; } = new();
}

public sealed class DockProfilesService
{
    private readonly string _dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "NexusDock");

    public string FilePath => Path.Combine(_dir, "docks.json");

    public DockProfilesState LoadOrCreate(IEnumerable<DockItem> currentItems)
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var state = JsonSerializer.Deserialize<DockProfilesState>(
                    File.ReadAllText(FilePath));

                if (state is not null && state.Docks.Count > 0)
                {
                    if (string.IsNullOrWhiteSpace(state.ActiveDockId) ||
                        state.Docks.All(x => x.Id != state.ActiveDockId))
                    {
                        state.ActiveDockId = state.Docks[0].Id;
                        Save(state);
                    }

                    return state;
                }
            }
        }
        catch
        {
        }

        var first = new DockProfile
        {
            Name = "Principal",
            Items = CloneItems(currentItems)
        };

        var created = new DockProfilesState
        {
            ActiveDockId = first.Id,
            Docks = new List<DockProfile> { first }
        };

        Save(created);
        return created;
    }

    public void Save(DockProfilesState state)
    {
        Directory.CreateDirectory(_dir);

        File.WriteAllText(
            FilePath,
            JsonSerializer.Serialize(
                state,
                new JsonSerializerOptions { WriteIndented = true }));
    }

    public static List<DockItem> CloneItems(IEnumerable<DockItem> items)
    {
        return items.Select(x => new DockItem
        {
            Name = x.Name,
            Target = x.Target,
            Arguments = x.Arguments,
            IconPath = x.IconPath
        }).ToList();
    }
}
