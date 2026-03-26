using System.Diagnostics;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Models;
using WinWork.UI.Views;
using Color = System.Drawing.Color;
using ColorDialog = System.Windows.Forms.ColorDialog;
using Clipboard = System.Windows.Clipboard;
using MessageBox = System.Windows.MessageBox;

namespace WinWork.UI.Services;

public class ToolService : IToolService
{
    private readonly IServiceProvider _serviceProvider;

    private static readonly IReadOnlyList<ToolDefinition> BuiltInTools =
    [
        new()
        {
            Id = "color-picker",
            Name = "Color Picker",
            Description = "Pick a color and copy its HEX value to the clipboard.",
            IconText = "🎨",
            Category = "Color",
            Keywords = ["color", "colour", "hex", "rgb", "picker", "palette"]
        },
        new()
        {
            Id = "screenshot-snip",
            Name = "Screenshot / Snip",
            Description = "Launch the Windows snipping experience for quick captures.",
            IconText = "📸",
            Category = "Capture",
            Keywords = ["screenshot", "snip", "capture", "screen", "clip"]
        },
        new()
        {
            Id = "sticky-note",
            Name = "Sticky Note",
            Description = "Create a new sticky note and open it immediately.",
            IconText = "📌",
            Category = "Notes",
            Keywords = ["sticky", "note", "notes", "memo", "quick note"]
        }
    ];

    public ToolService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public Task<IReadOnlyList<ToolDefinition>> GetBuiltInToolsAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(BuiltInTools);
    }

    public Task<IReadOnlyList<ToolDefinition>> SearchToolsAsync(string searchTerm, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            return Task.FromResult(BuiltInTools);
        }

        var term = searchTerm.Trim();
        var results = BuiltInTools
            .Where(tool =>
                tool.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                tool.Description.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                tool.Category.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                tool.Keywords.Any(keyword => keyword.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(tool => tool.Name.Equals(term, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(tool => tool.Name.StartsWith(term, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(tool => tool.Name)
            .ToList();

        return Task.FromResult<IReadOnlyList<ToolDefinition>>(results);
    }

    public async Task<bool> ExecuteToolAsync(string toolId, CancellationToken cancellationToken = default)
    {
        return toolId switch
        {
            "color-picker" => await OpenColorPickerAsync(),
            "screenshot-snip" => OpenScreenshotSnip(),
            "sticky-note" => await OpenStickyNoteAsync(),
            _ => false
        };
    }

    private static async Task<bool> OpenColorPickerAsync()
    {
        if (Application.Current?.Dispatcher == null)
        {
            return false;
        }

        return await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            using var dialog = new ColorDialog
            {
                AnyColor = true,
                FullOpen = true,
                AllowFullOpen = true,
                Color = Color.DeepSkyBlue
            };

            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
            {
                return false;
            }

            var selected = dialog.Color;
            var hex = $"#{selected.R:X2}{selected.G:X2}{selected.B:X2}";
            Clipboard.SetText(hex);

            MessageBox.Show(
                $"Copied {hex} to the clipboard.\nRGB: {selected.R}, {selected.G}, {selected.B}",
                "Color Picker",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return true;
        });
    }

    private static bool OpenScreenshotSnip()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true });
            return true;
        }
        catch
        {
            try
            {
                Process.Start(new ProcessStartInfo("SnippingTool.exe") { UseShellExecute = true });
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    private async Task<bool> OpenStickyNoteAsync()
    {
        var linkService = _serviceProvider.GetRequiredService<ILinkService>();

        var stickyNote = new Link
        {
            Name = $"Sticky Note {DateTime.Now:HHmmss}",
            Type = LinkType.StickyNote,
            Notes = string.Empty,
            StickyNoteColor = "#FFFACD",
            StickyNoteFontFamily = "Segoe UI",
            StickyNoteFontSize = 14
        };

        var createdLink = await linkService.CreateLinkAsync(stickyNote);

        if (Application.Current?.Dispatcher == null)
        {
            return false;
        }

        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var window = new StickyNoteWindow(linkService, createdLink);
            window.Show();
            window.Activate();
        });

        return true;
    }
}