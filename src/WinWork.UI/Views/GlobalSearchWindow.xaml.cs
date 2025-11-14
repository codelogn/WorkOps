using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinWork.UI.ViewModels;
using WinWork.UI.Utils;

namespace WinWork.UI.Views
{
    /// <summary>
    /// Global search overlay window that appears on hotkey press
    /// </summary>
    public partial class GlobalSearchWindow : Window
    {
        public GlobalSearchViewModel ViewModel => (GlobalSearchViewModel)DataContext;

        public GlobalSearchWindow()
        {
            InitializeComponent();
            
            // Focus search box when window loads
            Loaded += (s, e) => {
                SearchTextBox.Focus();
                SearchTextBox.SelectAll();
            };
            
            // Apply consistent styling to match other windows
            ApplyConsistentStyling();
        }
        
        private async void ApplyConsistentStyling()
        {
            try
            {
                // Get settings service from the main window if available
                var mainWindow = Application.Current.MainWindow as MainWindow;
                var settingsService = mainWindow?.ViewModel?.SettingsService;

                // Apply modern chrome effects
                WindowStylingHelper.ApplyModernChrome(this);

                // Apply consistent background and opacity
                WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
            }
            catch { }
        }

        public GlobalSearchWindow(GlobalSearchViewModel viewModel) : this()
        {
            DataContext = viewModel;
        }

        private void GlobalSearchWindow_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Escape:
                    CloseWindow();
                    e.Handled = true;
                    break;
                    
                case Key.Enter:
                    if (ViewModel.SelectedResult != null)
                    {
                        ViewModel.OpenSelectedItemCommand.Execute(null);
                        CloseWindow();
                        e.Handled = true;
                    }
                    break;
                    
                case Key.Down:
                    if (ResultsListView.Items.Count > 0)
                    {
                        if (ResultsListView.SelectedIndex < 0)
                            ResultsListView.SelectedIndex = 0;
                        else if (ResultsListView.SelectedIndex < ResultsListView.Items.Count - 1)
                            ResultsListView.SelectedIndex++;
                        
                        ResultsListView.ScrollIntoView(ResultsListView.SelectedItem);
                        e.Handled = true;
                    }
                    break;
                    
                case Key.Up:
                    if (ResultsListView.Items.Count > 0)
                    {
                        if (ResultsListView.SelectedIndex > 0)
                            ResultsListView.SelectedIndex--;
                        
                        ResultsListView.ScrollIntoView(ResultsListView.SelectedItem);
                        e.Handled = true;
                    }
                    break;
            }
        }

        private void GlobalSearchWindow_Deactivated(object sender, System.EventArgs e)
        {
            // Close window when user clicks elsewhere
            CloseWindow();
        }

        private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            // Auto-select first result when search results change
            if (ResultsListView.Items.Count > 0)
            {
                ResultsListView.SelectedIndex = 0;
            }
        }

        private void ResultsListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ViewModel.SelectedResult != null)
            {
                ViewModel.OpenSelectedItemCommand.Execute(null);
                CloseWindow();
            }
        }

        private void ResultsListView_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && ViewModel.SelectedResult != null)
            {
                ViewModel.OpenSelectedItemCommand.Execute(null);
                CloseWindow();
                e.Handled = true;
            }
        }

        private void CloseWindow()
        {
            try
            {
                // Clear search to reset state for next time
                ViewModel.SearchText = string.Empty;
                Hide();
            }
            catch
            {
                // Fallback if ViewModel is not available
                Hide();
            }
        }

        public void ShowSearchWindow()
        {
            try
            {
                // Clear previous search
                ViewModel.SearchText = string.Empty;
                
                // Show and activate window
                Show();
                Activate();
                
                // Focus search box
                SearchTextBox.Focus();
                SearchTextBox.SelectAll();
            }
            catch (System.Exception ex)
            {
                // Log error but don't crash
                System.Diagnostics.Debug.WriteLine($"Error showing global search window: {ex.Message}");
            }
        }
    }
}