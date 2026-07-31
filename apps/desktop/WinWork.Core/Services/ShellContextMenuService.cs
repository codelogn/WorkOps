using Microsoft.Win32;

namespace WinWork.Core.Services;

/// <summary>
/// Registers / unregisters HKCU-based Windows Explorer context menu entry.
/// No COM, no admin rights required.
/// </summary>
public class ShellContextMenuService
{
    private const string RegBase = @"Software\Classes";
    private const string MenuName = "WinWorkTerminal";
    private const string MenuLabel = "Open in WorkOps Terminal";

    public Task RegisterContextMenuAsync(string exePath)
    {
        WriteKeys(exePath);
        return Task.CompletedTask;
    }

    public Task UnregisterContextMenuAsync()
    {
        RemoveKeys();
        return Task.CompletedTask;
    }

    public Task UpdateIfPathChangedAsync(string exePath)
    {
        var stored = ReadStoredExePath();
        if (!string.Equals(stored, exePath, StringComparison.OrdinalIgnoreCase))
            WriteKeys(exePath);
        return Task.CompletedTask;
    }

    private static void WriteKeys(string exePath)
    {
        var roots = new[]
        {
            $@"{RegBase}\Directory\shell\{MenuName}",
            $@"{RegBase}\Directory\Background\shell\{MenuName}"
        };

        foreach (var root in roots)
        {
            using var key = Registry.CurrentUser.CreateSubKey(root, writable: true);
            key.SetValue(null, MenuLabel);
            key.SetValue("Icon", $"\"{exePath}\",0");

            using var cmd = key.CreateSubKey("command", writable: true);
            cmd.SetValue(null, $"\"{exePath}\" --open-terminal-picker \"%V\"");
        }
    }

    private static void RemoveKeys()
    {
        var roots = new[]
        {
            $@"{RegBase}\Directory\shell\{MenuName}",
            $@"{RegBase}\Directory\Background\shell\{MenuName}"
        };

        foreach (var root in roots)
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false); }
            catch { }
        }
    }

    private static string? ReadStoredExePath()
    {
        try
        {
            using var cmd = Registry.CurrentUser.OpenSubKey(
                $@"{RegBase}\Directory\shell\{MenuName}\command");
            var val = cmd?.GetValue(null) as string;
            if (val == null) return null;
            // Extract path from: "\"<path>\" --open-terminal-picker \"%V\""
            var start = val.IndexOf('"');
            if (start < 0) return null;
            var end = val.IndexOf('"', start + 1);
            if (end < 0) return null;
            return val.Substring(start + 1, end - start - 1);
        }
        catch { return null; }
    }
}
