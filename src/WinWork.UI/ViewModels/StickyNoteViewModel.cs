using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using WinWork.Models;
using WinWork.Core.Interfaces;

namespace WinWork.UI.ViewModels;

public class StickyNoteViewModel : INotifyPropertyChanged
{
    private readonly ILinkService _linkService;
    private readonly Link _link;
    private string _noteName = string.Empty;
    private string _noteContent = string.Empty;
    private string _windowTitle = "Sticky Note";
    private string _backgroundColor = "#FFFACD"; // Light yellow default
    private string _fontColor = "#333311"; // Dark default
    private string _fontFamily = "Segoe UI";
    private double _fontSize = 14;

    public StickyNoteViewModel(ILinkService linkService, Link link)
    {
        _linkService = linkService;
        _link = link;

        // Initialize with existing link data
        NoteName = link.Name;
        NoteContent = link.Notes ?? string.Empty;
        WindowTitle = $"📌 {link.Name}";
        BackgroundColor = link.StickyNoteColor ?? "#FFFACD";
        FontColor = link.StickyNoteFontColor ?? "#333311";
        FontFamily = link.StickyNoteFontFamily ?? "Segoe UI";
        FontSize = link.StickyNoteFontSize ?? 14;

        // Initialize commands
        SaveCommand = new RelayCommand(ExecuteSave, CanExecuteSave);
        CancelCommand = new RelayCommand(ExecuteCancel);
    }

    public string NoteName
    {
        get => _noteName;
        set
        {
            if (SetProperty(ref _noteName, value))
            {
                WindowTitle = $"📌 {value}";
            }
        }
    }

    public string NoteContent
    {
        get => _noteContent;
        set => SetProperty(ref _noteContent, value);
    }

    public string WindowTitle
    {
        get => _windowTitle;
        set => SetProperty(ref _windowTitle, value);
    }

    public string BackgroundColor
    {
        get => _backgroundColor;
        set => SetProperty(ref _backgroundColor, value);
    }

    public string FontColor
    {
        get => _fontColor;
        set => SetProperty(ref _fontColor, value);
    }

    public string FontFamily
    {
        get => _fontFamily;
        set => SetProperty(ref _fontFamily, value);
    }

    public double FontSize
    {
        get => _fontSize;
        set => SetProperty(ref _fontSize, value);
    }

    public bool HasUnsavedChanges =>
        NoteName != _link.Name ||
        NoteContent != (_link.Notes ?? string.Empty) ||
        BackgroundColor != (_link.StickyNoteColor ?? "#FFFACD") ||
        FontColor != (_link.StickyNoteFontColor ?? "#333311") ||
        FontFamily != (_link.StickyNoteFontFamily ?? "Segoe UI") ||
        FontSize != (_link.StickyNoteFontSize ?? 14);

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }

    public event Action? CloseRequested;

    private async void ExecuteSave()
    {
        try
        {
            _link.Name = NoteName;
            _link.Notes = NoteContent;
            _link.StickyNoteColor = BackgroundColor;
            _link.StickyNoteFontColor = FontColor;
            _link.StickyNoteFontFamily = FontFamily;
            _link.StickyNoteFontSize = FontSize;

            await _linkService.UpdateLinkAsync(_link);
            CloseRequested?.Invoke();
        }
        catch (Exception ex)
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                MessageBox.Show($"Error saving sticky note: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            });
        }
    }

    /// <summary>
    /// Silent auto-save without closing the window.
    /// </summary>
    public async void AutoSave()
    {
        if (!HasUnsavedChanges) return;
        try
        {
            _link.Name = NoteName;
            _link.Notes = NoteContent;
            _link.StickyNoteColor = BackgroundColor;
            _link.StickyNoteFontColor = FontColor;
            _link.StickyNoteFontFamily = FontFamily;
            _link.StickyNoteFontSize = FontSize;

            await _linkService.UpdateLinkAsync(_link);
        }
        catch { }
    }

    private bool CanExecuteSave()
    {
        return !string.IsNullOrWhiteSpace(NoteName);
    }

    private void ExecuteCancel()
    {
        CloseRequested?.Invoke();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
