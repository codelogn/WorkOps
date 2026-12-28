using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WinWork.Core.PeerSync;

namespace WinWork.UI.Views;

/// <summary>The question on the sharing device: a device wants to pair, do both screens show this code?</summary>
public sealed class LanPairingWindow : Window
{
    private readonly PeerSyncManager _manager;
    private bool _answered;
    public PeerPairingRequest Request { get; }

    public LanPairingWindow(PeerSyncManager manager, PeerPairingRequest request)
    {
        _manager = manager; Request = request;
        Title = "WorkOps - Pair a device"; Width = 460; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true; // It has to be answered within two minutes, whatever app is in front.
        Background = new SolidColorBrush(Color.FromRgb(43, 45, 48));
        TextBlock Text(string text, double size, double bottom, bool bold = false) => new()
        {
            Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, 0, 0, bottom)
        };
        var code = Text(PeerPairingCode.Display(request.Code), 44, 12, bold: true);
        code.FontFamily = new FontFamily("Consolas"); code.HorizontalAlignment = HorizontalAlignment.Center;
        AutomationProperties.SetName(code, "Pairing code " + PeerPairingCode.Display(request.Code));
        var status = Text("", 13, 0);
        var allow = new Button { Content = "Allow", MinWidth = 110, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 0) };
        var refuse = new Button { Content = "Don't allow", MinWidth = 110, Padding = new Thickness(14, 8, 14, 8), IsCancel = true };
        if (Application.Current?.TryFindResource("SuccessButtonStyle") is Style green) allow.Style = green;
        if (Application.Current?.TryFindResource("ModernButtonStyle") is Style plain) refuse.Style = plain;
        allow.Click += async (_, _) =>
        {
            allow.IsEnabled = refuse.IsEnabled = false; _answered = true; status.Text = "Backing up this library…";
            try
            {
                if (await Task.Run(() => _manager.AllowAsync(Request))) { Close(); return; }
                status.Text = $"{Request.DeviceName} stopped waiting. Start pairing again there.";
            }
            catch (Exception ex) { PeerSyncLog.Error("pair", "Allowing a device", ex); status.Text = "Not paired: " + ex.Message; _manager.Refuse(Request); }
            refuse.Content = "Close"; refuse.IsEnabled = true;
        };
        refuse.Click += (_, _) => Close();
        Closed += (_, _) => { if (!_answered) _manager.Refuse(Request); }; // Closing the window is a no.
        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Children =
            {
                Text($"{request.DeviceName} wants to pair", 20, 6, bold: true),
                Text($"{PeerSyncClient.Platform(request.Platform)} at {request.Address}", 13, 16),
                code,
                Text($"Press Allow only if {request.DeviceName} shows the same code. It can then read and change this device's WorkOps items.", 14, 16),
                new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10), Children = { allow, refuse } },
                status
            }
        };
    }

    /// <summary>The other device cancelled or the request ran out: nothing left to answer.</summary>
    public void Withdraw() { if (_answered) return; _answered = true; Close(); }

    /// <summary>Shows the question whenever a device asks, from any page of the app.</summary>
    public static void Listen(PeerSyncManager manager)
    {
        LanPairingWindow? open = null;
        manager.Pairing.Changed += () => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            var current = manager.Pairing.Current;
            if (open != null && open.Request.Id != current?.Id) { open.Withdraw(); }
            if (current == null || open?.Request.Id == current.Id) return;
            var window = open = new LanPairingWindow(manager, current);
            // Requests expire without an event when nobody answers.
            var expiry = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            expiry.Tick += (_, _) => { if (manager.Pairing.Current?.Id != current.Id) window.Withdraw(); };
            window.Closed += (_, _) => { expiry.Stop(); if (open == window) open = null; };
            expiry.Start(); window.Show(); window.Activate();
        });
    }
}
