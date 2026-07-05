namespace WinWork.Core.Interfaces;

/// <summary>
/// Lets the tray menu (WinWork.Core) query and toggle the floating bars
/// (widget control bar and dock bar) without referencing the UI layer.
/// Implemented in WinWork.UI where the bar windows live.
/// </summary>
public interface ITrayBarToggleService
{
    bool IsControlBarVisible { get; }
    bool IsDockBarVisible { get; }
    void ToggleControlBar();
    void ToggleDockBar();
}
