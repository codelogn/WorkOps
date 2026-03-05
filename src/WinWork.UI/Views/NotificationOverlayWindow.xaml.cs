using System;
using System.Timers;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WinWork.Core.Services;
using WinWork.UI.Utils;

namespace WinWork.UI.Views
{
    public partial class NotificationOverlayWindow : Window
    {
        private readonly System.Timers.Timer _timer;
        private DateTime _target;
        public int SnoozeMinutes { get; private set; } = 0;
        public bool Dismissed { get; private set; } = false;

        // Events for actions
        public event EventHandler<int>? Snoozed;
        public event EventHandler? DismissedAction;

        public NotificationOverlayWindow(ISettingsService settingsService, string title, string description, DateTime target)
        {
            InitializeComponent();
            TitleText.Text = title;
            DescriptionText.Text = description ?? string.Empty;
            _target = target;

            // Apply consistent styling from settings
            try
            {
                WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
            }
            catch { }

            SnoozeButton.Click += (s, e) => { SnoozeMinutes = 5; Close(); };
            DismissButton.Click += (s, e) => { Dismissed = true; Close(); };

            _timer = new System.Timers.Timer(500);
            _timer.Elapsed += (s, e) => Dispatcher.Invoke(UpdateCountdown);
            _timer.Start();
            UpdateCountdown();
        }

        private void UpdateCountdown()
        {
            var remaining = _target - DateTime.Now;
            if (remaining <= TimeSpan.Zero)
            {
                CountdownText.Text = "00:00:00";
                return;
            }
            CountdownText.Text = string.Format("{0:00}:{1:00}:{2:00}",
                (int)remaining.TotalHours,
                remaining.Minutes,
                remaining.Seconds);
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            _timer.Stop();
            _timer.Dispose();

            if (SnoozeMinutes > 0)
            {
                Snoozed?.Invoke(this, SnoozeMinutes);
            }
            else if (Dismissed)
            {
                DismissedAction?.Invoke(this, EventArgs.Empty);
            }
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }
    }
}