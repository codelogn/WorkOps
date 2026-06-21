using System.Collections.ObjectModel;
using System.Windows.Input;
using WinWork.Core.AI;
using WinWork.Core.AI.Providers;

namespace WinWork.UI.ViewModels;

public enum ChatMessageKind
{
    User,
    Assistant,
    Tool,
    Error,
    System
}

public class ChatMessageViewModel : ViewModelBase
{
    private string _content = string.Empty;

    public ChatMessageKind Kind { get; init; }
    public string Author => Kind switch
    {
        ChatMessageKind.User => "You",
        ChatMessageKind.Assistant => "Assistant",
        ChatMessageKind.Tool => "Tool",
        ChatMessageKind.Error => "Error",
        _ => "System"
    };

    public string Content
    {
        get => _content;
        set => SetProperty(ref _content, value);
    }

    public DateTime Timestamp { get; init; } = DateTime.Now;
}

public class ChatViewModel : ViewModelBase
{
    private readonly IChatOrchestratorService _orchestrator;
    private string _inputText = string.Empty;
    private bool _isBusy;
    private string? _pendingConfirmationSummary;
    private string? _pendingConfirmationToken;
    private int? _contextLinkId;
    private string? _contextLinkName;

    private readonly List<ChatMessage> _history = new();

    public ObservableCollection<ChatMessageViewModel> Messages { get; } = new();

    public string InputText
    {
        get => _inputText;
        set
        {
            if (SetProperty(ref _inputText, value))
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetProperty(ref _isBusy, value))
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool HasPendingConfirmation => !string.IsNullOrEmpty(_pendingConfirmationToken);

    public string? PendingConfirmationSummary
    {
        get => _pendingConfirmationSummary;
        set => SetProperty(ref _pendingConfirmationSummary, value);
    }

    public ICommand SendCommand { get; }
    public ICommand ConfirmCommand { get; }
    public ICommand CancelConfirmationCommand { get; }
    public ICommand ClearCommand { get; }

    public ChatViewModel(IChatOrchestratorService orchestrator)
    {
        _orchestrator = orchestrator;
        SendCommand = new AsyncRelayCommand(SendAsync, () => !IsBusy && !string.IsNullOrWhiteSpace(InputText));
        ConfirmCommand = new AsyncRelayCommand(ConfirmAsync, () => HasPendingConfirmation && !IsBusy);
        CancelConfirmationCommand = new RelayCommand(CancelConfirmation, () => HasPendingConfirmation);
        ClearCommand = new RelayCommand(ClearChat);
    }

    public void SetLinkContext(int? linkId, string? linkName)
    {
        _contextLinkId = linkId;
        _contextLinkName = linkName;
        if (linkId != null)
        {
            Messages.Add(new ChatMessageViewModel
            {
                Kind = ChatMessageKind.System,
                Content = $"Context: selected link #{linkId} '{linkName}'."
            });
        }
    }

    private async Task SendAsync()
    {
        var text = InputText.Trim();
        if (string.IsNullOrEmpty(text))
            return;

        InputText = string.Empty;
        Messages.Add(new ChatMessageViewModel { Kind = ChatMessageKind.User, Content = text });
        _history.Add(new ChatMessage { Role = ChatMessageRole.User, Content = text });

        await RunOrchestratorAsync(text, confirmationToken: null);
    }

    private async Task ConfirmAsync()
    {
        if (_pendingConfirmationToken == null)
            return;

        var token = _pendingConfirmationToken;
        CancelConfirmation();
        await RunOrchestratorAsync("Yes, confirm the deletion.", token);
    }

    private void CancelConfirmation()
    {
        _pendingConfirmationToken = null;
        PendingConfirmationSummary = null;
        OnPropertyChanged(nameof(HasPendingConfirmation));
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    private async Task RunOrchestratorAsync(string userMessage, string? confirmationToken)
    {
        IsBusy = true;
        try
        {
            var result = await _orchestrator.SendAsync(
                _history,
                userMessage,
                new ChatContext
                {
                    SelectedLinkId = _contextLinkId,
                    SelectedLinkName = _contextLinkName,
                    ConfirmationToken = confirmationToken
                });

            if (!string.IsNullOrEmpty(result.Error) && result.PendingConfirmation == null)
            {
                Messages.Add(new ChatMessageViewModel { Kind = ChatMessageKind.Error, Content = result.Error });
                return;
            }

            foreach (var entry in result.ToolAudit)
            {
                var summary = entry.Success
                    ? $"{entry.ToolName}: {entry.ResultSummary}"
                    : $"{entry.ToolName} failed: {entry.Error}";
                Messages.Add(new ChatMessageViewModel { Kind = ChatMessageKind.Tool, Content = summary });
            }

            if (result.PendingConfirmation != null)
            {
                _pendingConfirmationToken = result.PendingConfirmation.Token;
                PendingConfirmationSummary = result.PendingConfirmation.Summary;
                OnPropertyChanged(nameof(HasPendingConfirmation));
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }

            if (!string.IsNullOrWhiteSpace(result.AssistantText))
            {
                Messages.Add(new ChatMessageViewModel { Kind = ChatMessageKind.Assistant, Content = result.AssistantText });
                _history.Add(new ChatMessage { Role = ChatMessageRole.Assistant, Content = result.AssistantText });
            }
        }
        catch (Exception ex)
        {
            Messages.Add(new ChatMessageViewModel { Kind = ChatMessageKind.Error, Content = ex.Message });
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ClearChat()
    {
        Messages.Clear();
        _history.Clear();
        CancelConfirmation();
    }
}
