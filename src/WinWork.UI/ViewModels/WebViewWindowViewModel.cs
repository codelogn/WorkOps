using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WinWork.UI.ViewModels;

public class WebViewWindowViewModel : INotifyPropertyChanged
{
    private string _currentUrl;
    private string _windowTitle;
    private bool _canGoBack;
    private bool _canGoForward;

    public string InitialUrl { get; }

    public string WindowTitle
    {
        get => _windowTitle;
        set
        {
            _windowTitle = value;
            OnPropertyChanged();
        }
    }

    public string CurrentUrl
    {
        get => _currentUrl;
        set
        {
            _currentUrl = value;
            OnPropertyChanged();
        }
    }

    public bool CanGoBack
    {
        get => _canGoBack;
        set
        {
            _canGoBack = value;
            OnPropertyChanged();
        }
    }

    public bool CanGoForward
    {
        get => _canGoForward;
        set
        {
            _canGoForward = value;
            OnPropertyChanged();
        }
    }

    public WebViewWindowViewModel(string initialUrl, string title)
    {
        InitialUrl = initialUrl;
        _currentUrl = initialUrl;
        _windowTitle = title;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
