using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using WinWork.Models;

namespace WinWork.UI.ViewModels;

/// <summary>
/// Wrapper for a URL string to enable two-way binding in ItemsControl
/// </summary>
public class UrlItem : INotifyPropertyChanged
{
    private string _value = string.Empty;

    public string Value
    {
        get => _value;
        set { _value = value; OnPropertyChanged(); }
    }

    public UrlItem(string value = "") { _value = value; }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>
/// ViewModel for a single panel in the Slideshow configuration UI.
/// Each panel has an ordered list of URLs and a refresh interval.
/// </summary>
public class SlideshowPanelViewModel : INotifyPropertyChanged
{
    private int _refreshIntervalSeconds = 30;
    private int _panelNumber;
    private SlideTransition _transitionEffect = SlideTransition.None;

    public SlideshowPanelViewModel(int panelNumber)
    {
        _panelNumber = panelNumber;
        Urls = new ObservableCollection<UrlItem> { new UrlItem() }; // Start with one empty URL slot
        AddUrlCommand = new RelayCommand(AddUrl);
        RemoveUrlCommand = new RelayCommand<UrlItem>(RemoveUrl);
    }

    /// <summary>Panel number for display (1-based)</summary>
    public int PanelNumber
    {
        get => _panelNumber;
        set { _panelNumber = value; OnPropertyChanged(); OnPropertyChanged(nameof(PanelTitle)); }
    }

    /// <summary>Display title like "Panel 1"</summary>
    public string PanelTitle => $"Panel {_panelNumber}";

    /// <summary>Ordered list of URLs to cycle through</summary>
    public ObservableCollection<UrlItem> Urls { get; set; }

    /// <summary>Get URL strings for serialization</summary>
    public System.Collections.Generic.List<string> GetUrlStrings()
        => Urls.Select(u => u.Value).ToList();

    /// <summary>How long each URL is displayed before advancing (seconds)</summary>
    public int RefreshIntervalSeconds
    {
        get => _refreshIntervalSeconds;
        set
        {
            _refreshIntervalSeconds = Math.Max(5, value); // Minimum 5 seconds
            OnPropertyChanged();
        }
    }

    /// <summary>Transition effect options for ComboBox binding</summary>
    public static ObservableCollection<KeyValuePair<int, string>> TransitionOptions { get; } = new(new[]
    {
        new KeyValuePair<int, string>(0, "None (instant)"),
        new KeyValuePair<int, string>(1, "Fade"),
        new KeyValuePair<int, string>(2, "Slide Left"),
        new KeyValuePair<int, string>(3, "Slide Right"),
        new KeyValuePair<int, string>(4, "Slide Up"),
        new KeyValuePair<int, string>(5, "Slide Down"),
    });

    /// <summary>Transition effect as int for ComboBox binding</summary>
    public int TransitionEffectInt
    {
        get => (int)_transitionEffect;
        set
        {
            _transitionEffect = (SlideTransition)value;
            OnPropertyChanged(nameof(TransitionEffectInt));
        }
    }

    /// <summary>The transition effect enum value</summary>
    public SlideTransition TransitionEffect
    {
        get => _transitionEffect;
        set
        {
            _transitionEffect = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TransitionEffectInt));
        }
    }

    public ICommand AddUrlCommand { get; }
    public ICommand RemoveUrlCommand { get; }

    private void AddUrl()
    {
        Urls.Add(new UrlItem());
        CommandManager.InvalidateRequerySuggested();
    }

    private void RemoveUrl(UrlItem? item)
    {
        if (item != null && Urls.Count > 1)
        {
            Urls.Remove(item);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
