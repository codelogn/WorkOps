using WinWork.Models;

namespace WinWork.Core.Interfaces;

public interface IRuleActionExecutor
{
    Task ExecuteAsync(LinkRuleAction action, Link link, string? content);
    event EventHandler<ScreenFlashEventArgs>? ScreenFlashRequested;
}
