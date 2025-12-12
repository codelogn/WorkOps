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
    private System.Threading.Timer? _timer;
    private readonly ConcurrentDictionary<int, DateTime> _lastShown = new();

    public ReminderService(ILinkService linkService, IToastService toastService)
    {
        _linkService = linkService;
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
            var all = await _linkService.GetAllLinksAsync();
            var enabled = all.Where(l => l.EnableReminder && l.MinutesInterval > 0);
            var now = DateTime.UtcNow;
            foreach (var link in enabled)
            {
                if (link.SnoozedUntil.HasValue && link.SnoozedUntil.Value > now)
                    continue;
                var last = _lastShown.GetOrAdd(link.Id, DateTime.MinValue);
                var due = last == DateTime.MinValue || (now - last).TotalMinutes >= link.MinutesInterval;
                if (!due) continue;
                _toastService.ShowReminder(link.Name, link.Description ?? link.Url ?? "Reminder", link.NotificationType);
                _lastShown[link.Id] = now;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ReminderService error: {ex.Message}");
        }
    }
}