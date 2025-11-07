using System.Windows;
using WinWork.UI.ViewModels;
using WinWork.Models;
using WinWork.Core.Interfaces;

namespace WinWork.UI.Views;

public partial class NotesWindow : Window
{
    private readonly NotesViewModel _viewModel;

    public NotesWindow(ILinkService linkService, Link link)
    {
        InitializeComponent();
        
        _viewModel = new NotesViewModel(linkService, link);
        DataContext = _viewModel;
        
        // Subscribe to close request
        _viewModel.CloseRequested += OnCloseRequested;
        
        // Set focus to notes name field
        Loaded += (s, e) => NotesNameTextBox.Focus();
    }

    private void OnCloseRequested()
    {
        // Unsubscribe from events
        _viewModel.CloseRequested -= OnCloseRequested;
        
        // Close the window
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        // Clean up event subscriptions
        _viewModel.CloseRequested -= OnCloseRequested;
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
}