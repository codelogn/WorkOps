using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using WinWork.Models;
using WinWork.Core.Interfaces;

namespace WinWork.UI.ViewModels;

public class NotesViewModel : INotifyPropertyChanged
{
    private readonly ILinkService _linkService;
    private readonly Link _link;
    private string _notesName = string.Empty;
    private string _notesContent = string.Empty;
    private string _windowTitle = "Notes";
    private string _copyButtonText = "📋 Copy";

    public NotesViewModel(ILinkService linkService, Link link)
    {
        _linkService = linkService;
        _link = link;
        
        // Initialize with existing link data
        NotesName = link.Name;
        NotesContent = link.Notes ?? string.Empty; // Load from Notes field
        WindowTitle = $"Notes - {link.Name}";
        
        // Initialize commands
        SaveCommand = new RelayCommand(ExecuteSave, CanExecuteSave);
        CancelCommand = new RelayCommand(ExecuteCancel);
        CopyToClipboardCommand = new RelayCommand(ExecuteCopyToClipboard, CanExecuteCopyToClipboard);
    }

    public string NotesName
    {
        get => _notesName;
        set
        {
            if (SetProperty(ref _notesName, value))
            {
                WindowTitle = $"Notes - {value}";
            }
        }
    }

    public string NotesContent
    {
        get => _notesContent;
        set
        {
            if (SetProperty(ref _notesContent, value))
            {
                // CommandManager.RequerySuggested will automatically update command states
            }
        }
    }

    public string WindowTitle
    {
        get => _windowTitle;
        set => SetProperty(ref _windowTitle, value);
    }

    public bool HasUnsavedChanges => NotesName != _link.Name || NotesContent != (_link.Notes ?? string.Empty);

    public string CopyButtonText
    {
        get => _copyButtonText;
        set => SetProperty(ref _copyButtonText, value);
    }

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand CopyToClipboardCommand { get; }

    public event Action? CloseRequested;

    private async void ExecuteSave()
    {
        try
        {
            // Update the link with new values
            _link.Name = NotesName;
            _link.Notes = NotesContent; // Store notes content in Notes field
            
            // Save to database
            await _linkService.UpdateLinkAsync(_link);
            
            // Show success message (use Dispatcher to avoid freezing)
            Application.Current?.Dispatcher.Invoke(() =>
            {
                MessageBox.Show("Notes saved successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            });
            
            // Close the window
            CloseRequested?.Invoke();
        }
        catch (Exception ex)
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                MessageBox.Show($"Error saving notes: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            });
        }
    }

    private bool CanExecuteSave()
    {
        return !string.IsNullOrWhiteSpace(NotesName);
    }

    private void ExecuteCancel()
    {
        // Ask for confirmation if there are unsaved changes
        if (HasUnsavedChanges)
        {
            MessageBoxResult result = MessageBoxResult.No;
            Application.Current?.Dispatcher.Invoke(() =>
            {
                result = MessageBox.Show(
                    "You have unsaved changes. Are you sure you want to close without saving?",
                    "Unsaved Changes",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
            });
                
            if (result != MessageBoxResult.Yes)
                return;
        }
        
        CloseRequested?.Invoke();
    }

    private async void ExecuteCopyToClipboard()
    {
        try
        {
            if (!string.IsNullOrEmpty(NotesContent))
            {
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    Clipboard.SetText(NotesContent);
                });
                
                // Update button text to show success
                CopyButtonText = "✅ Copied!";
                
                // Wait for 1.5 seconds then restore original text
                await Task.Delay(1500);
                CopyButtonText = "📋 Copy";
            }
        }
        catch (Exception ex)
        {
            // Only show error popup for actual errors
            Application.Current?.Dispatcher.Invoke(() =>
            {
                MessageBox.Show($"Error copying to clipboard: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            });
        }
    }

    private bool CanExecuteCopyToClipboard()
    {
        return !string.IsNullOrEmpty(NotesContent);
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

