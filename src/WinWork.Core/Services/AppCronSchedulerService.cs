using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Services;

public class AppCronSchedulerService : ICronSchedulerService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ConcurrentDictionary<int, System.Threading.Timer> _scheduledTimers = new();
    private bool _isRunning;

    public AppCronSchedulerService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public bool IsValidCronExpression(string cronExpression)
    {
        if (string.IsNullOrWhiteSpace(cronExpression)) return false;
        
        // Simple validation: cron should have 5 or 6 parts
        // Format: minute hour day month dayOfWeek [year]
        var parts = cronExpression.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 5 && parts.Length <= 6;
    }

    public DateTime? GetNextOccurrence(string cronExpression)
    {
        if (!IsValidCronExpression(cronExpression)) return null;
        
        try
        {
            // Parse simple cron expressions
            // Format: minute hour day month dayOfWeek
            var parts = cronExpression.Split(' ');
            var now = DateTime.Now;
            
            // For simplicity, handle basic patterns
            // Example: "*/5 * * * *" = every 5 minutes
            // Example: "0 9 * * *" = every day at 9am
            // Example: "0 */2 * * *" = every 2 hours
            
            if (parts[0] == "*" && parts[1] == "*")
            {
                // Every minute
                return now.AddMinutes(1);
            }
            
            if (parts[0].StartsWith("*/"))
            {
                // Every N minutes
                var interval = int.Parse(parts[0].Substring(2));
                var nextMinute = ((now.Minute / interval) + 1) * interval;
                if (nextMinute >= 60)
                {
                    return now.AddMinutes(60 - now.Minute);
                }
                return now.AddMinutes(nextMinute - now.Minute);
            }
            
            if (int.TryParse(parts[0], out var minute) && int.TryParse(parts[1], out var hour))
            {
                // Specific time daily
                var next = new DateTime(now.Year, now.Month, now.Day, hour, minute, 0);
                if (next <= now) next = next.AddDays(1);
                return next;
            }
            
            // Default: check again in 1 hour
            return now.AddHours(1);
        }
        catch
        {
            return null;
        }
    }

    public void ScheduleApp(int triggerId, int appId, string cronExpression)
    {
        if (!IsValidCronExpression(cronExpression)) return;
        
        UnscheduleApp(triggerId); // Remove existing if any
        
        var nextRun = GetNextOccurrence(cronExpression);
        if (!nextRun.HasValue) return;
        
        var delay = nextRun.Value - DateTime.Now;
        if (delay.TotalMilliseconds < 0) delay = TimeSpan.Zero;
        
        var timer = new System.Threading.Timer(async _ =>
        {
            try
            {
                // Execute the app using a fresh scope
                using var scope = _scopeFactory.CreateScope();
                var appService = scope.ServiceProvider.GetRequiredService<IAppService>();
                await appService.ExecuteAppAsync(appId);
                
                // Reschedule for next occurrence
                ScheduleApp(triggerId, appId, cronExpression);
            }
            catch
            {
                // Log error but continue scheduling
                ScheduleApp(triggerId, appId, cronExpression);
            }
        }, null, delay, Timeout.InfiniteTimeSpan);
        
        _scheduledTimers[triggerId] = timer;
    }

    public void UnscheduleApp(int triggerId)
    {
        if (_scheduledTimers.TryRemove(triggerId, out var timer))
        {
            timer.Dispose();
        }
    }

    public async Task StartSchedulerAsync()
    {
        if (_isRunning) return;
        
        _isRunning = true;

        using var scope = _scopeFactory.CreateScope();
        var triggerService = scope.ServiceProvider.GetRequiredService<IAppTriggerService>();
        var triggers = await triggerService.GetActiveCronTriggersAsync();
        
        foreach (var trigger in triggers)
        {
            if (!string.IsNullOrEmpty(trigger.CronExpression))
            {
                ScheduleApp(trigger.Id, trigger.AppId, trigger.CronExpression);
            }
        }
    }

    public void StopScheduler()
    {
        _isRunning = false;
        
        foreach (var timer in _scheduledTimers.Values)
        {
            timer.Dispose();
        }
        
        _scheduledTimers.Clear();
    }
}
