using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Timers;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;
using WinWork.UI.Utils;
using WinWork.UI.Views;

namespace WinWork.UI.ViewModels
{
    public class TimesViewModel : INotifyPropertyChanged, IDisposable
    {
        private readonly ILinkService _linkService;
        private readonly ISettingsService _settingsService;
        private readonly System.Timers.Timer _refreshTimer;
        private string _statusMessage = "Loading time items...";

        public TimesViewModel(ILinkService linkService, ISettingsService settingsService)
        {
            _linkService = linkService;
            _settingsService = settingsService;
            TimeItems = new ObservableCollection<TimeItemViewModel>();
            
            RefreshCommand = new AsyncRelayCommand(LoadTimeItemsAsync);
            
            // Refresh every 1 second to update countdowns with real-time seconds
            _refreshTimer = new System.Timers.Timer(1000);
            _refreshTimer.Elapsed += (s, e) => Application.Current.Dispatcher.BeginInvoke(UpdateCountdowns);
            _refreshTimer.Start();
            
            _ = LoadTimeItemsAsync();
        }

        public ObservableCollection<TimeItemViewModel> TimeItems { get; }
        
        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        public ICommand RefreshCommand { get; }

        private async Task LoadTimeItemsAsync()
        {
            try
            {
                StatusMessage = "Loading time items...";
                var allLinks = await _linkService.GetAllLinksAsync();
                // Include Time-type items even if StartAt is null so dismissed items can be shown
                var timeLinks = allLinks.Where(l => l.Type == LinkType.Time).ToList();
                
                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    TimeItems.Clear();
                    foreach (var link in timeLinks)
                    {
                        var viewModel = new TimeItemViewModel(link, _linkService, _settingsService);
                        TimeItems.Add(viewModel);
                    }
                });
                
                StatusMessage = TimeItems.Count == 0 ? "No time items found. Create Time-type items in the main window." : 
                               $"{TimeItems.Count} time item(s) loaded";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error loading time items: {ex.Message}";
            }
        }

        private void UpdateCountdowns()
        {
            foreach (var item in TimeItems)
            {
                item.UpdateCountdown();
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        protected bool SetProperty<T>(ref T backingStore, T value, [CallerMemberName] string? propertyName = null)
        {
            if (Equals(backingStore, value))
                return false;

            backingStore = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        public void Dispose()
        {
            _refreshTimer?.Stop();
            _refreshTimer?.Dispose();
        }
    }

    public class TimeItemViewModel : INotifyPropertyChanged
    {
        private readonly Link _link;
        private readonly ILinkService _linkService;
        private readonly ISettingsService _settingsService;
        private string _remainingString = "";
        private Brush _remainingColor = Brushes.White;

        public TimeItemViewModel(Link link, ILinkService linkService, ISettingsService settingsService)
        {
            _link = link;
            _linkService = linkService;
            _settingsService = settingsService;
            
            TestCommand = new RelayCommand(ShowTestOverlay);
            SnoozeCommand = new RelayCommand<string>(async minutes => await SnoozeAsync(minutes));
            DismissCommand = new AsyncRelayCommand(DismissAsync);
            UndoCommand = new AsyncRelayCommand(UndoAsync, CanUndo);
            
            UpdateCountdown();
        }

        public string Name => _link.Name;
        
        public string DueString
        {
            get
            {
                if (!_link.StartAt.HasValue) return "No due date";
                var notifyAt = _link.StartAt.Value.AddMinutes(-Math.Max(0, _link.NotifyBeforeMinutes));
                return notifyAt.ToString("MMM dd, HH:mm:ss");
            }
        }

        public string RemainingString
        {
            get => _remainingString;
            private set => SetProperty(ref _remainingString, value);
        }

        public string Status
        {
            get
            {
                // Determine status: Completed, Dismissed, Snoozed, Active, No Date
                if (!_link.StartAt.HasValue)
                {
                    return "Dismissed";
                }

                if (_link.SnoozedUntil.HasValue && _link.SnoozedUntil.Value > DateTime.Now)
                {
                    return "Snoozed";
                }

                // Completed: heuristically if StartAt in past and recurrence none
                if (!_link.StartAt.HasValue) return "No Date";
                if (_link.StartAt.Value < DateTime.Now && _link.RecurrenceKind == 0)
                {
                    return "Completed";
                }

                return "Active";
            }
        }

        public Brush RemainingColor
        {
            get => _remainingColor;
            private set => SetProperty(ref _remainingColor, value);
        }

        public ICommand TestCommand { get; }
        public ICommand SnoozeCommand { get; }
        public ICommand DismissCommand { get; }
        public ICommand UndoCommand { get; }

        public void UpdateCountdown()
        {
            if (!_link.StartAt.HasValue)
            {
                RemainingString = "No due date";
                RemainingColor = Brushes.Gray;
                return;
            }

            var now = DateTime.Now;
            var notifyAt = _link.StartAt.Value.AddMinutes(-Math.Max(0, _link.NotifyBeforeMinutes));
            var snoozedUntil = _link.SnoozedUntil;
            var effectiveNotifyTime = snoozedUntil.HasValue && snoozedUntil.Value > notifyAt ? snoozedUntil.Value : notifyAt;
            
            var remaining = effectiveNotifyTime - now;
            
            if (remaining <= TimeSpan.Zero)
            {
                RemainingString = "OVERDUE";
                RemainingColor = Brushes.Red;
            }
            else if (remaining.TotalSeconds <= 60)
            {
                // Under 1 minute: show just seconds
                RemainingString = $"{(int)remaining.TotalSeconds}s";
                RemainingColor = Brushes.Red;
            }
            else if (remaining.TotalMinutes <= 60)
            {
                // Under 1 hour: show minutes and seconds
                RemainingString = $"{(int)remaining.TotalMinutes}m {remaining.Seconds}s";
                RemainingColor = Brushes.Orange;
            }
            else if (remaining.TotalHours <= 24)
            {
                // Under 1 day: show hours, minutes, and seconds
                RemainingString = $"{(int)remaining.TotalHours}h {remaining.Minutes}m {remaining.Seconds}s";
                RemainingColor = Brushes.Yellow;
            }
            else
            {
                // Over 1 day: show days, hours, minutes, and seconds
                RemainingString = $"{(int)remaining.TotalDays}d {remaining.Hours}h {remaining.Minutes}m {remaining.Seconds}s";
                RemainingColor = Brushes.LightGreen;
            }
        }

        private void ShowTestOverlay()
        {
            try
            {
                var title = string.IsNullOrWhiteSpace(_link.Name) ? "Test Reminder" : _link.Name;
                var desc = string.IsNullOrWhiteSpace(_link.Description) ? (_link.Notes ?? "") : _link.Description;
                var target = _link.StartAt ?? DateTime.Now.AddMinutes(1);
                
                var overlay = new NotificationOverlayWindow(_settingsService, title, desc, target);
                overlay.Owner = Application.Current.MainWindow;
                overlay.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to show test overlay: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async Task SnoozeAsync(string? minutesStr)
        {
            try
            {
                if (int.TryParse(minutesStr, out var minutes) && minutes > 0)
                {
                    _link.SnoozedUntil = DateTime.Now.AddMinutes(minutes);
                    await _linkService.UpdateLinkAsync(_link);
                    UpdateCountdown();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to snooze item: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async Task DismissAsync()
        {
            try
            {
                _link.SnoozedUntil = null;

                // Save previous start for undo
                _link.PreviousStartAt = _link.StartAt;

                // For non-recurring items, clear StartAt to prevent retrigger
                if (_link.RecurrenceKind <= 0)
                {
                    _link.StartAt = null;
                }
                else
                {
                    // Advance to next occurrence for recurring items
                    _link.StartAt = GetNextOccurrence(_link.StartAt ?? DateTime.Now, _link.RecurrenceKind);
                }
                
                await _linkService.UpdateLinkAsync(_link);
                UpdateCountdown();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to dismiss item: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private bool CanUndo()
        {
            return _link.PreviousStartAt.HasValue;
        }

        private async Task UndoAsync()
        {
            try
            {
                if (!_link.PreviousStartAt.HasValue) return;
                _link.StartAt = _link.PreviousStartAt;
                _link.PreviousStartAt = null;
                await _linkService.UpdateLinkAsync(_link);
                UpdateCountdown();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to undo dismiss: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static DateTime GetNextOccurrence(DateTime from, int recurrenceKind)
        {
            return recurrenceKind switch
            {
                1 => from.AddHours(1),    // Hourly
                2 => from.AddDays(1),     // Daily  
                3 => from.AddDays(7),     // Weekly
                4 => from.AddMonths(1),   // Monthly
                5 => from.AddYears(1),    // Yearly
                _ => from
            };
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        protected bool SetProperty<T>(ref T backingStore, T value, [CallerMemberName] string? propertyName = null)
        {
            if (Equals(backingStore, value))
                return false;

            backingStore = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}