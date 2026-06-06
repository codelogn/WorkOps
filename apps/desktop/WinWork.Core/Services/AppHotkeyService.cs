using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Services;

public class AppHotkeyService
{
    private readonly IGlobalHotkeysService _hotkeyService;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Dictionary<string, int> _hotkeyToAppId = new();

    public AppHotkeyService(
        IGlobalHotkeysService hotkeyService,
        IServiceScopeFactory scopeFactory)
    {
        _hotkeyService = hotkeyService;
        _scopeFactory = scopeFactory;
        
        _hotkeyService.HotKeyPressed += OnHotkeyPressed;
    }

    public async Task RegisterAppHotkeysAsync()
    {
        try
        {
            // Clear existing app hotkeys
            foreach (var name in _hotkeyToAppId.Keys.ToList())
            {
                _hotkeyService.UnregisterHotKey(name);
            }
            _hotkeyToAppId.Clear();

            // Load all active hotkey triggers
            using var scope = _scopeFactory.CreateScope();
            var triggerService = scope.ServiceProvider.GetRequiredService<IAppTriggerService>();
            var triggers = await triggerService.GetActiveCronTriggersAsync(); // This gets all triggers
            var hotkeyTriggers = triggers.Where(t => 
                t.TriggerType == "Hotkey" && 
                t.IsEnabled && 
                !string.IsNullOrEmpty(t.HotkeyCombo)).ToList();

            foreach (var trigger in hotkeyTriggers)
            {
                if (ParseHotkey(trigger.HotkeyCombo!, out var key, out var modifiers))
                {
                    var name = $"App_{trigger.AppId}_{trigger.Id}";
                    if (_hotkeyService.RegisterHotKey(name, key, modifiers))
                    {
                        _hotkeyToAppId[name] = trigger.AppId;
                    }
                }
            }
        }
        catch
        {
            // Silently fail if hotkeys can't be registered
        }
    }

    private void OnHotkeyPressed(object? sender, string hotkeyName)
    {
        if (_hotkeyToAppId.TryGetValue(hotkeyName, out var appId))
        {
            // Execute app in background
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var appService = scope.ServiceProvider.GetRequiredService<IAppService>();
                    await appService.ExecuteAppAsync(appId);
                }
                catch
                {
                    // Silently fail
                }
            });
        }
    }

    private bool ParseHotkey(string hotkeyCombo, out Keys key, out ModifierKeys modifiers)
    {
        key = Keys.None;
        modifiers = ModifierKeys.None;

        try
        {
            // Format: "Ctrl+Alt+A" or "Win+Shift+F"
            var parts = hotkeyCombo.Split('+', StringSplitOptions.TrimEntries);
            if (parts.Length < 2) return false;

            // Parse modifiers
            foreach (var part in parts.Take(parts.Length - 1))
            {
                switch (part.ToUpper())
                {
                    case "CTRL":
                    case "CONTROL":
                        modifiers |= ModifierKeys.Control;
                        break;
                    case "ALT":
                        modifiers |= ModifierKeys.Alt;
                        break;
                    case "SHIFT":
                        modifiers |= ModifierKeys.Shift;
                        break;
                    case "WIN":
                    case "WINDOWS":
                        modifiers |= ModifierKeys.Windows;
                        break;
                }
            }

            // Parse key
            var keyStr = parts.Last().ToUpper();
            if (Enum.TryParse<Keys>(keyStr, true, out var parsedKey))
            {
                key = parsedKey;
                return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }
}
