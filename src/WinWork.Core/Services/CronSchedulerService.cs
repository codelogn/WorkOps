using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using Cronos;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Service that schedules and executes Terminal commands based on cron expressions
/// </summary>
public class CronSchedulerService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private System.Threading.Timer? _timer;
    private readonly ConcurrentDictionary<int, DateTime> _lastExecuted = new();
    private readonly ConcurrentDictionary<int, CronExpression?> _compiledExpressions = new();
    private Action<string>? _logger;

    public CronSchedulerService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    /// <summary>
    /// Set optional logger for cron execution events
    /// </summary>
    public void SetLogger(Action<string> logger)
    {
        _logger = logger;
    }

    private void Log(string message)
    {
        System.Diagnostics.Debug.WriteLine(message);
        _logger?.Invoke(message);
    }

    /// <summary>
    /// Start the cron scheduler (checks every minute)
    /// </summary>
    public void Start()
    {
        Log("[CronScheduler] Starting cron scheduler (checks every 60 seconds)");
        _timer ??= new System.Threading.Timer(CheckSchedules, null, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60));
        Log("[CronScheduler] Cron scheduler started successfully");
    }

    /// <summary>
    /// Stop the cron scheduler
    /// </summary>
    public void Stop()
    {
        Log("[CronScheduler] Stopping cron scheduler");
        _timer?.Dispose();
        _timer = null;
    }

    private async void CheckSchedules(object? state)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var linkService = scope.ServiceProvider.GetRequiredService<ILinkService>();
            var linkOpenerService = scope.ServiceProvider.GetRequiredService<ILinkOpenerService>();

            var all = await linkService.GetAllLinksAsync();
            var cronEnabled = all.Where(l => 
                (l.Type == LinkType.Terminal || l.Type == LinkType.EventAutomation) && 
                l.EnableCronSchedule && 
                !string.IsNullOrWhiteSpace(l.CronSchedule))
                .ToList();
            
            var now = DateTime.UtcNow;
            Log($"[CronScheduler] Checking {cronEnabled.Count} enabled cron schedule(s)");
            
            foreach (var link in cronEnabled)
            {
                try
                {
                    Log($"[CronScheduler] Evaluating '{link.Name}' (Schedule: {link.CronSchedule})");
                    
                    // Get or compile the cron expression
                    var cronExpr = _compiledExpressions.GetOrAdd(link.Id, _ =>
                    {
                        try
                        {
                            return CronExpression.Parse(link.CronSchedule!, CronFormat.Standard);
                        }
                        catch (Exception parseEx)
                        {
                            Log($"[CronScheduler] ERROR: Invalid cron expression for '{link.Name}': {link.CronSchedule} - {parseEx.Message}");
                            return null;
                        }
                    });

                    if (cronExpr == null)
                    {
                        Log($"[CronScheduler] Skipping '{link.Name}' due to invalid cron expression");
                        continue;
                    }

                    // Get last execution time
                    var lastExec = _lastExecuted.GetOrAdd(link.Id, DateTime.MinValue);
                    
                    // Calculate next occurrence from last execution (or from now if never executed)
                    var baseTime = lastExec == DateTime.MinValue ? now.AddMinutes(-2) : lastExec;
                    var nextOccurrence = cronExpr.GetNextOccurrence(baseTime, TimeZoneInfo.Utc);
                    
                    if (nextOccurrence.HasValue && nextOccurrence.Value <= now)
                    {
                        Log($"[CronScheduler] EXECUTING '{link.Name}' (Last: {lastExec}, Next: {nextOccurrence.Value}, Now: {now})");
                        
                        // Execute the terminal command
                        var success = await linkOpenerService.OpenAsync(link);
                        
                        if (success)
                        {
                            Log($"[CronScheduler] Successfully executed '{link.Name}'");
                            _lastExecuted[link.Id] = now;
                        }
                        else
                        {
                            Log($"[CronScheduler] Failed to execute '{link.Name}'");
                            // Still update last execution to avoid repeated failures
                            _lastExecuted[link.Id] = now;
                        }
                    }
                    else
                    {
                        Log($"[CronScheduler] Not due yet for '{link.Name}' (Next: {nextOccurrence?.ToString() ?? "none"})");
                    }
                }
                catch (Exception linkEx)
                {
                    Log($"[CronScheduler] ERROR processing '{link.Name}': {linkEx.Message}");
                    Log($"[CronScheduler] Stack trace: {linkEx.StackTrace}");
                }
            }
        }
        catch (Exception ex)
        {
            Log($"[CronScheduler] ERROR in CheckSchedules: {ex.Message}");
            Log($"[CronScheduler] Stack trace: {ex.StackTrace}");
        }
    }

    /// <summary>
    /// Validate a cron expression without executing it
    /// </summary>
    public static bool ValidateCronExpression(string cronExpression, out string? errorMessage)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(cronExpression))
            {
                errorMessage = "Cron expression cannot be empty";
                return false;
            }

            CronExpression.Parse(cronExpression, CronFormat.Standard);
            errorMessage = null;
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Clear cached expression for a link (useful when cron schedule is updated)
    /// </summary>
    public void ClearCache(int linkId)
    {
        _compiledExpressions.TryRemove(linkId, out _);
        _lastExecuted.TryRemove(linkId, out _);
    }
}
