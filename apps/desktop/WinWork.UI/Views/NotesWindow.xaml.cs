using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Navigation;
using Microsoft.VisualBasic;
using Microsoft.Extensions.DependencyInjection;
using WinWork.UI.ViewModels;
using WinWork.Models;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class NotesWindow : Window
{
    private readonly NotesViewModel _viewModel;
    private IDataChangeNotifier? _changeNotifier;

    public NotesWindow(ILinkService linkService, Link link)
    {
        InitializeComponent();
        WindowTracking.Track(this, "Notes");

        // Apply consistent styling to match other windows (background + opacity)
        ApplyConsistentStyling();

        _viewModel = new NotesViewModel(linkService, link);
        DataContext = _viewModel;

        // Subscribe to close request
        _viewModel.CloseRequested += OnCloseRequested;

        SubscribeToDataChanges();
        
        // Set focus to notes name field
        Loaded += (s, e) => NotesNameTextBox.Focus();
        
        // Load FlowDocument if saved as XAML package in link.Notes
        Loaded += (s, e) =>
        {
            try
            {
                var doc = FlowDocumentSerializer.DeserializeFromXaml(link.Notes);
                if (doc != null)
                {
                    NotesRichTextBox.Document = doc;
                }
                else
                {
                    // if not XAML, just put plain text
                    NotesRichTextBox.Document.Blocks.Clear();
                    NotesRichTextBox.Document.Blocks.Add(new Paragraph(new Run(_viewModel.NotesContent ?? string.Empty)));
                }
            }
            catch
            {
                NotesRichTextBox.Document.Blocks.Clear();
                NotesRichTextBox.Document.Blocks.Add(new Paragraph(new Run(_viewModel.NotesContent ?? string.Empty)));
            }

            // Provide the ViewModel with a delegate to obtain the current document
            _viewModel.GetCurrentDocument = () => NotesRichTextBox.Document;
        };
    }

    private async void ApplyConsistentStyling()
    {
        try
        {
            // Obtain settings service from main window view model if available
            var mainWindow = Application.Current.MainWindow as MainWindow;
            var settingsService = mainWindow?.ViewModel?.SettingsService;

            // Apply modern chrome (drop shadow, etc.) if helper method exists
            try { WindowStylingHelper.ApplyModernChrome(this); } catch { }

            // Apply consistent background and opacity using helper
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch { }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ChangedButton == System.Windows.Input.MouseButton.Left)
        {
            try { DragMove(); } catch { }
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleMaximize();
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        var maximizeButton = this.FindName("MaximizeButton") as System.Windows.Controls.Button;
        if (maximizeButton != null)
        {
            maximizeButton.Tag = WindowState == WindowState.Maximized ? "🗗" : "🗖";
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnCloseRequested()
    {
        // Unsubscribe from events
        _viewModel.CloseRequested -= OnCloseRequested;
        
        // Close the window
        Close();
    }

    private void SubscribeToDataChanges()
    {
        _changeNotifier = (App.Current as App)?.Services?.GetService<IDataChangeNotifier>();
        if (_changeNotifier != null)
            _changeNotifier.LinkChanged += OnLinkChanged;
    }

    private void OnLinkChanged(object? sender, LinkChangedEventArgs e)
    {
        if (e.LinkId != _viewModel.LinkId) return;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (e.Kind == DataChangeKind.Deleted)
                Close();
            else if (e.Link != null)
                _viewModel.ApplyExternalUpdate(e.Link);
        }));
    }

    protected override void OnClosed(EventArgs e)
    {
        // Clean up event subscriptions
        _viewModel.CloseRequested -= OnCloseRequested;
        if (_changeNotifier != null)
            _changeNotifier.LinkChanged -= OnLinkChanged;
        base.OnClosed(e);
    }

    // Handle window closing event to check for unsaved changes
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Check for unsaved changes
        if (_viewModel.HasUnsavedChanges)
        {
            var result = MessageBox.Show(
                "You have unsaved changes. Are you sure you want to close without saving?",
                "Unsaved Changes",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
                
            if (result != MessageBoxResult.Yes)
            {
                e.Cancel = true; // Cancel the close operation
                return;
            }
        }
        
        base.OnClosing(e);
    }

    private void BoldButton_Click(object sender, RoutedEventArgs e)
    {
        var selection = NotesRichTextBox.Selection;
        if (selection != null)
        {
            var weight = selection.GetPropertyValue(TextElement.FontWeightProperty);
            if (weight != DependencyProperty.UnsetValue && (FontWeight)weight == FontWeights.Bold)
                selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Normal);
            else
                selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Bold);
        }
    }

    private void ItalicButton_Click(object sender, RoutedEventArgs e)
    {
        var selection = NotesRichTextBox.Selection;
        if (selection != null)
        {
            var style = selection.GetPropertyValue(TextElement.FontStyleProperty);
            if (style != DependencyProperty.UnsetValue && (FontStyle)style == FontStyles.Italic)
                selection.ApplyPropertyValue(TextElement.FontStyleProperty, FontStyles.Normal);
            else
                selection.ApplyPropertyValue(TextElement.FontStyleProperty, FontStyles.Italic);
        }
    }

    private void UnderlineButton_Click(object sender, RoutedEventArgs e)
    {
        var selection = NotesRichTextBox.Selection;
        if (selection != null)
        {
            var decorations = selection.GetPropertyValue(Inline.TextDecorationsProperty);
            if (decorations != DependencyProperty.UnsetValue && decorations == TextDecorations.Underline)
                selection.ApplyPropertyValue(Inline.TextDecorationsProperty, null);
            else
                selection.ApplyPropertyValue(Inline.TextDecorationsProperty, TextDecorations.Underline);
        }
    }

    private void InsertLinkButton_Click(object sender, RoutedEventArgs e)
    {
        var selection = NotesRichTextBox.Selection;
        if (selection != null && !selection.IsEmpty)
        {
            var url = Microsoft.VisualBasic.Interaction.InputBox("Enter URL:", "Insert Link", "https://");
            if (!string.IsNullOrWhiteSpace(url))
            {
                try
                {
                    var hyperlink = new Hyperlink(selection.Start, selection.End) { NavigateUri = new Uri(url) };
                    hyperlink.RequestNavigate += (s, args) =>
                    {
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(args.Uri.AbsoluteUri) { UseShellExecute = true }); }
                        catch { }
                    };
                }
                catch { /* ignore invalid URIs */ }
            }
        }
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        // Use the ViewModel command for copy (so it preserves the CopyButtonText behavior)
        if (_viewModel.CopyToClipboardCommand.CanExecute(null))
            _viewModel.CopyToClipboardCommand.Execute(null);
    }
}