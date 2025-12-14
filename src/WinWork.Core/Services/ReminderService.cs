using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

public class ReminderService
{
    private readonly ILinkService _linkService;
    private readonly IToastService _toastService;
    private readonly INotificationService _notificationService;
    private System.Threading.Timer? _timer;
    private readonly ConcurrentDictionary<int, DateTime> _lastShown = new();

    public ReminderService(ILinkService linkService, IToastService toastService, INotificationService notificationService)
    {
        _linkService = linkService;
        _toastService = toastService;
        _notificationService = notificationService;
    }

    public void Start()
    {
        System.Diagnostics.Debug.WriteLine("ReminderService: Starting timer (checks every 30 seconds)");
        _timer ??= new System.Threading.Timer(CheckReminders, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        System.Diagnostics.Debug.WriteLine("ReminderService: Timer started successfully");
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private async void CheckReminders(object? state)
    {
        try
        {
            var all = await _linkService.GetAllLinksAsync();
            var enabled = all.Where(l => l.EnableReminder && l.MinutesInterval > 0).ToList();
            var now = DateTime.UtcNow;
            
            System.Diagnostics.Debug.WriteLine($"ReminderService: Checking {enabled.Count} items with reminders enabled");
            
            foreach (var link in enabled)
            {
                System.Diagnostics.Debug.WriteLine($"ReminderService: Checking '{link.Name}' (Type: {link.Type}, Interval: {link.MinutesInterval}min, NotifType: {link.NotificationType})");
                
                if (link.SnoozedUntil.HasValue && link.SnoozedUntil.Value > now)
                {
                    System.Diagnostics.Debug.WriteLine($"  -> Snoozed until {link.SnoozedUntil.Value}");
                    continue;
                }
                
                var last = _lastShown.GetOrAdd(link.Id, DateTime.MinValue);
                var minutesSinceLast = (now - last).TotalMinutes;
                var due = last == DateTime.MinValue || minutesSinceLast >= link.MinutesInterval;
                
                System.Diagnostics.Debug.WriteLine($"  -> Last shown: {last}, Minutes since: {minutesSinceLast:F2}, Due: {due}");
                
                if (!due) continue;
                
                System.Diagnostics.Debug.WriteLine($"  -> SHOWING NOTIFICATION for '{link.Name}'");
                _toastService.ShowReminder(link.Name, link.Description ?? link.Url ?? "Reminder", link.NotificationType);
                try
                {
                    await _notificationService.LogAsync(link.Name, link.Description ?? link.Url ?? "Reminder", link.NotificationType, link.Id, "Due");
                }
                catch (Exception logEx)
                {
                    System.Diagnostics.Debug.WriteLine($"ReminderService logging error: {logEx.Message}");
                }
                _lastShown[link.Id] = now;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ReminderService error: {ex.Message}");
        }
    }
}