using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using WinWork.Core.PeerSync;

namespace WorkOps.Mac.Views;

/// <summary>The question on the sharing Mac: a device wants to pair, do both screens show this code?</summary>
public sealed class LanPairingWindow : GlassWindow
{
    private readonly PeerSyncManager _manager;
    private bool _answered;
    public PeerPairingRequest Request { get; }
    public Button Allow { get; }

    public LanPairingWindow(PeerSyncManager manager, PeerPairingRequest request)
    {
        _manager = manager; Request = request;
        Title = "WorkOps · Pair a device"; Width = 480; Height = 380; CanResize = false;
        Topmost = true; // It has to be answered within two minutes, whatever app is in front.
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Allow = Ui.Button("Allow", () => _ = Run(AllowAsync), true);
        var code = new TextBlock
        {
            Text = PeerPairingCode.Display(request.Code), FontSize = 46, FontWeight = FontWeight.Bold, Name = "PairingCode",
            FontFamily = new FontFamily("Menlo, Consolas, monospace"), HorizontalAlignment = HorizontalAlignment.Center
        };
        var body = Ui.Stack(code, Ui.Text($"Press Allow only if {request.DeviceName} shows the same code. It can then read and change this Mac's WorkOps items.", 14));
        body.Spacing = 14;
        Content = Frame($"{request.DeviceName} wants to pair", $"{PeerSyncClient.Platform(request.Platform)} at {request.Address}", body,
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { Ui.Button("Don't allow", Close), Allow } });
        Closed += (_, _) => { if (!_answered) _manager.Refuse(Request); }; // Closing the window is a no.
    }

    private async Task AllowAsync()
    {
        if (_answered) return;
        _answered = true; Allow.IsEnabled = false; Status.Text = "Backing up this library…";
        bool allowed;
        try { allowed = await Task.Run(() => _manager.AllowAsync(Request)); }
        catch { _manager.Refuse(Request); throw; }
        if (allowed) Close();
        else Status.Text = $"{Request.DeviceName} stopped waiting. Start pairing again there.";
    }

    /// <summary>The other device cancelled or the request ran out: nothing left to answer.</summary>
    public void Withdraw() { if (_answered) return; _answered = true; Close(); }
}
