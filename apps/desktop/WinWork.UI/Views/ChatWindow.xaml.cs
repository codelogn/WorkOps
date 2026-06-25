using System.Windows;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using WinWork.UI.Utils;
using WinWork.UI.ViewModels;

namespace WinWork.UI.Views;

public partial class ChatWindow : Window
{
    public ChatViewModel ViewModel { get; }

    public ChatWindow()
    {
        InitializeComponent();

        var app = Application.Current as App;
        ViewModel = app?.Services?.GetRequiredService<ChatViewModel>()
            ?? throw new InvalidOperationException("ChatViewModel is not registered in DI.");

        DataContext = ViewModel;
        WindowStylingHelper.SetStyleProfile(this, WindowStyleProfile.AiChat);
        WindowTracking.Track(this, "Chat");
        ApplyConsistentStyling();

        Loaded += (_, _) => ScrollToBottom();
        ViewModel.Messages.CollectionChanged += (_, _) => ScrollToBottom();
    }

    public ChatWindow(int? linkId, string? linkName) : this()
    {
        ViewModel.SetLinkContext(linkId, linkName);
    }

    private void ApplyConsistentStyling()
    {
        try
        {
            var mainWindow = Application.Current.MainWindow as MainWindow;
            var settingsService = mainWindow?.ViewModel?.SettingsService;
            WindowStylingHelper.ApplyModernChrome(this);
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch
        {
            // Non-critical — window still usable with XAML defaults
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }
        else
        {
            DragMove();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void ChatWindow_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void InputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (ViewModel.SendCommand.CanExecute(null))
                ViewModel.SendCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void ScrollToBottom()
    {
        Dispatcher.BeginInvoke(() => MessagesScroll.ScrollToEnd());
    }
}
