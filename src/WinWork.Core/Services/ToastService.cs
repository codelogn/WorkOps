using System.Windows.Forms;
using System.Speech.Synthesis;
using System.Diagnostics;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Services;

public class ToastService : IToastService
{
    private const string APP_ID = "WinWork";
    private static readonly SpeechSynthesizer _speechSynthesizer = new SpeechSynthesizer();

    static ToastService()
    {
        // Configure TTS settings
        _speechSynthesizer.Rate = 0;    // Normal speed
        _speechSynthesizer.Volume = 80; // 80% volume
        
        // Try to set a pleasant voice (fallback to default if not available)
        try
        {
            var voices = _speechSynthesizer.GetInstalledVoices();
            var preferredVoice = voices.FirstOrDefault(v => 
                v.VoiceInfo.Name.Contains("Zira") || 
                v.VoiceInfo.Name.Contains("David") ||
                v.VoiceInfo.Gender == VoiceGender.Female);
            
            if (preferredVoice != null)
            {
                _speechSynthesizer.SelectVoice(preferredVoice.VoiceInfo.Name);
            }
        }
        catch
        {
            // Use default voice if selection fails
        }
    }

    public void ShowReminder(string title, string message, int notificationType = 0)
    {
        try
        {
            switch (notificationType)
            {
                case 0: // Balloon notification
                    ShowBalloonNotification(title, message);
                    break;
                case 1: // Windows Toast notification (via PowerShell)
                    ShowWindowsToast(title, message);
                    break;
                case 2: // Custom overlay notification
                    ShowCustomNotification(title, message);
                    break;
                case 3: // Text-to-Speech notification
                    ShowTextToSpeechNotification(title, message);
                    break;
                default:
                    ShowBalloonNotification(title, message);
                    break;
            }
        }
        catch (System.Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ToastService error: {ex.Message}");
            // Fallback to balloon if others fail
            ShowBalloonNotification(title, message);
        }
    }

    private void ShowBalloonNotification(string title, string message)
    {
        var notifyIcon = new NotifyIcon();
        notifyIcon.Icon = System.Drawing.SystemIcons.Information;
        notifyIcon.Visible = true;
        
        notifyIcon.ShowBalloonTip(
            timeout: 5000,
            tipTitle: string.IsNullOrWhiteSpace(title) ? "Reminder" : title,
            tipText: string.IsNullOrWhiteSpace(message) ? "" : message,
            tipIcon: ToolTipIcon.Info);
        
        // Clean up after a short delay
        Task.Delay(6000).ContinueWith(_ =>
        {
            try
            {
                notifyIcon.Visible = false;
                notifyIcon.Dispose();
            }
            catch { }
        });
    }

    private void ShowWindowsToast(string title, string message)
    {
        Task.Run(() =>
        {
            try
            {
                // Use PowerShell to show Windows Toast notification
                var escapedTitle = EscapeForPowerShell(title ?? "WinWork Reminder");
                var escapedMessage = EscapeForPowerShell(message ?? "");
                
                var powershellScript = $@"
[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null
[Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime] | Out-Null

$template = @'
<toast>
    <visual>
        <binding template=""ToastText02"">
            <text id=""1"">{escapedTitle}</text>
            <text id=""2"">{escapedMessage}</text>
        </binding>
    </visual>
</toast>
'@

$xml = New-Object Windows.Data.Xml.Dom.XmlDocument
$xml.LoadXml($template)
$toast = [Windows.UI.Notifications.ToastNotification]::new($xml)
$notifier = [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('{APP_ID}')
$notifier.Show($toast)
";

                var startInfo = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-WindowStyle Hidden -Command \"{powershellScript.Replace("\"", "`\"")}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                };

                using var process = Process.Start(startInfo);
                process?.WaitForExit(5000); // Wait max 5 seconds
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Windows toast error: {ex.Message}");
                // Fallback to balloon if toast fails
                ShowBalloonNotification(title, message);
            }
        });
    }

    private string EscapeForPowerShell(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
            
        return text
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&#39;");
    }

    private void ShowCustomNotification(string title, string message)
    {
        // For now, use balloon notification as fallback for custom notifications
        // The actual custom overlay will be implemented in the UI layer
        ShowBalloonNotification($"[Custom] {title}", message);
    }

    private void ShowTextToSpeechNotification(string title, string message)
    {
        Task.Run(() =>
        {
            try
            {
                // Create a natural announcement
                var announcement = CreateTTSAnnouncement(title, message);
                
                // Stop any current speech
                _speechSynthesizer.SpeakAsyncCancelAll();
                
                // Speak the announcement
                _speechSynthesizer.SpeakAsync(announcement);
                
                // Log for debugging
                System.Diagnostics.Debug.WriteLine($"TTS: {announcement}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Text-to-Speech error: {ex.Message}");
                // Fallback to balloon notification if TTS fails
                ShowBalloonNotification(title, message);
            }
        });
    }

    private string CreateTTSAnnouncement(string title, string message)
    {
        var cleanTitle = CleanTextForTTS(title);
        var cleanMessage = CleanTextForTTS(message);
        
        // Create natural-sounding announcement
        var announcement = "Reminder: ";
        
        if (!string.IsNullOrWhiteSpace(cleanTitle))
        {
            announcement += cleanTitle;
        }
        
        if (!string.IsNullOrWhiteSpace(cleanMessage))
        {
            if (!string.IsNullOrWhiteSpace(cleanTitle))
            {
                announcement += ". ";
            }
            announcement += cleanMessage;
        }
        
        // Ensure we have something to say
        if (announcement == "Reminder: ")
        {
            announcement = "Reminder notification triggered";
        }
        
        return announcement;
    }

    private string CleanTextForTTS(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
            
        // Remove or replace characters that don't speak well
        var cleaned = text
            .Replace("&", " and ")
            .Replace("@", " at ")
            .Replace("#", " number ")
            .Replace("$", " dollar ")
            .Replace("%", " percent ")
            .Replace("_", " ")
            .Replace("-", " ")
            .Replace("+", " plus ")
            .Replace("=", " equals ")
            .Replace("*", " ")
            .Replace("/", " slash ")
            .Replace("\\", " ")
            .Replace("|", " ")
            .Replace(":", ". ")
            .Replace(";", ". ")
            .Replace("  ", " ") // Remove double spaces
            .Trim();
            
        // Limit length to avoid very long announcements
        if (cleaned.Length > 100)
        {
            cleaned = cleaned.Substring(0, 97) + "...";
        }
        
        return cleaned;
    }

    public void Dispose()
    {
        _speechSynthesizer?.Dispose();
    }
}