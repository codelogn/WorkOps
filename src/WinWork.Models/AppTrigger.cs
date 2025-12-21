using System;

namespace WinWork.Models;

/// <summary>
/// Defines how and when a service app should be triggered
/// </summary>
public class AppTrigger
{
    public int Id { get; set; }
    public int AppId { get; set; }
    public string TriggerType { get; set; } = string.Empty; // Cron, Startup, Hotkey
    public string TriggerConfig { get; set; } = string.Empty; // JSON: cron expression, hotkey, etc.
    public string? CronExpression { get; set; } // Cron expression for Cron triggers
    public string? HotkeyCombo { get; set; } // Hotkey combination for Hotkey triggers
    public bool IsEnabled { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public virtual App App { get; set; } = null!;
}
