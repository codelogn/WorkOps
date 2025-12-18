using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;
using WinWork.UI.ViewModels;

namespace WinWork.UI.ViewModels
{
    /// <summary>
    /// ViewModel for the global search overlay window
    /// </summary>
    public class GlobalSearchViewModel : ViewModelBase
    {
        private readonly WinWork.Core.Interfaces.ILinkService _linkService;
        private readonly ILinkOpenerService _linkOpenerService;

        // Private fields
        private string _searchText = string.Empty;
        private bool _isLoading = false;
        private SearchResultItemViewModel? _selectedResult;

        // Public properties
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

        // Commands
        public ICommand OpenSelectedItemCommand { get; }
        public ICommand OpenItemCommand { get; }

        public GlobalSearchViewModel(WinWork.Core.Interfaces.ILinkService linkService, ILinkOpenerService linkOpenerService)
        {
            _linkService = linkService;
            _linkOpenerService = linkOpenerService;

            SearchResults = new ObservableCollection<SearchResultItemViewModel>();

            // Initialize commands
            OpenSelectedItemCommand = new AsyncRelayCommand(OpenSelectedItemAsync, () => SelectedResult != null);
            OpenItemCommand = new RelayCommand<SearchResultItemViewModel>(async item => await OpenItemAsync(item));

            // Subscribe to collection changes to update ShowNoResults
            SearchResults.CollectionChanged += (s, e) => OnPropertyChanged(nameof(ShowNoResults));
        }

        private async Task PerformSearchAsync(string searchTerm)
        {
            IsLoading = true;
            
            try
            {
                SearchResults.Clear();
                
                if (string.IsNullOrWhiteSpace(searchTerm))
                {
                    return;
                }

                // Perform search using existing service
                var searchResults = await _linkService.SearchLinksAsync(searchTerm);
                
                // Convert to ViewModels and add to collection
                foreach (var link in searchResults)
                {
                    var viewModel = new SearchResultItemViewModel(link);
                    SearchResults.Add(viewModel);
                }

                // Auto-select first result if available
                if (SearchResults.Count > 0)
                {
                    SelectedResult = SearchResults.First();
                }
            }
            catch (Exception ex)
            {
                // Log error but don't show UI error in global search
                System.Diagnostics.Debug.WriteLine($"Search error: {ex.Message}");
            }
            finally
            {
                IsLoading = false;
                OnPropertyChanged(nameof(ShowNoResults));
            }
        }

        private async Task OpenSelectedItemAsync()
        {
            if (SelectedResult?.Link != null)
            {
                try
                {
                    await _linkOpenerService.OpenAsync(SelectedResult.Link);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error opening item: {ex.Message}");
                }
            }
        }

        private async Task OpenItemAsync(SearchResultItemViewModel? item)
        {
            if (item?.Link != null)
            {
                try
                {
                    await _linkOpenerService.OpenAsync(item.Link);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error opening item: {ex.Message}");
                }
            }
        }
    }

    /// <summary>
    /// ViewModel for individual search result items
    /// </summary>
    public class SearchResultItemViewModel : ViewModelBase
    {
        public Link Link { get; }

        public string Name => ParseName(Link.Name ?? "Unnamed");
        public string Description => Link.Description ?? string.Empty;
        public string Url => Link.Url ?? string.Empty;
        
        public string IconText => GetIconForLinkType(Link.Type);
        public string TypeDisplayName => GetDisplayNameForLinkType(Link.Type);

        public SearchResultItemViewModel(Link link)
        {
            Link = link;
        }

        private static string ParseName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "Unnamed";

            // Check if name is JSON (starts with { and contains "title")
            if (name.TrimStart().StartsWith("{") && name.Contains("\"title\""))
            {
                try
                {
                    // Simple JSON parsing to extract title value
                    var titleIndex = name.IndexOf("\"title\"");
                    if (titleIndex >= 0)
                    {
                        var colonIndex = name.IndexOf(":", titleIndex);
                        if (colonIndex >= 0)
                        {
                            var startQuote = name.IndexOf("\"", colonIndex);
                            if (startQuote >= 0)
                            {
                                var endQuote = name.IndexOf("\"", startQuote + 1);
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
                    // If parsing fails, return the original name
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
            _ => "Link"
        };
    }
}