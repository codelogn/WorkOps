using System;
using System.Timers;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WinWork.Core.Services;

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

            // Safely apply background from settings with fallbacks
            try
            {
                var colorHex = settingsService.GetBackgroundColorAsync().GetAwaiter().GetResult();
                var opacity = settingsService.GetBackgroundOpacityAsync().GetAwaiter().GetResult();
                if (string.IsNullOrWhiteSpace(colorHex))
                {
                    colorHex = "#222222";
                }
                Color color;
                try
                {
                    color = (Color)ColorConverter.ConvertFromString(colorHex);
                }
                catch
                {
                    color = (Color)ColorConverter.ConvertFromString("#222222");
                }
                var alpha = (byte)(Math.Clamp(opacity, 10, 100) * 2.55);
                Root.Background = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
            }
            catch
            {
                // Apply a safe default if settings retrieval fails
                var fallback = (Color)ColorConverter.ConvertFromString("#222222");
                Root.Background = new SolidColorBrush(Color.FromArgb(200, fallback.R, fallback.G, fallback.B));
            }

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