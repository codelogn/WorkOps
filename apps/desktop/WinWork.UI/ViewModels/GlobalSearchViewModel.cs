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
                System.Diagnostics.Debug.WriteLine($"Search debounce error: {ex.Message}");
            }
        }

        public bool IsLoading
        {
            get => _isLoading;
            set => SetProperty(ref _isLoading, value);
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

        private async Task PerformSearchAsync(string searchTerm, CancellationToken token = default)
        {
            if (string.IsNullOrWhiteSpace(searchTerm))
            {
                SearchResults.Clear();
                SelectedResult = null;
                IsLoading = false;
                OnPropertyChanged(nameof(ShowNoResults));
                OnPropertyChanged(nameof(SearchResults));
                return;
            }

            IsLoading = true;

            try
            {
                var term = searchTerm.Trim();
                var linkSearchTask = _linkService.SearchLinksAsync(term);
                var toolSearchTask = _toolService.SearchToolsAsync(term);
                var browserTabsTask = _browserTabService.SearchBrowserTabsAsync(term);

                await Task.WhenAll(linkSearchTask, toolSearchTask, browserTabsTask);

                if (token.IsCancellationRequested)
                    return;

                var substringLinks = (await linkSearchTask).ToList();

                // Fuzzy pass: if term is a short single word, also search all links for
                // subsequence matches (e.g. "ghub" matches "GitHub") and merge.
                var isSingleWord = !term.Contains(' ');
                if (isSingleWord && term.Length >= 2)
                {
                    var allLinks = await _linkService.GetAllLinksAsync();
                    if (!token.IsCancellationRequested)
                    {
                        var existingIds = substringLinks.Select(l => l.Id).ToHashSet();
                        var fuzzyExtras = allLinks
                            .Where(l => !existingIds.Contains(l.Id) && FuzzyScore(l.Name, term) > 0)
                            .OrderByDescending(l => FuzzyScore(l.Name, term))
                            .ThenByDescending(l => l.AccessCount);
                        substringLinks.AddRange(fuzzyExtras);
                    }
                }

                // Sort combined link results: exact-name-start first, then substring, then fuzzy score.
                var sortedLinks = substringLinks
                    .OrderByDescending(l => l.Name.StartsWith(term, StringComparison.OrdinalIgnoreCase) ? 2
                                         : l.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ? 1
                                         : 0)
                    .ThenByDescending(l => FuzzyScore(l.Name, term))
                    .ThenByDescending(l => l.AccessCount)
                    .Select(SearchResultItemViewModel.FromLink)
                    .ToList();

                var toolResults = (await toolSearchTask).Select(SearchResultItemViewModel.FromTool).ToList();
                var browserTabResults = (await browserTabsTask).Select(SearchResultItemViewModel.FromBrowserTab).ToList();

                SearchResults.Clear();
                SelectedResult = null;

                AppendSection("Links", sortedLinks);
                AppendSection("Tools", toolResults);
                AppendSection("Browser Tabs", browserTabResults);

                SelectedResult = GetFirstActionableResult();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Search error: {ex.Message}");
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
                System.Diagnostics.Debug.WriteLine($"Error opening item: {ex.Message}");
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
            : Tool?.Description ?? (BrowserTab != null ? ExtractDomain(BrowserTab.Url, BrowserTab.BrowserName) : Link?.Description) ?? string.Empty;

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

        private SearchResultItemViewModel(Link? link = null, ToolDefinition? tool = null, BrowserTabInfo? browserTab = null, string sectionTitle = "")
        {
            Link = link;
            Tool = tool;
            BrowserTab = browserTab;
            SectionTitle = sectionTitle;
        }

        public static SearchResultItemViewModel FromLink(Link link) => new(link: link);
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
            LinkType.Time => "⏰",
            LinkType.ToDo => "☑️",
            LinkType.StickyNote => "📌",
            LinkType.EventAutomation => "⚡",
            LinkType.Slideshow => "🖼️",
            LinkType.WebView => "🪟",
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
            LinkType.Time => "Time",
            LinkType.ToDo => "ToDo",
            LinkType.StickyNote => "Sticky",
            LinkType.EventAutomation => "Automation",
            LinkType.Slideshow => "Slideshow",
            LinkType.WebView => "WebView",
            _ => "Link"
        };
    }
}