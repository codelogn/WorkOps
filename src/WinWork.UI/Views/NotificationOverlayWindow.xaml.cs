using System;
using System.Timers;
using System.Windows;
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

        public NotificationOverlayWindow(ISettingsService settingsService, string title, string description, DateTime target)
        {
            InitializeComponent();
            TitleText.Text = title;
            DescriptionText.Text = description ?? string.Empty;
            _target = target;

            try
            {
                var colorHex = settingsService.GetBackgroundColorAsync().GetAwaiter().GetResult();
                var opacity = settingsService.GetBackgroundOpacityAsync().GetAwaiter().GetResult();
                if (!string.IsNullOrWhiteSpace(colorHex))
                {
                    var color = (Color)ColorConverter.ConvertFromString(colorHex);
                    Root.Background = new SolidColorBrush(Color.FromArgb((byte)(Math.Clamp(opacity, 10, 100) * 2.55), color.R, color.G, color.B));
                }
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
    }
}