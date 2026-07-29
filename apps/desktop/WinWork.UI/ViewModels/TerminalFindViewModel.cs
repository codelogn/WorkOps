using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using WinWork.Core.Utils;
using WinWork.UI.Controls;

namespace WinWork.UI.ViewModels;

/// <summary>One searchable terminal, named so cross-tab results can say where they came from.</summary>
public sealed class TerminalSearchTarget
{
    public TerminalSearchTarget(string title, TerminalControl terminal, Action activate)
    {
        Title = title;
        Terminal = terminal;
        Activate = activate;
    }

    public string Title { get; }
    public TerminalControl Terminal { get; }

    /// <summary>Brings this terminal's tab to the front.</summary>
    public Action Activate { get; }
}

/// <summary>A hit, plus the terminal it belongs to.</summary>
public readonly record struct TerminalSearchHit(TerminalSearchTarget Target, TerminalMatch Match);

/// <summary>
/// Drives the terminal find bar.
///
/// Follows the same contract as the spreadsheet's find (lazy match computation, an "N of M"
/// status, wrap-around navigation) so the two feel like the same feature, and adds the
/// case / whole-word / regex toggles and cross-tab search that terminal output calls for.
/// </summary>
public class TerminalFindViewModel : ViewModelBase
{
    private static readonly TimeSpan SearchDebounce = TimeSpan.FromMilliseconds(200);

    private readonly Func<IReadOnlyList<TerminalSearchTarget>> _targetProvider;
    private readonly DispatcherTimer _debounce;

    private List<TerminalSearchHit> _hits = new();
    private int _hitIndex = -1;
    private bool _matchesAreStale = true;

    private bool _isOpen;
    private string _findText = string.Empty;
    private string _findStatus = string.Empty;
    private bool _matchCase;
    private bool _wholeWord;
    private bool _useRegex;
    private bool _searchAllTabs;
    private bool _patternIsInvalid;

    public TerminalFindViewModel(Func<IReadOnlyList<TerminalSearchTarget>> targetProvider)
    {
        _targetProvider = targetProvider;

        _debounce = new DispatcherTimer { Interval = SearchDebounce };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            Refresh();
        };

        FindNextCommand = new RelayCommand(FindNext, () => !string.IsNullOrEmpty(FindText));
        FindPreviousCommand = new RelayCommand(FindPrevious, () => !string.IsNullOrEmpty(FindText));
        CloseCommand = new RelayCommand(Close);
        CopyMatchesCommand = new RelayCommand(CopyMatches, () => _hits.Count > 0);
    }

    /// <summary>Raised when the bar wants keyboard focus in its text box.</summary>
    public event EventHandler? FocusRequested;

    public ICommand FindNextCommand { get; }
    public ICommand FindPreviousCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand CopyMatchesCommand { get; }

    public bool IsOpen
    {
        get => _isOpen;
        private set => SetProperty(ref _isOpen, value);
    }

    public string FindText
    {
        get => _findText;
        set
        {
            if (!SetProperty(ref _findText, value)) return;

            // Invalidate eagerly, recompute lazily — typing a long pattern must not re-scan
            // the whole scrollback on every keystroke.
            Invalidate();
            _debounce.Stop();
            if (!string.IsNullOrEmpty(value))
                _debounce.Start();
            else
                Refresh();
        }
    }

    public string FindStatus
    {
        get => _findStatus;
        private set => SetProperty(ref _findStatus, value);
    }

    /// <summary>True when a regex pattern will not compile, so the box can flag it.</summary>
    public bool PatternIsInvalid
    {
        get => _patternIsInvalid;
        private set => SetProperty(ref _patternIsInvalid, value);
    }

    public bool MatchCase
    {
        get => _matchCase;
        set { if (SetProperty(ref _matchCase, value)) OptionChanged(); }
    }

    public bool WholeWord
    {
        get => _wholeWord;
        set { if (SetProperty(ref _wholeWord, value)) OptionChanged(); }
    }

    public bool UseRegex
    {
        get => _useRegex;
        set { if (SetProperty(ref _useRegex, value)) OptionChanged(); }
    }

    public bool SearchAllTabs
    {
        get => _searchAllTabs;
        set { if (SetProperty(ref _searchAllTabs, value)) OptionChanged(); }
    }

    /// <summary>
    /// Changing an option changes what counts as a match, so the cached results have to be
    /// thrown away — refreshing alone would re-present the previous run's hits.
    /// </summary>
    private void OptionChanged()
    {
        _hitIndex = -1;
        Invalidate();
        Refresh();
    }

    private TerminalSearchOptions Options => new(MatchCase, WholeWord, UseRegex);

    // ── Open / close ───────────────────────────────────────────────────────

    public void Open()
    {
        IsOpen = true;
        Invalidate();
        Refresh();
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    public void Close()
    {
        IsOpen = false;
        _debounce.Stop();
        _hits.Clear();
        _hitIndex = -1;
        FindStatus = string.Empty;
        ClearHighlights();
    }

    /// <summary>Marks results stale — call when terminal output changes underneath the search.</summary>
    public void Invalidate() => _matchesAreStale = true;

    // ── Searching ──────────────────────────────────────────────────────────

    private void Refresh()
    {
        if (!IsOpen) return;

        EnsureMatches();

        if (_hits.Count == 0)
        {
            _hitIndex = -1;
            FindStatus = string.IsNullOrEmpty(FindText) ? string.Empty : TerminalSearch.FormatStatus(-1, 0);
            ApplyHighlights();
            return;
        }

        if (_hitIndex < 0 || _hitIndex >= _hits.Count)
        {
            // Prefer a hit near what the user is already looking at.
            var targets = _targetProvider();
            int viewRow = targets.Count > 0 ? targets[0].Terminal.ViewTop : 0;
            _hitIndex = TerminalSearch.FirstIndexAtOrAfter(_hits.Select(h => h.Match).ToList(), viewRow);
        }

        UpdateStatus();
        ApplyHighlights();
        RevealCurrent();
    }

    private void EnsureMatches()
    {
        if (!_matchesAreStale) return;
        _matchesAreStale = false;

        _hits = new List<TerminalSearchHit>();
        PatternIsInvalid = false;

        if (string.IsNullOrEmpty(FindText))
            return;

        var options = Options;
        if (!TerminalSearch.IsValidPattern(FindText, options))
        {
            PatternIsInvalid = true;
            return;
        }

        var targets = _targetProvider();
        var scope = SearchAllTabs ? targets : targets.Take(1).ToList();

        foreach (var target in scope)
        {
            var terminal = target.Terminal;
            var lines = terminal.GetScrollbackLines();
            var matches = TerminalSearch.FindAll(
                lines, FindText, options, terminal.TerminalWidth, terminal.CorpusFirstRow);

            foreach (var match in matches)
                _hits.Add(new TerminalSearchHit(target, match));
        }
    }

    private void UpdateStatus() => FindStatus = TerminalSearch.FormatStatus(_hitIndex, _hits.Count);

    private void FindNext()
    {
        EnsureMatches();
        if (_hits.Count == 0) { _hitIndex = -1; FindStatus = TerminalSearch.FormatStatus(-1, 0); ApplyHighlights(); return; }

        _hitIndex = TerminalSearch.NextIndex(_hitIndex, _hits.Count);
        UpdateStatus();
        ApplyHighlights();
        RevealCurrent();
    }

    private void FindPrevious()
    {
        EnsureMatches();
        if (_hits.Count == 0) { _hitIndex = -1; FindStatus = TerminalSearch.FormatStatus(-1, 0); ApplyHighlights(); return; }

        _hitIndex = TerminalSearch.PreviousIndex(_hitIndex, _hits.Count);
        UpdateStatus();
        ApplyHighlights();
        RevealCurrent();
    }

    private void RevealCurrent()
    {
        if (_hitIndex < 0 || _hitIndex >= _hits.Count) return;

        var hit = _hits[_hitIndex];
        hit.Target.Activate();
        hit.Target.Terminal.ScrollRowIntoView(hit.Match.Row);
    }

    // ── Highlighting ───────────────────────────────────────────────────────

    private void ApplyHighlights()
    {
        var byTerminal = new Dictionary<TerminalControl, List<TerminalMatchSegment>>();

        foreach (var hit in _hits)
        {
            if (!byTerminal.TryGetValue(hit.Target.Terminal, out var list))
                byTerminal[hit.Target.Terminal] = list = new List<TerminalMatchSegment>();

            list.AddRange(TerminalSearch.ToSegments(hit.Match, hit.Target.Terminal.TerminalWidth));
        }

        TerminalControl? currentTerminal = null;
        TerminalMatchSegment? currentSegment = null;
        if (_hitIndex >= 0 && _hitIndex < _hits.Count)
        {
            var hit = _hits[_hitIndex];
            currentTerminal = hit.Target.Terminal;
            currentSegment = TerminalSearch.ToSegments(hit.Match, currentTerminal.TerminalWidth).FirstOrDefault();
        }

        foreach (var target in _targetProvider())
        {
            byTerminal.TryGetValue(target.Terminal, out var segments);
            target.Terminal.SetHighlights(
                segments,
                ReferenceEquals(target.Terminal, currentTerminal) ? currentSegment : null);
        }
    }

    private void ClearHighlights()
    {
        foreach (var target in _targetProvider())
            target.Terminal.SetHighlights(null, null);
    }

    // ── Copy matches ───────────────────────────────────────────────────────

    private void CopyMatches()
    {
        EnsureMatches();
        if (_hits.Count == 0) return;

        var text = BuildMatchesText();
        if (string.IsNullOrEmpty(text)) return;

        try
        {
            System.Windows.Clipboard.SetText(text);
            FindStatus = $"Copied {_hits.Count} match{(_hits.Count == 1 ? "" : "es")}";
        }
        catch (Exception ex)
        {
            WinWork.UI.Utils.FileLogger.Log($"Terminal copy matches failed: {ex.Message}");
        }
    }

    private string BuildMatchesText()
    {
        var builder = new System.Text.StringBuilder();
        bool label = SearchAllTabs && _hits.Select(h => h.Target).Distinct().Count() > 1;

        foreach (var group in _hits.GroupBy(h => h.Target))
        {
            var terminal = group.Key.Terminal;
            var lines = TerminalSearch.MatchingLines(
                terminal.GetScrollbackLines(),
                group.Select(h => h.Match).ToList(),
                terminal.TerminalWidth);

            if (lines.Count == 0) continue;

            if (label)
            {
                if (builder.Length > 0) builder.AppendLine();
                builder.AppendLine($"── {group.Key.Title} ──");
            }

            foreach (var line in lines)
                builder.AppendLine(line);
        }

        return builder.ToString().TrimEnd();
    }
}
