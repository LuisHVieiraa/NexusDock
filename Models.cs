using System.Collections.Generic;

namespace NexusDock;

public sealed class DockConfig
{
    public int Width { get; set; } = 92;
    public int MonitorIndex { get; set; } = -1;
    public int TooltipDelayMs { get; set; } = 1000;
    public bool AnimationsEnabled { get; set; } = true;
    public bool AcrylicEnabled { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public List<DockItem> Items { get; set; } = new();
}

public sealed class DockItem
{
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string? IconPath { get; set; }
}
