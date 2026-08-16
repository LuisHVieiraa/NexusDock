using System;
using Microsoft.Win32;

namespace NexusDock;

public static class NexusStartupService
{
    private const string RunKey =
        @"Software\Microsoft\Windows\CurrentVersion\Run";

    private const string ValueName = "NEXUS";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return key?.GetValue(ValueName) is string value &&
                   !string.IsNullOrWhiteSpace(value);
        }
        catch { return false; }
    }

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (key is null)
                return false;

            if (!enabled)
            {
                key.DeleteValue(ValueName, false);
                return true;
            }

            string exe = Environment.ProcessPath ?? "";
            if (string.IsNullOrWhiteSpace(exe))
                return false;

            // dotnet run points at dotnet.exe, so don't persist that development host.
            if (exe.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
                return false;

            key.SetValue(ValueName, $"\"{exe}\"");
            return true;
        }
        catch { return false; }
    }
}
