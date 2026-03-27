using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;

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

        private string _searchText = string.Empty;
        private bool _isLoading;
        private SearchResultItemViewModel? _selectedResult;

        public ObservableCollection<SearchResultItemViewModel> SearchResults { get; }

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetProperty(ref _searchText, value))
                {
                    _ = PerformSearchAsync(value);
                }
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

        public GlobalSearchViewModel(ILinkService linkService, ILinkOpenerService linkOpenerService, IToolService toolService)
        {
            _linkService = linkService;
            _linkOpenerService = linkOpenerService;
            _toolService = toolService;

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

        private async Task PerformSearchAsync(string searchTerm)
        {
            IsLoading = true;

            try
            {
                SearchResults.Clear();
                SelectedResult = null;

                if (string.IsNullOrWhiteSpace(searchTerm))
                {
                    return;
                }

                var linkSearchTask = _linkService.SearchLinksAsync(searchTerm);
                var toolSearchTask = _toolService.SearchToolsAsync(searchTerm);

                await Task.WhenAll(linkSearchTask, toolSearchTask);

                var linkResults = (await linkSearchTask).Select(SearchResultItemViewModel.FromLink).ToList();
                var toolResults = (await toolSearchTask).Select(SearchResultItemViewModel.FromTool).ToList();

                AppendSection("Links", linkResults);
                AppendSection("Tools", toolResults);

                SelectedResult = GetFirstActionableResult();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Search error: {ex.Message}");
            }
            finally
            {
                IsLoading = false;
                OnPropertyChanged(nameof(ShowNoResults));
                OnPropertyChanged(nameof(SearchResults));
            }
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
                await item.ExecuteAsync(_linkOpenerService, _toolService);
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
        public string SectionTitle { get; }

        public bool IsSectionHeader => !string.IsNullOrWhiteSpace(SectionTitle);
        public bool IsActionable => Link != null || Tool != null;
        public bool IsTool => Tool != null;

        public string Name => IsSectionHeader
            ? SectionTitle
            : Tool?.Name ?? ParseName(Link?.Name ?? "Unnamed");

        public string Description => IsSectionHeader
            ? string.Empty
            : Tool?.Description ?? Link?.Description ?? string.Empty;

        public string Url => IsSectionHeader
            ? string.Empty
            : Tool != null ? $"Built-in {Tool.Category} tool" : Link?.Url ?? string.Empty;

        public string IconText => IsSectionHeader
            ? string.Empty
            : Tool?.IconText ?? GetIconForLinkType(Link?.Type ?? LinkType.WebUrl);

        public string TypeIcon => IconText;

        public string TypeDisplayName => IsSectionHeader
            ? string.Empty
            : Tool != null ? Tool.Category : GetDisplayNameForLinkType(Link?.Type ?? LinkType.WebUrl);

        private SearchResultItemViewModel(Link? link = null, ToolDefinition? tool = null, string sectionTitle = "")
        {
            Link = link;
            Tool = tool;
            SectionTitle = sectionTitle;
        }

        public static SearchResultItemViewModel FromLink(Link link) => new(link: link);
        public static SearchResultItemViewModel FromTool(ToolDefinition tool) => new(tool: tool);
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
                       Tool.Keywords.Any(keyword => keyword.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            return Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                   Description.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                   Url.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                   TypeDisplayName.Contains(term, StringComparison.OrdinalIgnoreCase);
        }

        public async Task ExecuteAsync(ILinkOpenerService linkOpenerService, IToolService toolService)
        {
            if (Link != null)
            {
                await linkOpenerService.OpenAsync(Link);
            }
            else if (Tool != null)
            {
                await toolService.ExecuteToolAsync(Tool.Id);
            }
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