using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Automation;
using WinWork.Core.Utils;

namespace WinWork.UI.Services
{
    public record BrowserTabInfo(IntPtr WindowHandle, string Title, int ProcessId, string BrowserName = "Chrome", string Url = "");

    public interface IBrowserTabService
    {
        Task<IReadOnlyCollection<BrowserTabInfo>> GetOpenBrowserTabsAsync();
        Task<IReadOnlyCollection<BrowserTabInfo>> SearchBrowserTabsAsync(string searchText);
        Task<bool> ActivateBrowserTabAsync(BrowserTabInfo tab);
    }

    public class BrowserTabService : IBrowserTabService
    {
        private static readonly HashSet<string> ChromiumClassNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Chrome_WidgetWin_1",
            "Chrome_WidgetWin_0",
        };

        private readonly System.Net.Http.HttpClient _httpClient = new()
        {
            Timeout = TimeSpan.FromSeconds(3)
        };

        // Enumerating Chrome tabs via UI Automation walks the whole accessibility tree of every
        // Chrome window — hundreds of ms to seconds. We cache the result briefly so rapid
        // keystrokes reuse one enumeration instead of re-walking the tree on every character.
        private static readonly TimeSpan TabsCacheTtl = TimeSpan.FromSeconds(2.5);
        private readonly object _tabsCacheLock = new();
        private List<BrowserTabInfo>? _cachedTabs;
        private DateTime _tabsCacheTimeUtc;

        // Body text is fetched over HTTP — cache per URL so we don't refetch on every keystroke.
        private static readonly TimeSpan BodyCacheTtl = TimeSpan.FromSeconds(60);
        private const int MaxBodyFetches = 10;
        private readonly object _bodyCacheLock = new();
        private readonly Dictionary<string, (string text, DateTime timeUtc)> _bodyCache = new();

        // Chrome DevTools Protocol support for full URL enumeration and tab switching.
        private static readonly int[] CdpPorts = { 9222, 9229 };
        private static readonly TimeSpan CdpCacheTtl = TimeSpan.FromSeconds(3);
        private readonly object _cdpCacheLock = new();
        private List<CdpTabInfo>? _cdpCachedTabs;
        private DateTime _cdpCacheTimeUtc;

        public bool BodySearchEnabled { get; set; }

        /// <summary>
        /// Returns the open browser tabs, enumerating on a background thread and reusing a
        /// short-lived cache so the UI thread is never blocked by the UIA tree walk.
        /// Also enriches with Chrome DevTools Protocol data for full URL coverage.
        /// </summary>
        private async Task<List<BrowserTabInfo>> GetTabsAsync()
        {
            lock (_tabsCacheLock)
            {
                if (_cachedTabs != null && DateTime.UtcNow - _tabsCacheTimeUtc < TabsCacheTtl)
                    return _cachedTabs;
            }

            // Heavy UIA work off the UI thread.
            var uiaTabs = await Task.Run(() => EnumerateBrowserWindows().ToList());

            // Try CDP enrichment for full URLs
            var cdpTabs = await GetCdpTabsAsync();
            if (cdpTabs.Count > 0)
            {
                // Enrich UIA tabs with CDP URLs where title matches
                for (int i = 0; i < uiaTabs.Count; i++)
                {
                    if (string.IsNullOrWhiteSpace(uiaTabs[i].Url))
                    {
                        var cdpMatch = cdpTabs.FirstOrDefault(c =>
                            !string.IsNullOrWhiteSpace(c.Title) &&
                            uiaTabs[i].Title.Contains(c.Title, StringComparison.OrdinalIgnoreCase));
                        if (cdpMatch != null && !string.IsNullOrWhiteSpace(cdpMatch.Url))
                        {
                            uiaTabs[i] = uiaTabs[i] with { Url = cdpMatch.Url };
                        }
                    }
                }

                // Add CDP-only tabs that aren't in UIA results (background tabs)
                var uiaTitles = new HashSet<string>(uiaTabs.Select(t => t.Title), StringComparer.OrdinalIgnoreCase);
                foreach (var cdp in cdpTabs)
                {
                    if (!string.IsNullOrWhiteSpace(cdp.Title) && !uiaTitles.Contains(cdp.Title) && cdp.Type == "page")
                    {
                        uiaTabs.Add(new BrowserTabInfo(IntPtr.Zero, cdp.Title, 0, "Chrome", cdp.Url ?? ""));
                    }
                }
            }

            lock (_tabsCacheLock)
            {
                _cachedTabs = uiaTabs;
                _tabsCacheTimeUtc = DateTime.UtcNow;
            }
            return uiaTabs;
        }

        public async Task<IReadOnlyCollection<BrowserTabInfo>> GetOpenBrowserTabsAsync()
        {
            var tabs = await GetTabsAsync();
            return tabs.AsReadOnly();
        }

        public async Task<IReadOnlyCollection<BrowserTabInfo>> SearchBrowserTabsAsync(string searchText)
        {
            var query = searchText?.Trim() ?? string.Empty;
            var all = await GetTabsAsync();

            if (string.IsNullOrWhiteSpace(query))
                return all.AsReadOnly();

            var scored = new List<(BrowserTabInfo tab, int score)>();
            foreach (var tab in all)
            {
                // Score against both title and URL
                var titleScore = ScoreMatch(tab.Title, tab.Url, query);
                // Additional URL-specific scoring
                var urlScore = 0;
                if (!string.IsNullOrWhiteSpace(tab.Url) &&
                    tab.Url.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    urlScore = 500; // Strong URL match boost
                }
                var totalScore = titleScore + urlScore;
                if (totalScore > 0)
                    scored.Add((tab, totalScore));
            }

            // Optional body search: only the top candidates, fetched in parallel and cached,
            // so latency is bounded instead of (3s timeout × every matching tab) serially.
            if (BodySearchEnabled && scored.Count > 0)
            {
                var topForBody = scored
                    .OrderByDescending(x => x.score)
                    .Take(MaxBodyFetches)
                    .Where(x => x.tab.Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                             || x.tab.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var fetches = topForBody.Select(async x =>
                {
                    var body = await TryFetchBodyTextAsync(x.tab.Url);
                    var hit = body != null && body.Contains(query, StringComparison.OrdinalIgnoreCase);
                    return (x.tab, hit);
                });

                var fetchResults = await Task.WhenAll(fetches);
                var boosted = fetchResults.Where(r => r.hit).Select(r => r.tab).ToHashSet();

                if (boosted.Count > 0)
                {
                    for (int i = 0; i < scored.Count; i++)
                    {
                        if (boosted.Contains(scored[i].tab))
                            scored[i] = (scored[i].tab, scored[i].score + 1000);
                    }
                }
            }

            return scored
                .OrderByDescending(x => x.score)
                .ThenBy(x => x.tab.Title, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.tab)
                .ToList()
                .AsReadOnly();
        }

        public async Task<bool> ActivateBrowserTabAsync(BrowserTabInfo tab)
        {
            if (tab == null)
                return Task.FromResult(false).Result;

            try
            {
                // First try CDP to activate the tab (most reliable for switching tabs)
                if (!string.IsNullOrWhiteSpace(tab.Url))
                {
                    var activated = await TryActivateTabViaCdpAsync(tab.Url, tab.Title);
                    if (activated)
                        return true;
                }

                // Fallback: Use UI Automation to select the correct tab
                if (tab.WindowHandle != IntPtr.Zero)
                {
                    var uiaActivated = await Task.Run(() => TryActivateTabViaUia(tab));
                    if (uiaActivated)
                        return true;

                    // Last resort: just bring the window to front
                    var hwnd = tab.WindowHandle;
                    SwitchToThisWindow(hwnd, true);
                    ShowWindow(hwnd, ShowWindowCommands.Restore);
                    SetForegroundWindow(hwnd);
                    return true;
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryActivateTabViaUia(BrowserTabInfo tab)
        {
            try
            {
                var hwnd = tab.WindowHandle;
                // Bring window to foreground first
                SwitchToThisWindow(hwnd, true);
                ShowWindow(hwnd, ShowWindowCommands.Restore);
                SetForegroundWindow(hwnd);

                var windowElement = AutomationElement.FromHandle(hwnd);
                if (windowElement == null) return false;

                // Find all TabItem elements
                var tabCondition = new PropertyCondition(
                    AutomationElement.ControlTypeProperty, ControlType.TabItem);
                var tabs = windowElement.FindAll(TreeScope.Descendants, tabCondition);

                for (int i = 0; i < tabs.Count; i++)
                {
                    if (tabs[i] is not AutomationElement tabElement) continue;
                    var tabTitle = tabElement.Current.Name?.Trim() ?? string.Empty;

                    // Match by title
                    if (tabTitle.Equals(tab.Title, StringComparison.OrdinalIgnoreCase) ||
                        tab.Title.Contains(tabTitle, StringComparison.OrdinalIgnoreCase) ||
                        tabTitle.Contains(tab.Title, StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            if (tabElement.GetCurrentPattern(SelectionItemPattern.Pattern) is SelectionItemPattern selPattern)
                            {
                                selPattern.Select();
                                return true;
                            }
                        }
                        catch { }

                        // Fallback: try InvokePattern
                        try
                        {
                            if (tabElement.GetCurrentPattern(InvokePattern.Pattern) is InvokePattern invokePattern)
                            {
                                invokePattern.Invoke();
                                return true;
                            }
                        }
                        catch { }
                    }
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        private async Task<bool> TryActivateTabViaCdpAsync(string url, string title)
        {
            var cdpTabs = await GetCdpTabsAsync();
            if (cdpTabs.Count == 0) return false;

            // Find the matching tab by URL or title
            var match = cdpTabs.FirstOrDefault(t =>
                (!string.IsNullOrWhiteSpace(t.Url) &&
                 string.Equals(t.Url.TrimEnd('/'), url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(t.Title) &&
                 string.Equals(t.Title, title, StringComparison.OrdinalIgnoreCase)));

            if (match == null) return false;

            // Activate via CDP
            foreach (var port in CdpPorts)
            {
                try
                {
                    var activateUrl = $"http://localhost:{port}/json/activate/{match.Id}";
                    var response = await _httpClient.GetAsync(activateUrl);
                    if (response.IsSuccessStatusCode)
                    {
                        // Also bring the browser window to foreground
                        await Task.Delay(100);
                        var tabs = await GetTabsAsync();
                        var windowTab = tabs.FirstOrDefault(t => t.Title.Contains(title, StringComparison.OrdinalIgnoreCase));
                        if (windowTab != null && windowTab.WindowHandle != IntPtr.Zero)
                        {
                            SwitchToThisWindow(windowTab.WindowHandle, true);
                            ShowWindow(windowTab.WindowHandle, ShowWindowCommands.Restore);
                            SetForegroundWindow(windowTab.WindowHandle);
                        }
                        return true;
                    }
                }
                catch { }
            }

            return false;
        }

        internal static int ScoreMatch(string title, string url, string query) =>
            BrowserSearchScorer.ScoreMatch(title, url, query);

        // Backwards-compat overload (title-only search, no URL).
        internal static int ScoreMatch(string title, string query) =>
            BrowserSearchScorer.ScoreMatch(title, string.Empty, query);

        private static IEnumerable<BrowserTabInfo> EnumerateBrowserWindows()
        {
            // Try UIA first to get all tabs (not just active tab per window).
            // Fall back to EnumWindows if UIA returns nothing.
            var uiaTabs = TryEnumerateTabsViaUia();
            if (uiaTabs.Count > 0)
                return uiaTabs.OrderBy(w => w.Title, StringComparer.OrdinalIgnoreCase);

            return EnumerateBrowserWindowsViaWin32();
        }

        /// <summary>
        /// Uses Windows UI Automation to enumerate all Chrome tabs across all windows.
        /// Returns all TabItem elements — one per open tab — with their title and URL.
        /// Falls back gracefully: any exception returns an empty list.
        /// </summary>
        private static List<BrowserTabInfo> TryEnumerateTabsViaUia()
        {
            var result = new List<BrowserTabInfo>();
            try
            {
                // Collect real-browser HWNDs first via EnumWindows (fast). Skip Electron/CEF apps
                // (VS Code, Slack, …) here so we never walk their accessibility trees below.
                // pid→procName is cached within the pass: a multi-window browser reuses the same
                // PID, so we avoid repeated Process.GetProcessById calls.
                var chromeHwnds = new List<(IntPtr hwnd, int pid, string procName)>();
                var pidCache = new Dictionary<int, string?>();
                EnumWindows((hWnd, _) =>
                {
                    var cb = new StringBuilder(256);
                    GetClassName(hWnd, cb, cb.Capacity);
                    if (!ChromiumClassNames.Contains(cb.ToString()))
                        return true;

                    GetWindowThreadProcessId(hWnd, out var pid);
                    if (!pidCache.TryGetValue(pid, out var procName))
                    {
                        procName = TryGetProcessName(pid);
                        pidCache[pid] = procName;
                    }
                    if (!BrowserProcessHelper.IsBrowserProcess(procName))
                        return true;

                    chromeHwnds.Add((hWnd, pid, procName!));
                    return true;
                }, IntPtr.Zero);

                foreach (var (hwnd, processId, procName) in chromeHwnds)
                {
                    try
                    {
                        var windowElement = AutomationElement.FromHandle(hwnd);
                        if (windowElement == null) continue;

                        var browserName = BrowserProcessHelper.MapBrowserName(procName);

                        // Find all TabItem descendants = one per tab in the tab strip.
                        var tabCondition = new PropertyCondition(
                            AutomationElement.ControlTypeProperty, ControlType.TabItem);
                        var tabs = windowElement.FindAll(TreeScope.Descendants, tabCondition);

                        // Try to get the URL from the address bar (active tab only).
                        var activeUrl = TryGetActiveTabUrl(windowElement);

                        if (tabs.Count == 0)
                        {
                            // No tab strip found — add the window title as a single entry.
                            var titleLen = GetWindowTextLength(hwnd);
                            if (titleLen > 0)
                            {
                                var tb = new StringBuilder(titleLen + 2);
                                GetWindowText(hwnd, tb, tb.Capacity);
                                var t = tb.ToString().Trim();
                                if (!string.IsNullOrEmpty(t))
                                    result.Add(new BrowserTabInfo(hwnd, t, processId, browserName, activeUrl));
                            }
                            continue;
                        }

                        // Identify which tab is active (selected) so we can attach the URL to it.
                        int? activeIndex = null;
                        for (int i = 0; i < tabs.Count; i++)
                        {
                            try
                            {
                                if (tabs[i] is AutomationElement tab)
                                {
                                    var selPat = tab.GetCurrentPattern(SelectionItemPattern.Pattern) as SelectionItemPattern;
                                    if (selPat?.Current.IsSelected == true)
                                    {
                                        activeIndex = i;
                                        break;
                                    }
                                }
                            }
                            catch { }
                        }

                        for (int i = 0; i < tabs.Count; i++)
                        {
                            try
                            {
                                if (tabs[i] is not AutomationElement tab) continue;
                                var tabTitle = tab.Current.Name?.Trim() ?? string.Empty;
                                if (string.IsNullOrEmpty(tabTitle)) continue;
                                var tabUrl = (i == activeIndex) ? activeUrl : string.Empty;
                                result.Add(new BrowserTabInfo(hwnd, tabTitle, processId, browserName, tabUrl));
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return result;
        }

        private static string TryGetActiveTabUrl(AutomationElement windowElement)
        {
            try
            {
                // The address bar is an Edit control inside a toolbar/combobox.
                var editCondition = new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                    new PropertyCondition(AutomationElement.IsValuePatternAvailableProperty, true));
                var edit = windowElement.FindFirst(TreeScope.Descendants, editCondition);
                if (edit == null) return string.Empty;

                var valPat = edit.GetCurrentPattern(ValuePattern.Pattern) as ValuePattern;
                var raw = valPat?.Current.Value?.Trim() ?? string.Empty;

                // Chrome's address bar shows the URL when the bar is not focused.
                // If it looks like a URL, keep it; otherwise discard.
                if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                    raw.StartsWith("chrome://", StringComparison.OrdinalIgnoreCase) ||
                    raw.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                {
                    return raw;
                }

                // Could be a bare domain (e.g. "github.com/user/repo") — return as-is.
                if (raw.Contains('.') && !raw.Contains(' '))
                    return raw;

                return string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static IEnumerable<BrowserTabInfo> EnumerateBrowserWindowsViaWin32()
        {
            var windows = new List<BrowserTabInfo>();
            var pidCache = new Dictionary<int, string?>();

            EnumWindows((hWnd, _) =>
            {
                // No visibility pre-filter: windows on other virtual desktops, background
                // Chrome windows, and long-running tabs are all reported as IsWindowVisible=false
                // AND IsIconic=false — filtering them out here is what makes "old tabs" disappear.
                var classNameBuilder = new StringBuilder(256);
                GetClassName(hWnd, classNameBuilder, classNameBuilder.Capacity);
                var className = classNameBuilder.ToString();

                if (!ChromiumClassNames.Contains(className))
                    return true;

                GetWindowThreadProcessId(hWnd, out var processId);
                if (!pidCache.TryGetValue(processId, out var procName))
                {
                    procName = TryGetProcessName(processId);
                    pidCache[processId] = procName;
                }
                // Skip Electron/CEF apps that share the Chromium window class.
                if (!BrowserProcessHelper.IsBrowserProcess(procName))
                    return true;

                var titleLen = GetWindowTextLength(hWnd);
                if (titleLen == 0)
                    return true;

                var titleBuilder = new StringBuilder(titleLen + 2);
                GetWindowText(hWnd, titleBuilder, titleBuilder.Capacity);
                var title = titleBuilder.ToString().Trim();
                if (string.IsNullOrWhiteSpace(title))
                    return true;

                var browserName = BrowserProcessHelper.MapBrowserName(procName);
                windows.Add(new BrowserTabInfo(hWnd, title, processId, browserName));
                return true;
            }, IntPtr.Zero);

            return windows.OrderBy(w => w.Title, StringComparer.OrdinalIgnoreCase);
        }

        private async Task<string?> TryFetchBodyTextAsync(string url)
        {
            lock (_bodyCacheLock)
            {
                if (_bodyCache.TryGetValue(url, out var cached) &&
                    DateTime.UtcNow - cached.timeUtc < BodyCacheTtl)
                {
                    return cached.text;
                }
            }

            try
            {
                var html = await _httpClient.GetStringAsync(url);
                // Strip tags with a simple regex and collapse whitespace.
                var text = Regex.Replace(html, "<[^>]+>", " ");
                text = Regex.Replace(text, @"\s+", " ");

                lock (_bodyCacheLock)
                {
                    _bodyCache[url] = (text, DateTime.UtcNow);
                }
                return text;
            }
            catch
            {
                return null;
            }
        }

        private static string? TryGetProcessName(int processId)
        {
            try { return System.Diagnostics.Process.GetProcessById(processId).ProcessName; }
            catch { return null; }
        }

        /// <summary>
        /// Gets open Chrome tabs via Chrome DevTools Protocol (CDP).
        /// Chrome must be running with --remote-debugging-port=9222 for this to work.
        /// Falls back gracefully if CDP is not available.
        /// </summary>
        private async Task<List<CdpTabInfo>> GetCdpTabsAsync()
        {
            lock (_cdpCacheLock)
            {
                if (_cdpCachedTabs != null && DateTime.UtcNow - _cdpCacheTimeUtc < CdpCacheTtl)
                    return _cdpCachedTabs;
            }

            var tabs = new List<CdpTabInfo>();
            foreach (var port in CdpPorts)
            {
                try
                {
                    var json = await _httpClient.GetStringAsync($"http://localhost:{port}/json");
                    var parsed = JsonSerializer.Deserialize<List<CdpTabInfo>>(json, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                    if (parsed != null && parsed.Count > 0)
                    {
                        tabs = parsed;
                        break;
                    }
                }
                catch { }
            }

            lock (_cdpCacheLock)
            {
                _cdpCachedTabs = tabs;
                _cdpCacheTimeUtc = DateTime.UtcNow;
            }
            return tabs;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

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

    /// <summary>
    /// Represents a tab as reported by Chrome DevTools Protocol (/json endpoint).
    /// </summary>
    internal class CdpTabInfo
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Url { get; set; } = "";
        public string Type { get; set; } = "";
        public string WebSocketDebuggerUrl { get; set; } = "";
    }
}
