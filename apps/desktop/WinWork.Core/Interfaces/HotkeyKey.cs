namespace WinWork.Core.Interfaces;

/// <summary>Logical shortcut keys for non-Windows hosts; not native scan codes.</summary>
public enum HotkeyKey
{
    None, A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    D0, D1, D2, D3, D4, D5, D6, D7, D8, D9, Space,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12
}

/// <summary>Portable tray notification severity; hosts map it to their native UI.</summary>
public enum TrayNotificationIcon { None, Info, Warning, Error }
