using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WinWork.UI.Controls;

public partial class CommonWindowChrome : UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(CommonWindowChrome), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ShowMinimizeButtonProperty =
        DependencyProperty.Register(nameof(ShowMinimizeButton), typeof(bool), typeof(CommonWindowChrome), new PropertyMetadata(true));

    public static readonly DependencyProperty ShowMaximizeButtonProperty =
        DependencyProperty.Register(nameof(ShowMaximizeButton), typeof(bool), typeof(CommonWindowChrome), new PropertyMetadata(false));

    public static readonly RoutedEvent CloseClickEvent =
        EventManager.RegisterRoutedEvent(nameof(CloseClick), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(CommonWindowChrome));

    public static readonly RoutedEvent MinimizeClickEvent =
        EventManager.RegisterRoutedEvent(nameof(MinimizeClick), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(CommonWindowChrome));

    public static readonly RoutedEvent MaximizeClickEvent =
        EventManager.RegisterRoutedEvent(nameof(MaximizeClick), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(CommonWindowChrome));

    public static readonly RoutedEvent TitleBarMouseDownEvent =
        EventManager.RegisterRoutedEvent(nameof(TitleBarMouseDown), RoutingStrategy.Bubble, typeof(MouseButtonEventHandler), typeof(CommonWindowChrome));

    public CommonWindowChrome()
    {
        InitializeComponent();
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public bool ShowMinimizeButton
    {
        get => (bool)GetValue(ShowMinimizeButtonProperty);
        set => SetValue(ShowMinimizeButtonProperty, value);
    }

    public bool ShowMaximizeButton
    {
        get => (bool)GetValue(ShowMaximizeButtonProperty);
        set => SetValue(ShowMaximizeButtonProperty, value);
    }

    public event RoutedEventHandler CloseClick
    {
        add => AddHandler(CloseClickEvent, value);
        remove => RemoveHandler(CloseClickEvent, value);
    }

    public event RoutedEventHandler MinimizeClick
    {
        add => AddHandler(MinimizeClickEvent, value);
        remove => RemoveHandler(MinimizeClickEvent, value);
    }

    public event RoutedEventHandler MaximizeClick
    {
        add => AddHandler(MaximizeClickEvent, value);
        remove => RemoveHandler(MaximizeClickEvent, value);
    }

    public event MouseButtonEventHandler TitleBarMouseDown
    {
        add => AddHandler(TitleBarMouseDownEvent, value);
        remove => RemoveHandler(TitleBarMouseDownEvent, value);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => RaiseEvent(new RoutedEventArgs(CloseClickEvent));
    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => RaiseEvent(new RoutedEventArgs(MinimizeClickEvent));
    private void MaximizeButton_Click(object sender, RoutedEventArgs e) => RaiseEvent(new RoutedEventArgs(MaximizeClickEvent));

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        RaiseEvent(new MouseButtonEventArgs(e.MouseDevice, e.Timestamp, e.ChangedButton)
        {
            RoutedEvent = TitleBarMouseDownEvent,
            Source = this
        });
    }
}
