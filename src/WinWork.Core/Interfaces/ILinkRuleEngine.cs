using WinWork.Models;

namespace WinWork.Core.Interfaces;

public interface ILinkRuleEngine
{
    Task EvaluateAsync(Link link, RuleTriggerEvent triggerEvent);
    event EventHandler<ScreenFlashEventArgs>? ScreenFlashRequested;
}

public class ScreenFlashEventArgs : EventArgs
{
    public string Color { get; }
    public int DurationMs { get; }

    public ScreenFlashEventArgs(string color = "#FF0000", int durationMs = 500)
    {
        Color = color;
        DurationMs = durationMs;
    }
}
