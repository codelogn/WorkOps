using System;

namespace WinWork.Models;

/// <summary>
/// Logs execution history of apps
/// </summary>
public class AppExecutionLog
{
    public int Id { get; set; }
    public int AppId { get; set; }
    public string TriggeredBy { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    public string Status { get; set; } = string.Empty; // Running, Success, Failed
    public string? ErrorMessage { get; set; }
    public string? ExecutionData { get; set; } // JSON of all variables during execution
    public int? ParentExecutionId { get; set; } // For nested app invocations

    public virtual App App { get; set; } = null!;
    public virtual AppExecutionLog? ParentExecution { get; set; }
}
