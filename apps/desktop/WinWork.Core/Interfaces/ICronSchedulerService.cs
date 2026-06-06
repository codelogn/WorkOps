namespace WinWork.Core.Interfaces;

public interface ICronSchedulerService
{
    /// <summary>
    /// Parse and validate cron expression
    /// </summary>
    bool IsValidCronExpression(string cronExpression);
    
    /// <summary>
    /// Get next occurrence time for cron expression
    /// </summary>
    DateTime? GetNextOccurrence(string cronExpression);
    
    /// <summary>
    /// Schedule an app with a cron trigger
    /// </summary>
    void ScheduleApp(int triggerId, int appId, string cronExpression);
    
    /// <summary>
    /// Unschedule an app trigger
    /// </summary>
    void UnscheduleApp(int triggerId);
    
    /// <summary>
    /// Start the scheduler (loads all active cron triggers)
    /// </summary>
    Task StartSchedulerAsync();
    
    /// <summary>
    /// Stop the scheduler and cancel all scheduled tasks
    /// </summary>
    void StopScheduler();
}
