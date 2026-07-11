using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;
using WinWork.UI.Services;

namespace WinWork.UI.ViewModels
{
    /// <summary>
    /// ViewModel for the global search overlay window
    /// </summary>
    public class GlobalSearchViewModel : ViewModelBase
    {
        private readonly ILinkService _linkService;
        private readonly ILinkOpenerService _linkOpenerService;
        private readonly IToolService _toolService;
        private readonly IBrowserTabService _browserTabService;

        private string _searchText = string.Empty;
        private bool _isLoading;
        private SearchResultItemViewModel? _selectedResult;

        // Debounce so we don't run a full search (incl. the Chrome UIA tab walk) on every keystroke.
        private const int SearchDebounceMs = 250;
        private CancellationTokenSource? _searchCts;

        public ObservableCollection<SearchResultItemViewModel> SearchResults { get; }

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetProperty(ref _searchText, value))
                {
                    DebouncedSearch(value);
                }
            }
        }

        /// <summary>
        /// Cancels any pending/in-flight search and schedules a new one after a short delay,
        /// so a burst of keystrokes results in a single search of the final term.
        /// </summary>
        private async void DebouncedSearch(string term)
        {
            _searchCts?.Cancel();
            var cts = new CancellationTokenSource();
            _searchCts = cts;
            var token = cts.Token;

            try
            {
                // Empty term clears immediately; otherwise wait for typing to settle.
                if (!string.IsNullOrWhiteSpace(term))
                    await Task.Delay(SearchDebounceMs, token);

                if (token.IsCancellationRequested) return;
                await PerformSearchAsync(term, token);
            }
            catch (TaskCanceledException)
            {
                // Superseded by a newer keystroke — ignore.
            }
            catch (Exception ex)
            {
            }
        }

        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                if (SetProperty(ref _isLoading, value))
                    OnPropertyChanged(nameof(ShowNoResults));
            }
        }

        public SearchResultItemViewModel? SelectedResult
        {
            get => _selectedResult;
            set => SetProperty(ref _selectedResult, value);
        }

        public bool ShowNoResults => !IsLoading && SearchResults.Count == 0 && !string.IsNullOrWhiteSpace(SearchText);

        public ICommand OpenSelectedItemCommand { get; }
        public ICommand OpenItemCommand { get; }

        public GlobalSearchViewModel(ILinkService linkService, ILinkOpenerService linkOpenerService, IToolService toolService, IBrowserTabService browserTabService)
        {
            _linkService = linkService;
            _linkOpenerService = linkOpenerService;
            _toolService = toolService;
            _browserTabService = browserTabService;

            SearchResults = new ObservableCollection<SearchResultItemViewModel>();
            OpenSelectedItemCommand = new AsyncRelayCommand(OpenSelectedItemAsync, () => SelectedResult != null);
            OpenItemCommand = new RelayCommand<SearchResultItemViewModel>(async item => await OpenItemAsync(item));
            SearchResults.CollectionChanged += (s, e) =>
            {
                OnPropertyChanged(nameof(ShowNoResults));
                OnPropertyChanged(nameof(SearchResults));
            };
        }

        public SearchResultItemViewModel? GetFirstActionableResult()
        {
            return SearchResults.FirstOrDefault(item => item.IsActionable);
        }

        internal void SelectItem(SearchResultItemViewModel? item)
        {
            if (SelectedResult != null) SelectedResult.IsKeyboardSelected = false;
            SelectedResult = item;
            if (SelectedResult != null) SelectedResult.IsKeyboardSelected = true;
        }

        private async Task PerformSearchAsync(string searchTerm, CancellationToken token = default)
        {
            if (string.IsNullOrWhiteSpace(searchTerm))
            {
                SearchResults.Clear();
                SelectItem(null);
                IsLoading = false;
                OnPropertyChanged(nameof(ShowNoResults));
                OnPropertyChanged(nameof(SearchResults));
                return;
            }

            IsLoading = true;
            SearchResults.Clear();
            SelectItem(null);

            try
            {
                var term = searchTerm.Trim();
                var isSingleWord = !term.Contains(' ') && term.Length >= 2;

                // Start slow sources immediately so they run in parallel with the fast link phases.
                var browserTabsTask = _browserTabService.SearchBrowserTabsAsync(term);
                var toolsTask = _toolService.SearchToolsAsync(term);

                var shownIds = new HashSet<int>();
                bool linksHeaderAdded = false;

                // Phase 1: name/description/notes match — fastest DB query, show immediately.
                var nameLinks = await _linkService.SearchByNameAsync(term);
                if (token.IsCancellationRequested) return;

                var phase1 = SortLinks(nameLinks, term)
                    .Select(l => EnrichSpreadsheetResult(SearchResultItemViewModel.FromLink(l), l, term))
                    .ToList();

                if (phase1.Count > 0)
                {
                    SearchResults.Add(SearchResultItemViewModel.CreateSection("Links"));
                    linksHeaderAdded = true;
                    foreach (var item in phase1)
                    {
                        SearchResults.Add(item);
                        if (item.Link != null) shownIds.Add(item.Link.Id);
                    }
                    if (SelectedResult == null) SelectItem(GetFirstActionableResult());
                }

                // Phase 2: URL match — append anything not already shown from Phase 1.
                var urlLinks = await _linkService.SearchByUrlAsync(term, shownIds);
                if (token.IsCancellationRequested) return;

                var phase2 = SortLinks(urlLinks, term)
                    .Select(l => EnrichSpreadsheetResult(SearchResultItemViewModel.FromLink(l), l, term))
                    .ToList();

                if (phase2.Count > 0)
                {
                    if (!linksHeaderAdded)
                    {
                        SearchResults.Add(SearchResultItemViewModel.CreateSection("Links"));
                        linksHeaderAdded = true;
                    }
                    foreach (var item in phase2)
                    {
                        SearchResults.Add(item);
                        if (item.Link != null) shownIds.Add(item.Link.Id);
                    }
                    if (SelectedResult == null) SelectItem(GetFirstActionableResult());
                }

                // Phase 3: fuzzy match — load all links, append those not yet shown.
                if (isSingleWord)
                {
                    var allLinks = await _linkService.GetAllLinksFlatAsync();
                    if (token.IsCancellationRequested) return;

                    var phase3 = allLinks
                        .Where(l => !shownIds.Contains(l.Id) && FuzzyScore(l.Name, term) > 0)
                        .OrderByDescending(l => FuzzyScore(l.Name, term))
                        .ThenByDescending(l => l.AccessCount)
                        .Select(l => EnrichSpreadsheetResult(SearchResultItemViewModel.FromLink(l, isFuzzyMatch: true), l, term))
                        .ToList();

                    if (phase3.Count > 0)
                    {
                        if (!linksHeaderAdded)
                        {
                            SearchResults.Add(SearchResultItemViewModel.CreateSection("Links"));
                            linksHeaderAdded = true;
                        }
                        foreach (var item in phase3)
                            SearchResults.Add(item);
                        if (SelectedResult == null) SelectItem(GetFirstActionableResult());
                    }
                }

                // Tools (usually already done).
                if (token.IsCancellationRequested) return;
                var toolResults = (await toolsTask).Select(SearchResultItemViewModel.FromTool).ToList();
                AppendSection("Tools", toolResults);

                // Browser tabs (may still be running — wait for it last).
                if (token.IsCancellationRequested) return;
                var browserTabResults = (await browserTabsTask).Select(SearchResultItemViewModel.FromBrowserTab).ToList();
                AppendSection("Browser Tabs", browserTabResults);
            }
            catch (Exception ex)
            {
            }
            finally
            {
                if (!token.IsCancellationRequested)
                {
                    IsLoading = false;
                    OnPropertyChanged(nameof(ShowNoResults));
                    OnPropertyChanged(nameof(SearchResults));
                }
            }
        }

        private static IEnumerable<Link> SortLinks(IEnumerable<Link> links, string term) =>
            links.OrderByDescending(l => l.Name.StartsWith(term, StringComparison.OrdinalIgnoreCase) ? 2
                                       : l.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ? 1
                                       : 0)
                 .ThenByDescending(l => FuzzyScore(l.Name, term))
                 .ThenByDescending(l => l.AccessCount);

        /// <summary>
        /// For spreadsheet hits, attach the first matching cell so the subtitle shows a snippet
        /// and opening navigates to that cell.
        /// </summary>
        private static SearchResultItemViewModel EnrichSpreadsheetResult(
            SearchResultItemViewModel item, Link link, string term)
        {
            if (link.Type != LinkType.Spreadsheet)
                return item;

            var config = SpreadsheetConfig.FromJson(link.SpreadsheetConfigJson);
            var match = config?.FindFirstMatch(term);
            if (match == null)
                return item;

            item.SpreadsheetMatch = match;
            item.SearchQuery = term;
            return item;
        }

        /// <summary>
        /// Subsequence fuzzy score. Returns the number of matched characters if every
        /// character in <paramref name="term"/> appears in order inside
        /// <paramref name="candidate"/>; returns 0 when there is no fuzzy match.
        /// Higher score = tighter / earlier match.
        /// </summary>
        internal static int FuzzyScore(string candidate, string term)
        {
            if (string.IsNullOrEmpty(term)) return 0;
            var c = candidate.AsSpan();
            var t = term.AsSpan();
            int ti = 0, score = 0, lastMatchPos = -1;
            for (int ci = 0; ci < c.Length && ti < t.Length; ci++)
            {
                if (char.ToLowerInvariant(c[ci]) == char.ToLowerInvariant(t[ti]))
                {
                    // Bonus for consecutive or adjacent matches
                    score += (lastMatchPos == ci - 1) ? 2 : 1;
                    lastMatchPos = ci;
                    ti++;
                }
            }
            return ti == t.Length ? score : 0;
        }

        private void AppendSection(string title, IReadOnlyCollection<SearchResultItemViewModel> items)
        {
            if (items.Count == 0)
            {
                return;
            }

            SearchResults.Add(SearchResultItemViewModel.CreateSection(title));
            foreach (var item in items)
            {
                SearchResults.Add(item);
            }
        }

        private async Task OpenSelectedItemAsync()
        {
            if (SelectedResult == null)
            {
                return;
            }

            await OpenItemAsync(SelectedResult);
        }

        private async Task OpenItemAsync(SearchResultItemViewModel? item)
        {
            if (item == null || !item.IsActionable)
            {
                return;
            }

            try
            {
                await item.ExecuteAsync(_linkOpenerService, _toolService, _browserTabService);
            }
            catch (Exception ex)
            {
            }
        }
    }

    /// <summary>
    /// ViewModel for individual search result items.
    /// Supports links, built-in tools, and non-actionable section headers.
    /// </summary>
    public class SearchResultItemViewModel : ViewModelBase
    {
        public Link? Link { get; }
        public ToolDefinition? Tool { get; }
        public BrowserTabInfo? BrowserTab { get; }
        public string SectionTitle { get; }

        public bool IsSectionHeader => !string.IsNullOrWhiteSpace(SectionTitle);
        public bool IsActionable => Link != null || Tool != null || BrowserTab != null;
        public bool IsTool => Tool != null;
        public bool IsBrowserTab => BrowserTab != null;

        public string Name => IsSectionHeader
            ? SectionTitle
            : Tool?.Name ?? BrowserTab?.Title ?? ParseName(Link?.Name ?? "Unnamed");

        public string Description => IsSectionHeader
            ? string.Empty
            : SpreadsheetMatch?.FormatSubtitle()
              ?? Tool?.Description
              ?? (BrowserTab != null ? ExtractDomain(BrowserTab.Url, BrowserTab.BrowserName) : Link?.Description)
              ?? string.Empty;

        public string Url => IsSectionHeader
            ? string.Empty
            : Tool != null ? $"Built-in {Tool.Category} tool" : (BrowserTab?.Url is { Length: > 0 } u ? u : BrowserTab?.Title) ?? Link?.Url ?? string.Empty;

        public string IconText => IsSectionHeader
            ? string.Empty
            : Tool?.IconText ?? GetIconForLinkType(Link?.Type ?? LinkType.WebUrl);

        public string TypeIcon => IconText;

        public string TypeDisplayName => IsSectionHeader
            ? string.Empty
            : Tool != null ? Tool.Category : BrowserTab != null ? "Browser Tab" : GetDisplayNameForLinkType(Link?.Type ?? LinkType.WebUrl);

        public bool IsFuzzyMatch { get; }

        /// <summary>First matching spreadsheet cell when this result came from cell content search.</summary>
        public SpreadsheetCellMatch? SpreadsheetMatch { get; set; }

        /// <summary>Search term used to produce this result (for open-at-cell fallback).</summary>
        public string? SearchQuery { get; set; }

        private bool _isKeyboardSelected;
        public bool IsKeyboardSelected
        {
            get => _isKeyboardSelected;
            set => SetProperty(ref _isKeyboardSelected, value);
        }

        private SearchResultItemViewModel(Link? link = null, ToolDefinition? tool = null, BrowserTabInfo? browserTab = null, string sectionTitle = "", bool isFuzzyMatch = false)
        {
            Link = link;
            Tool = tool;
            BrowserTab = browserTab;
            SectionTitle = sectionTitle;
            IsFuzzyMatch = isFuzzyMatch;
        }

        public static SearchResultItemViewModel FromLink(Link link, bool isFuzzyMatch = false) => new(link: link, isFuzzyMatch: isFuzzyMatch);
        public static SearchResultItemViewModel FromTool(ToolDefinition tool) => new(tool: tool);
        public static SearchResultItemViewModel FromBrowserTab(BrowserTabInfo browserTab) => new(browserTab: browserTab);
        public static SearchResultItemViewModel CreateSection(string title) => new(sectionTitle: title);

        public bool MatchesSearch(string searchTerm)
        {
            if (IsSectionHeader)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(searchTerm))
            {
                return true;
            }

            var term = searchTerm.Trim();

            if (Tool != null)
            {
                return Tool.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                       Tool.Description.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                       Tool.Category.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                       Tool.Keywords.Any(keyword => keyword.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                       GlobalSearchViewModel.FuzzyScore(Tool.Name, term) > 0;
            }

            // Substring match first, then fuzzy subsequence fallback
            return Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                   Description.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                   Url.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                   TypeDisplayName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                   GlobalSearchViewModel.FuzzyScore(Name, term) > 0;
        }

        public async Task ExecuteAsync(ILinkOpenerService linkOpenerService, IToolService toolService, IBrowserTabService? browserTabService = null)
        {
            if (Link != null)
            {
                // If the link is a web URL, check if it's already open in a browser tab
                if (Link.Type == LinkType.WebUrl && browserTabService != null && !string.IsNullOrWhiteSpace(Link.Url))
                {
                    var openTabs = await browserTabService.GetOpenBrowserTabsAsync();
                    
                    // Try exact URL match first
                    var normalizedUrl = Link.Url.TrimEnd('/');
                    var matchingTab = openTabs.FirstOrDefault(t =>
                        !string.IsNullOrWhiteSpace(t.Url) &&
                        (string.Equals(t.Url.TrimEnd('/'), normalizedUrl, StringComparison.OrdinalIgnoreCase) ||
                         t.Url.TrimEnd('/').EndsWith(normalizedUrl, StringComparison.OrdinalIgnoreCase) ||
                         normalizedUrl.EndsWith(t.Url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)));

                    // Fallback: try matching by link name against tab title
                    if (matchingTab == null && !string.IsNullOrWhiteSpace(Link.Name))
                    {
                        var linkName = Link.Name.Trim();
                        matchingTab = openTabs.FirstOrDefault(t =>
                            !string.IsNullOrWhiteSpace(t.Title) &&
                            (t.Title.Contains(linkName, StringComparison.OrdinalIgnoreCase) ||
                             linkName.Contains(t.Title, StringComparison.OrdinalIgnoreCase)));
                    }

                    if (matchingTab != null)
                    {
                        await browserTabService.ActivateBrowserTabAsync(matchingTab);
                        return;
                    }
                }

                if (Link.Type == LinkType.Spreadsheet &&
                    (SpreadsheetMatch != null || !string.IsNullOrWhiteSpace(SearchQuery)))
                {
                    await linkOpenerService.OpenAsync(
                        Link,
                        SpreadsheetMatch?.ToOpenContext(),
                        SearchQuery);
                    return;
                }

                await linkOpenerService.OpenAsync(Link);
            }
            else if (Tool != null)
            {
                await toolService.ExecuteToolAsync(Tool.Id);
            }
            else if (BrowserTab != null && browserTabService != null)
            {
                await browserTabService.ActivateBrowserTabAsync(BrowserTab);
            }
        }

        private static string ExtractDomain(string? url, string fallback)
        {
            if (!string.IsNullOrEmpty(url) && Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                var host = uri.Host;
                if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
                    host = host[4..];
                return host;
            }
            return fallback;
        }

        private static string ParseName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "Unnamed";
            }

            if (name.TrimStart().StartsWith("{") && name.Contains("\"title\""))
            {
                try
                {
                    var titleIndex = name.IndexOf("\"title\"", StringComparison.Ordinal);
                    if (titleIndex >= 0)
                    {
                        var colonIndex = name.IndexOf(":", titleIndex, StringComparison.Ordinal);
                        if (colonIndex >= 0)
                        {
                            var startQuote = name.IndexOf("\"", colonIndex, StringComparison.Ordinal);
                            if (startQuote >= 0)
                            {
                                var endQuote = name.IndexOf("\"", startQuote + 1, StringComparison.Ordinal);
                                if (endQuote >= 0)
                                {
                                    return name.Substring(startQuote + 1, endQuote - startQuote - 1);
                                }
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            return name;
        }

        private static string GetIconForLinkType(LinkType type) => type switch
        {
            LinkType.WebUrl => "🌐",
            LinkType.FilePath => "📄",
            LinkType.Folder => "📁",
            LinkType.FolderPath => "📂",
            LinkType.Application => "⚙️",
            LinkType.WindowsStoreApp => "📱",
            LinkType.SystemLocation => "🖥️",
            LinkType.Notes => "📝",
            LinkType.Terminal => "💻",
            LinkType.ToDo => "☑️",
            LinkType.StickyNote => "📌",
            LinkType.EventAutomation => "⚡",
            LinkType.Slideshow => "🖼️",
            LinkType.WebView => "🪟",
            LinkType.WebService => "🌍",
            LinkType.Terminals => "🖥️",
            LinkType.Server => "🗄️",
            LinkType.Whiteboard => "🎨",
            LinkType.Spreadsheet => "📊",
            _ => "🔗"
        };

        private static string GetDisplayNameForLinkType(LinkType type) => type switch
        {
            LinkType.WebUrl => "Web",
            LinkType.FilePath => "File",
            LinkType.Folder => "Folder",
            LinkType.FolderPath => "Path",
            LinkType.Application => "App",
            LinkType.WindowsStoreApp => "Store",
            LinkType.SystemLocation => "System",
            LinkType.Notes => "Note",
            LinkType.Terminal => "Terminal",
            LinkType.ToDo => "ToDo",
            LinkType.StickyNote => "Sticky",
            LinkType.EventAutomation => "Automation",
            LinkType.Slideshow => "Slideshow",
            LinkType.WebView => "WebView",
            LinkType.WebService => "WebService",
            LinkType.Terminals => "Terminals",
            LinkType.Server => "Server",
            LinkType.Whiteboard => "Whiteboard",
            LinkType.Spreadsheet => "Spreadsheet",
            _ => "Link"
        };
    }
}