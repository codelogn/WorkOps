using System;
using System.Collections.Generic;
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
        // Class names used by Chrome and Chromium-based browsers (Edge, Brave, etc.)
        private static readonly HashSet<string> ChromiumClassNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Chrome_WidgetWin_1",
            "Chrome_WidgetWin_0",
        };

        public Task<IReadOnlyCollection<BrowserTabInfo>> GetOpenBrowserTabsAsync()
        {
            var tabs = EnumerateBrowserWindows().ToList().AsReadOnly();
            return Task.FromResult((IReadOnlyCollection<BrowserTabInfo>)tabs);
        }

        public Task<IReadOnlyCollection<BrowserTabInfo>> SearchBrowserTabsAsync(string searchText)
        {
            var query = searchText?.Trim() ?? string.Empty;
            var all = EnumerateBrowserWindows().ToList();

            IReadOnlyCollection<BrowserTabInfo> results;
            if (string.IsNullOrWhiteSpace(query))
            {
                results = all.AsReadOnly();
            }
            else
            {
                // Score each tab: exact substring match scores highest, then fuzzy match.
                var scored = all
                    .Select(tab => (tab, score: ScoreMatch(tab.Title, query)))
                    .Where(x => x.score > 0)
                    .OrderByDescending(x => x.score)
                    .ThenBy(x => x.tab.Title, StringComparer.OrdinalIgnoreCase)
                    .Select(x => x.tab)
                    .ToList();
                results = scored.AsReadOnly();
            }

            return Task.FromResult((IReadOnlyCollection<BrowserTabInfo>)results);
        }

        public Task<bool> ActivateBrowserTabAsync(BrowserTabInfo tab)
        {
            if (tab == null)
                return Task.FromResult(false);

            try
            {
                var hwnd = tab.WindowHandle;
                // SwitchToThisWindow works across virtual desktops and handles
                // minimized / background / other-desktop windows more reliably than
                // SetForegroundWindow alone.
                SwitchToThisWindow(hwnd, true);
                ShowWindow(hwnd, ShowWindowCommands.Restore);
                SetForegroundWindow(hwnd);
                return Task.FromResult(true);
            }
            catch
            {
                return Task.FromResult(false);
            }
        }

        /// <summary>
        /// Scores how well <paramref name="title"/> matches <paramref name="query"/>.
        /// Returns 0 if no match. Higher = better match.
        /// </summary>
        internal static int ScoreMatch(string title, string query)
        {
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(query))
                return 0;

            // Exact substring match: highest score (base 10000, penalised by start position)
            var idx = title.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
                return 10000 - idx;

            // Fuzzy: every character of the query must appear in order in the title.
            // Score is: 1000 * (consecutive-run bonus) scaled by query coverage.
            return FuzzyScore(title.ToLowerInvariant(), query.ToLowerInvariant());
        }

        private static int FuzzyScore(string title, string query)
        {
            int qi = 0;           // position in query
            int consecutive = 0;
            int bonus = 0;
            int ti = 0;

            while (ti < title.Length && qi < query.Length)
            {
                if (title[ti] == query[qi])
                {
                    consecutive++;
                    // Reward consecutive character runs heavily
                    bonus += consecutive * consecutive;
                    qi++;
                }
                else
                {
                    consecutive = 0;
                }
                ti++;
            }

            // All query characters must be found for a match
            if (qi < query.Length)
                return 0;

            // Scale: maximum 9999 (below exact-substring floor of 10000)
            return Math.Min(9999, 100 + bonus);
        }

        private static IEnumerable<BrowserTabInfo> EnumerateBrowserWindows()
        {
            var windows = new List<BrowserTabInfo>();

            EnumWindows((hWnd, _) =>
            {
                // No visibility pre-filter: windows on other virtual desktops, background
                // Chrome windows, and long-running tabs are all reported as IsWindowVisible=false
                // AND IsIconic=false — filtering them out here is what makes "old tabs" disappear.
                // Class name + non-empty title is sufficient to identify real Chrome windows.

                var classNameBuilder = new StringBuilder(256);
                GetClassName(hWnd, classNameBuilder, classNameBuilder.Capacity);
                var className = classNameBuilder.ToString();

                if (!ChromiumClassNames.Contains(className))
                    return true;

                // Skip windows with no title
                var titleLen = GetWindowTextLength(hWnd);
                if (titleLen == 0)
                    return true;

                var titleBuilder = new StringBuilder(titleLen + 2);
                GetWindowText(hWnd, titleBuilder, titleBuilder.Capacity);
                var title = titleBuilder.ToString().Trim();
                if (string.IsNullOrWhiteSpace(title))
                    return true;

                GetWindowThreadProcessId(hWnd, out var processId);

                // Detect browser brand from process name for display
                var browserName = DetectBrowserName(processId);
                windows.Add(new BrowserTabInfo(hWnd, title, processId, browserName));
                return true;
            }, IntPtr.Zero);

            return windows.OrderBy(w => w.Title, StringComparer.OrdinalIgnoreCase);
        }

        private static string DetectBrowserName(int processId)
        {
            try
            {
                var proc = System.Diagnostics.Process.GetProcessById(processId);
                return proc.ProcessName.ToLowerInvariant() switch
                {
                    "msedge" => "Edge",
                    "brave" => "Brave",
                    "opera" => "Opera",
                    _ => "Chrome"
                };
            }
            catch
            {
                return "Chrome";
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);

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
