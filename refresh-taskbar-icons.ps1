# Force refresh taskbar icons
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;

public class TaskbarRefresh
{
    [DllImport("user32.dll")]
    public static extern bool SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    
    [DllImport("user32.dll")]
    public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
    
    public static void RefreshTaskbar()
    {
        IntPtr taskbarHandle = FindWindow("Shell_TrayWnd", null);
        if (taskbarHandle != IntPtr.Zero)
        {
            SendMessage(taskbarHandle, 0x001A, IntPtr.Zero, IntPtr.Zero); // WM_SETTINGCHANGE
        }
    }
}
"@

# Refresh the taskbar
[TaskbarRefresh]::RefreshTaskbar()

# Also refresh system tray
$systemTray = Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;

public class SystemTrayRefresh
{
    [DllImport("user32.dll")]
    public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
    
    [DllImport("user32.dll")]
    public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    
    public static void RefreshSystemTray()
    {
        IntPtr trayHandle = FindWindow("Shell_TrayWnd", null);
        if (trayHandle != IntPtr.Zero)
        {
            PostMessage(trayHandle, 0x001A, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
"@

Write-Host "Taskbar and system tray refresh completed."