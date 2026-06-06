# Force refresh taskbar icons and icon cache
Write-Host "Stopping Explorer..."
Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue

Write-Host "Clearing icon cache..."
$iconCachePaths = @(
    "$env:LOCALAPPDATA\IconCache.db",
    "$env:LOCALAPPDATA\Microsoft\Windows\Explorer\iconcache_*.db"
)

foreach ($path in $iconCachePaths) {
    if (Test-Path $path) {
        Remove-Item $path -Force -ErrorAction SilentlyContinue
        Write-Host "Deleted: $path"
    }
}

Write-Host "Restarting Explorer..."
Start-Process explorer

Write-Host "Waiting for Explorer to initialize..."
Start-Sleep -Seconds 2

# Force refresh taskbar - only add type if it doesn't exist
if (-not ([System.Management.Automation.PSTypeName]'TaskbarRefresh').Type) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;

public class TaskbarRefresh
{
    [DllImport("user32.dll")]
    public static extern bool SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    
    [DllImport("user32.dll")]
    public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
    
    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
    
    public static void RefreshTaskbar()
    {
        // Refresh icon cache
        SHChangeNotify(0x8000000, 0x1000, IntPtr.Zero, IntPtr.Zero);
        
        // Refresh taskbar
        IntPtr taskbarHandle = FindWindow("Shell_TrayWnd", null);
        if (taskbarHandle != IntPtr.Zero)
        {
            IntPtr result;
            SendMessageTimeout(taskbarHandle, 0x001A, IntPtr.Zero, IntPtr.Zero, 2, 5000, out result);
        }
    }
}
"@
}

# Refresh the taskbar
[TaskbarRefresh]::RefreshTaskbar()

Write-Host "Icon cache cleared and taskbar refreshed successfully!"
Write-Host "Please check your pinned taskbar icons now."