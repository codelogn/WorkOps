using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace WinWork.UI.Services
{
    public record BrowserTabInfo(IntPtr WindowHandle, string Title, int ProcessId, string BrowserName = "Chrome");

    public interface IBrowserTabService
    {
        Task<IReadOnlyCollection<BrowserTabInfo>> GetOpenBrowserTabsAsync();
        Task<IReadOnlyCollection<BrowserTabInfo>> SearchBrowserTabsAsync(string searchText);
        Task<bool> ActivateBrowserTabAsync(BrowserTabInfo tab);
    }

    public class BrowserTabService : IBrowserTabService
    {
        public Task<IReadOnlyCollection<BrowserTabInfo>> GetOpenBrowserTabsAsync()
        {
            var tabs = EnumerateBrowserWindows().ToList().AsReadOnly();
            return Task.FromResult((IReadOnlyCollection<BrowserTabInfo>)tabs);
        }

        public Task<IReadOnlyCollection<BrowserTabInfo>> SearchBrowserTabsAsync(string searchText)
        {
            var query = searchText?.Trim() ?? string.Empty;
            var tabs = EnumerateBrowserWindows()
                .Where(tab => string.IsNullOrWhiteSpace(query) || tab.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToList()
                .AsReadOnly();

            return Task.FromResult((IReadOnlyCollection<BrowserTabInfo>)tabs);
        }

        public Task<bool> ActivateBrowserTabAsync(BrowserTabInfo tab)
        {
            if (tab == null)
                return Task.FromResult(false);

            if (!IsWindowVisible(tab.WindowHandle))
                return Task.FromResult(false);

            SetForegroundWindow(tab.WindowHandle);
            ShowWindow(tab.WindowHandle, ShowWindowCommands.Restore);
            return Task.FromResult(true);
        }

        private static IEnumerable<BrowserTabInfo> EnumerateBrowserWindows()
        {
            var windows = new List<BrowserTabInfo>();

            EnumWindows((hWnd, lParam) =>
            {
                if (!IsWindowVisible(hWnd))
                    return true;

                var classNameBuilder = new StringBuilder(256);
                GetClassName(hWnd, classNameBuilder, classNameBuilder.Capacity);
                var className = classNameBuilder.ToString();

                if (!string.Equals(className, "Chrome_WidgetWin_1", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(className, "Chrome_WidgetWin_0", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                var titleBuilder = new StringBuilder(1024);
                GetWindowText(hWnd, titleBuilder, titleBuilder.Capacity);
                var title = titleBuilder.ToString()?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(title))
                    return true;

                _ = GetWindowThreadProcessId(hWnd, out var processId);

                if (!string.IsNullOrWhiteSpace(title))
                {
                    windows.Add(new BrowserTabInfo(hWnd, title, processId));
                }

                return true;
            }, IntPtr.Zero);

            return windows.OrderBy(w => w.Title, StringComparer.OrdinalIgnoreCase);
        }

        private const int MaxClassNameLength = 256;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")] 
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ShowWindow(IntPtr hWnd, ShowWindowCommands nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int lpdwProcessId);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        private enum ShowWindowCommands
        {
            Hide = 0,
            ShowNormal = 1,
            ShowMinimized = 2,
            ShowMaximized = 3,
            Restore = 9
        }
    }
}
