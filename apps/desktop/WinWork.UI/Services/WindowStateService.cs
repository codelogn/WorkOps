using System;
using System.Threading;
using System.Windows;
using WinWork.Core.Services;
using WinWork.Core.Utils;

namespace WinWork.UI.Services;

/// <summary>
/// Tracks and restores per-window position/size/state across restarts.
/// Call <c>Track(window, key)</c> once in a window's constructor.
/// State is stored in the ISettingsService key/value table under "WindowState.{key}".
/// </summary>
public sealed class WindowStateService
{
    private readonly ISettingsService _settings;

    public WindowStateService(ISettingsService settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    /// <summary>
    /// Attaches position/state tracking to <paramref name="window"/> using
    /// <paramref name="key"/> as the unique identifier (e.g. "ToDo", "SearchBar").
    /// Call once, in the window constructor or Loaded handler.
    /// </summary>
    public void Track(Window window, string key)
    {
        if (window == null) throw new ArgumentNullException(nameof(window));
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Key must not be empty.", nameof(key));

        var storageKey = $"WindowState.{key}";

        // Restore on first render (SourceInitialized fires after the HWND exists
        // but before the window is shown, so position takes effect without flicker).
        window.SourceInitialized += async (_, _) =>
        {
            try
            {
                var json = await _settings.GetSettingAsync(storageKey);
                var placement = WindowPlacement.TryParse(json);
                if (placement == null || !placement.IsReasonable()) return;

                // Clamp to the current virtual screen so the window can't land off-screen.
                var screen = GetVirtualScreen();
                placement = placement.ClampToScreen(screen.left, screen.top, screen.right, screen.bottom);

                window.Left   = placement.Left;
                window.Top    = placement.Top;
                window.Width  = placement.Width;
                window.Height = placement.Height;

                // Don't restore Minimized — that's a confusing startup state.
                if (placement.State == WindowPlacement.StateMaximized)
                    window.WindowState = WindowState.Maximized;
            }
            catch { /* never prevent the window from opening */ }
        };

        // Debounced save on geometry changes
        Timer? debounce = null;
        void ScheduleSave()
        {
            debounce?.Dispose();
            debounce = new Timer(_ => SaveAsync(window, storageKey), null, 500, Timeout.Infinite);
        }

        window.LocationChanged += (_, _) => ScheduleSave();
        window.SizeChanged     += (_, _) => ScheduleSave();
        window.StateChanged    += (_, _) => ScheduleSave();

        // Save wasOpen=false on close
        window.Closing += async (_, _) =>
        {
            debounce?.Dispose();
            try { await SaveImplAsync(window, storageKey, wasOpen: false); } catch { }
        };

        // Mark wasOpen=true once actually visible
        window.IsVisibleChanged += async (_, e) =>
        {
            if (e.NewValue is true)
            {
                try { await SaveImplAsync(window, storageKey, wasOpen: true); } catch { }
            }
        };
    }

    /// <summary>
    /// Returns true if the window with <paramref name="key"/> was open when the app last closed.
    /// </summary>
    public async Task<bool> WasOpenAsync(string key)
    {
        try
        {
            var json = await _settings.GetSettingAsync($"WindowState.{key}");
            var placement = WindowPlacement.TryParse(json);
            return placement?.WasOpen ?? false;
        }
        catch { return false; }
    }

    private async void SaveAsync(Window window, string storageKey)
    {
        try { await SaveImplAsync(window, storageKey, wasOpen: true); } catch { }
    }

    private async Task SaveImplAsync(Window window, string storageKey, bool wasOpen)
    {
        WindowPlacement placement = null!;
        // Window properties must be read on the UI thread
        window.Dispatcher.Invoke(() =>
        {
            var (left, top, width, height) = window.WindowState == WindowState.Normal
                ? (window.Left, window.Top, window.Width, window.Height)
                : (window.RestoreBounds.Left, window.RestoreBounds.Top,
                   window.RestoreBounds.Width, window.RestoreBounds.Height);

            var state = window.WindowState switch
            {
                WindowState.Maximized => WindowPlacement.StateMaximized,
                WindowState.Minimized => WindowPlacement.StateMinimized,
                _ => WindowPlacement.StateNormal
            };

            placement = new WindowPlacement(left, top, width, height, state, wasOpen);
        });

        await _settings.SetSettingAsync(storageKey, placement.Serialize());
    }

    private static (double left, double top, double right, double bottom) GetVirtualScreen() =>
    (
        SystemParameters.VirtualScreenLeft,
        SystemParameters.VirtualScreenTop,
        SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth,
        SystemParameters.VirtualScreenTop  + SystemParameters.VirtualScreenHeight
    );
}
