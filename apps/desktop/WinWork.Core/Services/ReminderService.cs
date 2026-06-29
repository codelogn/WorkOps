using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

public class ReminderService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IToastService _toastService;
    private System.Threading.Timer? _timer;
    private readonly ConcurrentDictionary<int, DateTime> _lastShown = new();

    public ReminderService(IServiceScopeFactory scopeFactory, IToastService toastService)
    {
        _scopeFactory = scopeFactory;
        _toastService = toastService;
    }

    public void Start()
    {
        _timer ??= new System.Threading.Timer(CheckReminders, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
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
            using var scope = _scopeFactory.CreateScope();
            var linkService = scope.ServiceProvider.GetRequiredService<ILinkService>();
            var notificationService = scope.ServiceProvider.GetRequiredService<INotificationService>();

            var all = await linkService.GetAllLinksAsync();
            var enabled = all.Where(l => l.EnableReminder && l.MinutesInterval > 0).ToList();
            var now = DateTime.UtcNow;
            
            
            foreach (var link in enabled)
            {
                
                if (link.SnoozedUntil.HasValue && link.SnoozedUntil.Value > now)
                {
                    continue;
                }
                
                var last = _lastShown.GetOrAdd(link.Id, DateTime.MinValue);
                var minutesSinceLast = (now - last).TotalMinutes;
                var due = last == DateTime.MinValue || minutesSinceLast >= link.MinutesInterval;
                
                
                if (!due) continue;
                
                _toastService.ShowReminder(link.Name, link.Description ?? link.Url ?? "Reminder", link.NotificationType);
                try
                {
                    await notificationService.LogAsync(link.Name, link.Description ?? link.Url ?? "Reminder", link.NotificationType, link.Id, "Due");
                }
                catch (Exception logEx)
                {
                }
                _lastShown[link.Id] = now;
            }
        }
        catch (Exception ex)
        {
        }
    }
}