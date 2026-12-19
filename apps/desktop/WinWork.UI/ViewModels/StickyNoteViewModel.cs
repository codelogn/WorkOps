using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Documents;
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
    private bool _isPinned;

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
        IsPinned = link.StickyNotePinned;

        // Initialize commands
        SaveCommand = new RelayCommand(ExecuteSave, CanExecuteSave);
        CancelCommand = new RelayCommand(ExecuteCancel);
    }

    /// <summary>Lets the view hand back the live RichTextBox document at save time.</summary>
    public Func<FlowDocument?>? GetCurrentDocument { get; set; }

    /// <summary>Id of the link this note represents (used to match cross-window change events).</summary>
    public int LinkId => _link.Id;

    /// <summary>
    /// Apply a metadata change made elsewhere (e.g. the main tree's inline edit) to this open note.
    /// Only title/colors/font/pin are synced — never the rich-text body, which the user may be
    /// actively editing here. Setters are diff-guarded, so the echo of this note's own save is a no-op.
    /// </summary>
    public void ApplyExternalUpdate(Link updated)
    {
        NoteName = updated.Name;
        BackgroundColor = updated.StickyNoteColor ?? "#FFFACD";
        FontColor = updated.StickyNoteFontColor ?? "#333311";
        FontFamily = updated.StickyNoteFontFamily ?? "Segoe UI";
        FontSize = updated.StickyNoteFontSize ?? 14;
        IsPinned = updated.StickyNotePinned;

        // Keep the backing link's metadata in sync so the next autosave doesn't revert it.
        _link.Name = updated.Name;
        _link.StickyNoteColor = updated.StickyNoteColor;
        _link.StickyNoteFontColor = updated.StickyNoteFontColor;
        _link.StickyNoteFontFamily = updated.StickyNoteFontFamily;
        _link.StickyNoteFontSize = updated.StickyNoteFontSize;
        _link.StickyNotePinned = updated.StickyNotePinned;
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

    public bool IsPinned
    {
        get => _isPinned;
        set => SetProperty(ref _isPinned, value);
    }

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }

    public event Action? CloseRequested;

    private async void ExecuteSave()
    {
        try
        {
            ApplyToLink();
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
    /// Silent auto-save without closing the window. The code-behind only restarts the debounce
    /// timer that calls this when something actually changed, so this always saves unconditionally
    /// rather than re-deriving a "did anything change" check against the rich-text document.
    /// </summary>
    public async void AutoSave()
    {
        try
        {
            ApplyToLink();
            await _linkService.UpdateLinkAsync(_link);
        }
        catch { }
    }

    private void ApplyToLink()
    {
        _link.Name = NoteName;
        _link.Notes = GetCurrentDocument?.Invoke() is FlowDocument doc
            ? WinWork.UI.Utils.FlowDocumentSerializer.SerializeToXaml(doc)
            : NoteContent;
        _link.NotesSearchText = WinWork.UI.Utils.NotesContentFormat.ExtractSearchText(_link.Notes);
        _link.StickyNoteColor = BackgroundColor;
        _link.StickyNoteFontColor = FontColor;
        _link.StickyNoteFontFamily = FontFamily;
        _link.StickyNoteFontSize = FontSize;
        _link.StickyNotePinned = IsPinned;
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
