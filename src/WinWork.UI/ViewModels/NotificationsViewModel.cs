using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using WinWork.Core.Interfaces;
using WinWork.Models;
using WinWork.UI.Utils;

namespace WinWork.UI.ViewModels;

public class NotificationsViewModel : ViewModelBase
{
    private readonly INotificationService _notificationService;
    private bool _isLoading;
    private int _unreadCount;

    public ObservableCollection<Notification> Items { get; } = new();

    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    public int UnreadCount
    {
        get => _unreadCount;
        set => SetProperty(ref _unreadCount, value);
    }

    public ICommand RefreshCommand { get; }
    public ICommand MarkAllReadCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand MarkReadCommand { get; }
    public ICommand DeleteCommand { get; }

    public event EventHandler? MarkAllReadRequested;

    public NotificationsViewModel(INotificationService notificationService)
    {
        _notificationService = notificationService;
        RefreshCommand = new AsyncRelayCommand(LoadAsync);
        MarkAllReadCommand = new AsyncRelayCommand(MarkAllReadAsync);
        ClearCommand = new AsyncRelayCommand(ClearAsync);
        MarkReadCommand = new AsyncRelayCommand<Notification>(MarkReadAsync);
        DeleteCommand = new AsyncRelayCommand<Notification>(DeleteAsync);
    }

    public async Task LoadAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        try
        {
            var recent = await _notificationService.GetRecentAsync(100);
            Items.Clear();
            foreach (var n in recent)
            {
                Items.Add(n);
            }
            UnreadCount = Items.Count(x => x.ReadAt == null);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "NotificationsViewModel.LoadAsync");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task MarkReadAsync(Notification? notification)
    {
        if (notification == null) return;
        if (notification.ReadAt != null) return;
        try
        {
            await _notificationService.MarkReadAsync(notification.Id);
            notification.ReadAt = DateTime.UtcNow;
            UnreadCount = Math.Max(0, UnreadCount - 1);
            OnPropertyChanged(nameof(Items));
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "NotificationsViewModel.MarkReadAsync");
        }
    }

    private async Task MarkAllReadAsync()
    {
        try
        {
            await _notificationService.MarkAllReadAsync();
            foreach (var item in Items)
            {
                if (item.ReadAt == null)
                {
                    item.ReadAt = DateTime.UtcNow;
                }
            }
            UnreadCount = 0;
            MarkAllReadRequested?.Invoke(this, EventArgs.Empty);
            OnPropertyChanged(nameof(Items));
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "NotificationsViewModel.MarkAllReadAsync");
        }
    }

    private async Task DeleteAsync(Notification? notification)
    {
        if (notification == null) return;
        try
        {
            await _notificationService.DeleteAsync(notification.Id);
            Items.Remove(notification);
            if (notification.ReadAt == null)
            {
                UnreadCount = Math.Max(0, UnreadCount - 1);
            }
            OnPropertyChanged(nameof(Items));
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "NotificationsViewModel.DeleteAsync");
        }
    }

    private async Task ClearAsync()
    {
        try
        {
            await _notificationService.ClearAsync();
            Items.Clear();
            UnreadCount = 0;
            OnPropertyChanged(nameof(Items));
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "NotificationsViewModel.ClearAsync");
        }
    }
}
