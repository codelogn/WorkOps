namespace WinWork.Core.Interfaces;

/// <summary>
/// Lets the tray menu (WinWork.Core) query and toggle the Dock (WidgetControlBar)
/// without referencing the UI layer. Implemented in WinWork.UI where the bar lives.
/// </summary>
public interface ITrayBarToggleService
{
    bool IsControlBarVisible { get; }
    void ToggleControlBar();
}
