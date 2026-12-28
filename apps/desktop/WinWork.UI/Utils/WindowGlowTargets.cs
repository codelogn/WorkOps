using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace WinWork.UI.Utils;

/// <summary>
/// Catalog of windows the animated lighting effect can be applied to. Each target has
/// a stable key (persisted in the AnimatedLightingEffectTargets CSV), a user-facing
/// label (shown in Settings), and the window CLR type name(s) it matches.
/// </summary>
public static class WindowGlowTargets
{
    public sealed record Target(string Key, string Label, string[] TypeNames);

    public const string DefaultTargetsCsv = "DockBar";

    // Ordered so the default ("Dock / Control Bar") appears first in Settings.
    public static readonly IReadOnlyList<Target> Catalog = new[]
    {
        new Target("DockBar", "Dock / Control Bar", new[] { "WidgetControlBar" }),
        new Target("Main", "Main Window", new[] { "MainWindow" }),
        new Target("ToDo", "To Do List", new[] { "ToDoWindow", "BulkTodoWindow" }),
        new Target("Spreadsheet", "Spreadsheet", new[] { "SpreadsheetWindow" }),
        new Target("Whiteboard", "Whiteboard", new[] { "WhiteboardWindow" }),
        new Target("Notes", "Notes & Sticky Notes", new[] { "NotesWindow", "StickyNoteWindow" }),
        new Target("Settings", "Settings", new[] { "SettingsWindow" }),
        new Target("EdgeDock", "Edge Dock", new[] { "EdgeDockWindow" }),
        new Target("GlobalSearch", "Global Search", new[] { "GlobalSearchWindow" }),
        new Target("AiChat", "AI Chat", new[] { "ChatWindow" }),
        new Target("ComputerChat", "Computer Chat", new[] { "ComputerChatWindow" }),
        new Target("ShareFiles", "Share Files", new[] { "FileShareWindow" }),
        new Target("Terminal", "Terminal Workspace", new[] { "TerminalWorkspaceWidgetWindow" }),
    };

    private static readonly Dictionary<string, string> _typeNameToKey =
        Catalog.SelectMany(t => t.TypeNames.Select(tn => (tn, t.Key)))
               .ToDictionary(x => x.tn, x => x.Key, System.StringComparer.Ordinal);

    /// <summary>Returns the catalog key for a window, or null if it isn't a targetable window.</summary>
    public static string? GetKeyForWindow(Window window)
    {
        if (window == null) return null;
        return _typeNameToKey.TryGetValue(window.GetType().Name, out var key) ? key : null;
    }
}
