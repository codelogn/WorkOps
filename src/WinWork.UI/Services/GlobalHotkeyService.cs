using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace WinWork.UI.Services
{
    public interface IGlobalHotkeyService
    {
        bool RegisterHotkey(Key key, ModifierKeys modifiers, Action callback);
        void UnregisterHotkey(Key key, ModifierKeys modifiers);
        void UnregisterAllHotkeys();
    }

    public class GlobalHotkeyService : IGlobalHotkeyService, IDisposable
    {
        #region Windows API

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        private const int WM_HOTKEY = 0x0312;

        // Modifier key flags
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint MOD_WIN = 0x0008;

        #endregion

        private readonly Dictionary<int, Action> _hotkeys = new();
        private readonly Dictionary<int, (Key key, ModifierKeys modifiers)> _hotkeyInfo = new();
        private int _hotkeyIdCounter = 1000;
        private IntPtr _windowHandle;
        private HwndSource? _hwndSource;

        public GlobalHotkeyService()
        {
            // We'll initialize the window handle when first hotkey is registered
        }

        private void EnsureWindowHandle()
        {
            if (_windowHandle == IntPtr.Zero)
            {
                // Create a message-only window for receiving hotkey messages
                var window = Application.Current.MainWindow;
                if (window != null)
                {
                    _windowHandle = new WindowInteropHelper(window).Handle;
                    
                    if (_windowHandle == IntPtr.Zero)
                    {
                        // Window not yet shown, wait for it
                        window.SourceInitialized += (s, e) =>
                        {
                            _windowHandle = new WindowInteropHelper(window).Handle;
                            SetupMessageHook();
                        };
                    }
                    else
                    {
                        SetupMessageHook();
                    }
                }
            }
        }

        private void SetupMessageHook()
        {
            if (_windowHandle != IntPtr.Zero && _hwndSource == null)
            {
                _hwndSource = HwndSource.FromHwnd(_windowHandle);
                _hwndSource?.AddHook(WndProc);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int hotkeyId = wParam.ToInt32();
                if (_hotkeys.TryGetValue(hotkeyId, out var callback))
                {
                    try
                    {
                        callback?.Invoke();
                    }
                    catch (Exception ex)
                    {
                        // Log error but don't crash
                        System.Diagnostics.Debug.WriteLine($"Error executing hotkey callback: {ex.Message}");
                    }
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        public bool RegisterHotkey(Key key, ModifierKeys modifiers, Action callback)
        {
            try
            {
                EnsureWindowHandle();
                
                if (_windowHandle == IntPtr.Zero)
                {
                    System.Diagnostics.Debug.WriteLine("Cannot register hotkey: Window handle not available");
                    return false;
                }

                // Convert WPF keys to Win32 virtual keys
                uint vkCode = (uint)KeyInterop.VirtualKeyFromKey(key);
                uint modifierFlags = ConvertModifiers(modifiers);

                int hotkeyId = _hotkeyIdCounter++;

                bool success = RegisterHotKey(_windowHandle, hotkeyId, modifierFlags, vkCode);
                
                if (success)
                {
                    _hotkeys[hotkeyId] = callback;
                    _hotkeyInfo[hotkeyId] = (key, modifiers);
                    System.Diagnostics.Debug.WriteLine($"Registered hotkey: {modifiers}+{key} (ID: {hotkeyId})");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"Failed to register hotkey: {modifiers}+{key}");
                }

                return success;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Exception registering hotkey: {ex.Message}");
                return false;
            }
        }

        public void UnregisterHotkey(Key key, ModifierKeys modifiers)
        {
            try
            {
                var hotkeyToRemove = _hotkeyInfo.FirstOrDefault(kvp => 
                    kvp.Value.key == key && kvp.Value.modifiers == modifiers);

                if (hotkeyToRemove.Key != 0)
                {
                    UnregisterHotKey(_windowHandle, hotkeyToRemove.Key);
                    _hotkeys.Remove(hotkeyToRemove.Key);
                    _hotkeyInfo.Remove(hotkeyToRemove.Key);
                    System.Diagnostics.Debug.WriteLine($"Unregistered hotkey: {modifiers}+{key}");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Exception unregistering hotkey: {ex.Message}");
            }
        }

        public void UnregisterAllHotkeys()
        {
            try
            {
                foreach (var hotkeyId in _hotkeys.Keys.ToList())
                {
                    UnregisterHotKey(_windowHandle, hotkeyId);
                }
                
                _hotkeys.Clear();
                _hotkeyInfo.Clear();
                System.Diagnostics.Debug.WriteLine("All hotkeys unregistered");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Exception unregistering all hotkeys: {ex.Message}");
            }
        }

        private static uint ConvertModifiers(ModifierKeys modifiers)
        {
            uint result = 0;
            
            if (modifiers.HasFlag(ModifierKeys.Alt))
                result |= MOD_ALT;
            if (modifiers.HasFlag(ModifierKeys.Control))
                result |= MOD_CONTROL;
            if (modifiers.HasFlag(ModifierKeys.Shift))
                result |= MOD_SHIFT;
            if (modifiers.HasFlag(ModifierKeys.Windows))
                result |= MOD_WIN;
                
            return result;
        }

        public void Dispose()
        {
            UnregisterAllHotkeys();
            _hwndSource?.RemoveHook(WndProc);
            _hwndSource?.Dispose();
        }
    }
}