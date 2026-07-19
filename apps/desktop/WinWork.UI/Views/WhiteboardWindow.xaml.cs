using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using WinWork.Core.AI;
using WinWork.Core.AI.Providers;
using WinWork.Core.Interfaces;
using WinWork.Data.Repositories;
using WinWork.Models;
using WinWork.UI.Services;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class WhiteboardWindow : Window
{
    private readonly ILinkService _linkService;
    private readonly Link _link;
    private readonly WhiteboardConfig _initialConfig;
    private WhiteboardBridge? _bridge;

    public WhiteboardWindow(ILinkService linkService, Link link, WhiteboardConfig initialConfig)
    {
        InitializeComponent();
        _linkService = linkService ?? throw new ArgumentNullException(nameof(linkService));
        _link = link ?? throw new ArgumentNullException(nameof(link));
        _initialConfig = initialConfig;

        BoardTitle.Text = link.Name;
        Title = $"{link.Name}: Whiteboard";

        Loaded += WhiteboardWindow_Loaded;
        Closed += WhiteboardWindow_Closed;
    }

    private async void WhiteboardWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var snapshotRepo = TryGetSnapshotRepository();
            _bridge = new WhiteboardBridge(WhiteboardWebView, _linkService, snapshotRepo, _link);
            _bridge.ExportRequested += OnExportRequested;
            _bridge.AiDiagramRequested += OnAiDiagramRequested;
            _bridge.AiSummarizeRequested += OnAiSummarizeRequested;
            _bridge.ScreenSnipRequested += (_, _) => RunScreenSnipAsync();
            await _bridge.InitializeAsync();
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "WhiteboardWindow_Loaded", Microsoft.Extensions.Logging.LogLevel.Error);
            MessageBox.Show($"Failed to initialize whiteboard: {ex.Message}", "Whiteboard Error",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void WhiteboardWindow_Closed(object? sender, EventArgs e)
    {
        _bridge?.Dispose();
    }

    private IWhiteboardSnapshotRepository TryGetSnapshotRepository()
    {
        var services = (Application.Current as App)?.Services;
        if (services != null)
        {
            var contextFactory = services.GetService<Microsoft.EntityFrameworkCore.IDbContextFactory<WinWork.Data.WinWorkDbContext>>();
            if (contextFactory != null)
                return new WhiteboardSnapshotRepository(contextFactory.CreateDbContext());
        }
        throw new InvalidOperationException("Could not resolve IWhiteboardSnapshotRepository.");
    }

    private T? TryGetService<T>() where T : class
    {
        return (Application.Current as App)?.Services?.GetService<T>();
    }

    private void OnExportRequested(object? sender, ExportRequestEventArgs e)
    {
        Dispatcher.Invoke(() => HandleExport(e.Format, e.Base64Data));
    }

    private void HandleExport(string format, string base64Data)
    {
        try
        {
            var (ext, filter) = format switch
            {
                "jpeg" => ("jpg", "JPEG Image|*.jpg"),
                "svg"  => ("svg", "SVG Image|*.svg"),
                "pdf"  => ("pdf", "PDF Document|*.pdf"),
                _      => ("png", "PNG Image|*.png"),
            };

            var dlg = new SaveFileDialog
            {
                FileName = $"{_link.Name}",
                DefaultExt = $".{ext}",
                Filter = filter
            };

            if (dlg.ShowDialog() != true) return;

            byte[] bytes;
            if (format == "svg")
            {
                bytes = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Convert.FromBase64String(base64Data)));
            }
            else if (format == "pdf")
            {
                // base64Data is a PNG; wrap it in a minimal PDF using jsPDF (done in JS already).
                // Here we get raw bytes from the base64 and write as-is (the JS sends PDF bytes).
                bytes = Convert.FromBase64String(base64Data);
            }
            else
            {
                bytes = Convert.FromBase64String(base64Data);
            }

            File.WriteAllBytes(dlg.FileName, bytes);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, $"WhiteboardWindow.HandleExport({format})", Microsoft.Extensions.Logging.LogLevel.Warning);
            MessageBox.Show($"Export failed: {ex.Message}", "Export Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnAiDiagramRequested(object? sender, string prompt)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var orchestrator = TryGetService<IChatOrchestratorService>();
                if (orchestrator == null)
                {
                    await Dispatcher.InvokeAsync(() =>
                        MessageBox.Show("AI service not configured. Set an API key in Settings → AI.", "AI Not Available",
                            MessageBoxButton.OK, MessageBoxImage.Information));
                    return;
                }

                var systemPrompt = @"You are a diagram generator for Excalidraw. When the user describes a diagram, respond with ONLY a JSON array of valid Excalidraw element objects. Each element must have: id (string), type (""rectangle""|""ellipse""|""diamond""|""arrow""|""line""|""text""), x (number), y (number), width (number), height (number), angle (0), strokeColor (hex), backgroundColor (hex or ""transparent""), fillStyle (""solid""), strokeWidth (1-4), strokeStyle (""solid""), roughness (0), opacity (100), groupIds ([]), frameId (null), roundness (null or {""type"":3,""value"":8}), seed (random int), version (1), versionNonce (0), isDeleted (false), boundElements (null), updated (timestamp), link (null), locked (false). For text elements also include: text (string), fontSize (number), fontFamily (1), textAlign (""center""), verticalAlign (""middle""), containerId (null), originalText (same as text), autoResize (true), lineHeight (1.25). Arrange elements logically. Output ONLY the JSON array, no markdown, no explanation.";

                var history = new List<ChatMessage>
                {
                    new() { Role = ChatMessageRole.System, Content = systemPrompt }
                };

                var result = await orchestrator.SendAsync(history, prompt);
                if (!result.IsSuccess || string.IsNullOrWhiteSpace(result.AssistantText)) return;

                // Strip markdown code fences if AI added them
                var elementsJson = result.AssistantText.Trim();
                if (elementsJson.StartsWith("```")) elementsJson = elementsJson.Split('\n').Skip(1).TakeWhile(l => !l.StartsWith("```")).Aggregate((a, b) => a + "\n" + b);

                if (_bridge != null)
                    await Dispatcher.InvokeAsync(async () => await _bridge.SendAiDiagramResultAsync(elementsJson));
            }
            catch (Exception ex)
            {
                FileLogger.LogException(ex, "OnAiDiagramRequested", Microsoft.Extensions.Logging.LogLevel.Warning);
            }
        });
    }

    private void OnAiSummarizeRequested(object? sender, List<string> texts)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var orchestrator = TryGetService<IChatOrchestratorService>();
                if (orchestrator == null)
                {
                    await Dispatcher.InvokeAsync(() =>
                        MessageBox.Show("AI service not configured. Set an API key in Settings → AI.", "AI Not Available",
                            MessageBoxButton.OK, MessageBoxImage.Information));
                    return;
                }

                var combined = string.Join("\n\n", texts);
                var prompt = $"Summarize the following whiteboard content into 1-3 concise paragraphs followed by a bullet list of action items:\n\n{combined}";
                var result = await orchestrator.SendAsync(new List<ChatMessage>(), prompt);
                if (!result.IsSuccess || string.IsNullOrWhiteSpace(result.AssistantText)) return;

                if (_bridge != null)
                    await Dispatcher.InvokeAsync(async () => await _bridge.SendAiSummaryResultAsync(result.AssistantText!));
            }
            catch (Exception ex)
            {
                FileLogger.LogException(ex, "OnAiSummarizeRequested", Microsoft.Extensions.Logging.LogLevel.Warning);
            }
        });
    }

    private async void InsertLinkCard_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var allLinks = (await _linkService.GetAllLinksAsync())
                .Where(l => l.Type != LinkType.Folder && l.Id != _link.Id)
                .OrderBy(l => l.Name)
                .ToList();

            var picker = new LinkPickerDialog(allLinks) { Owner = this };
            if (picker.ShowDialog() != true || picker.SelectedLink == null) return;

            var selected = picker.SelectedLink;
            var icon = GetIconForType(selected.Type);
            if (_bridge != null)
                await _bridge.AddLinkCardAsync(selected.Id, selected.Name, selected.Type.ToString(), icon);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "InsertLinkCard_Click", Microsoft.Extensions.Logging.LogLevel.Warning);
        }
    }

    private async void Snip_Click(object sender, RoutedEventArgs e) => await RunScreenSnipAsync();

    private async Task RunScreenSnipAsync()
    {
        try
        {
            // The whiteboard stays visible: the freeze-frame includes it, so users can
            // snip content from the board itself as well as anything else on screen.
            byte[]? png = null;
            int pw = 0, ph = 0;

            var snip = new ScreenSnipWindow();
            if (snip.ShowDialog() == true && snip.CapturedPngBytes != null)
            {
                png = snip.CapturedPngBytes;
                pw = snip.CapturedPixelWidth;
                ph = snip.CapturedPixelHeight;
            }

            Activate();

            if (png != null && _bridge != null)
            {
                var dataUrl = "data:image/png;base64," + Convert.ToBase64String(png);
                await _bridge.AddCapturedImageAsync(dataUrl, pw, ph);
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "WhiteboardWindow.RunScreenSnipAsync", Microsoft.Extensions.Logging.LogLevel.Warning);
            MessageBox.Show($"Screen capture failed: {ex.Message}", "Snip Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_bridge != null)
                await _bridge.ForceSaveAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Save failed: {ex.Message}", "Save Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string GetIconForType(LinkType type) => type switch
    {
        LinkType.WebUrl => "🌐",
        LinkType.FilePath => "📄",
        LinkType.FolderPath => "📂",
        LinkType.Application => "💻",
        LinkType.Notes => "📝",
        LinkType.Terminal => "🖥️",
        LinkType.ToDo => "☑️",
        LinkType.WebView => "🌐",
        LinkType.Slideshow => "🖼️",
        LinkType.StickyNote => "📌",
        LinkType.Terminals => "🖥️",
        LinkType.Server => "🗄️",
        LinkType.Whiteboard => "🎨",
        LinkType.Spreadsheet => "📊",
        _ => "🔗"
    };

    // Window chrome handlers
    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) ToggleMaximize();
        else DragMove();
    }

    // ── Inline rename ─────────────────────────────────────────────────────
    private void BoardTitle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            BeginRename();
            e.Handled = true;
        }
    }

    private void BeginRename()
    {
        BoardTitleEdit.Text = BoardTitle.Text;
        BoardTitle.Visibility = Visibility.Collapsed;
        BoardTitleEdit.Visibility = Visibility.Visible;
        BoardTitleEdit.Focus();
        BoardTitleEdit.SelectAll();
    }

    private void CommitRename()
    {
        var newName = BoardTitleEdit.Text?.Trim();
        if (!string.IsNullOrEmpty(newName) && newName != _link.Name)
        {
            _link.Name = newName;
            BoardTitle.Text = newName;
            Title = $"{newName}: Whiteboard";
            _ = _linkService.UpdateLinkAsync(_link);
        }
        BoardTitleEdit.Visibility = Visibility.Collapsed;
        BoardTitle.Visibility = Visibility.Visible;
    }

    private void CancelRename()
    {
        BoardTitleEdit.Visibility = Visibility.Collapsed;
        BoardTitle.Visibility = Visibility.Visible;
    }

    private void BoardTitleEdit_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitRename();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CancelRename();
            e.Handled = true;
        }
    }

    private void BoardTitleEdit_LostFocus(object sender, RoutedEventArgs e)
    {
        CommitRename();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeButton_Click(object sender, RoutedEventArgs e) => ToggleMaximize();
    private void HelpButton_Click(object sender, RoutedEventArgs e) =>
        WinWork.UI.Help.HelpLauncher.Show("whiteboard");
    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
}
