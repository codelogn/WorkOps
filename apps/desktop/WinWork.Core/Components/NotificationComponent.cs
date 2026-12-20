using System;
using System.Collections.Generic;
using System.Media;
using System.Net;
using System.Net.Mail;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component for showing notifications/toasts with support for email, telegram, and sound
/// </summary>
public class NotificationComponent : IAppComponent
{
    private readonly IToastService _toastService;
    private static readonly HttpClient _httpClient = new HttpClient();

    public NotificationComponent(IToastService toastService)
    {
        _toastService = toastService ?? throw new ArgumentNullException(nameof(toastService));
    }

    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var config = JsonSerializer.Deserialize<NotificationConfig>(configuration, options);
        if (config == null)
            throw new InvalidOperationException("Invalid Notification configuration");

        // Replace variables in title and message
        var title = ReplaceVariables(config.Title, inputs);
        var message = ReplaceVariables(config.Message, inputs);

        var outputs = new Dictionary<string, object>
        {
            { "Title", title },
            { "Message", message }
        };

        try
        {
            // Handle different notification types
            var notificationType = config.Type?.ToLower() ?? "toast";

            switch (notificationType)
            {
                case "toast":
                    _toastService.ShowReminder(title, message);
                    outputs["Shown"] = true;
                    break;

                case "email":
                    await SendEmailAsync(config, title, message);
                    outputs["EmailSent"] = true;
                    break;

                case "telegram":
                    await SendTelegramAsync(config, title, message, cancellationToken);
                    outputs["TelegramSent"] = true;
                    break;

                case "sound":
                    PlaySound(config.SoundPath);
                    outputs["SoundPlayed"] = true;
                    break;

                case "all":
                    _toastService.ShowReminder(title, message);
                    if (!string.IsNullOrEmpty(config.EmailTo))
                        await SendEmailAsync(config, title, message);
                    if (!string.IsNullOrEmpty(config.TelegramBotToken))
                        await SendTelegramAsync(config, title, message, cancellationToken);
                    if (!string.IsNullOrEmpty(config.SoundPath))
                        PlaySound(config.SoundPath);
                    outputs["Shown"] = true;
                    break;

                default:
                    _toastService.ShowReminder(title, message);
                    outputs["Shown"] = true;
                    break;
            }

            outputs["Success"] = true;
        }
        catch (Exception ex)
        {
            outputs["Success"] = false;
            outputs["Error"] = ex.Message;
        }

        return outputs;
    }

    private async Task SendEmailAsync(NotificationConfig config, string title, string message)
    {
        if (string.IsNullOrEmpty(config.EmailTo) || string.IsNullOrEmpty(config.SmtpHost))
            throw new InvalidOperationException("Email configuration is incomplete");

        using var client = new SmtpClient(config.SmtpHost, config.SmtpPort)
        {
            EnableSsl = config.SmtpUseSsl,
            Credentials = new NetworkCredential(config.SmtpUsername, config.SmtpPassword)
        };

        var mailMessage = new MailMessage
        {
            From = new MailAddress(config.SmtpUsername ?? config.EmailTo),
            Subject = title,
            Body = message,
            IsBodyHtml = false
        };

        mailMessage.To.Add(config.EmailTo);

        await client.SendMailAsync(mailMessage);
    }

    private async Task SendTelegramAsync(NotificationConfig config, string title, string message, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(config.TelegramBotToken) || string.IsNullOrEmpty(config.TelegramChatId))
            throw new InvalidOperationException("Telegram configuration is incomplete");

        var text = $"*{title}*\n\n{message}";
        var url = $"https://api.telegram.org/bot{config.TelegramBotToken}/sendMessage";

        var payload = new
        {
            chat_id = config.TelegramChatId,
            text = text,
            parse_mode = "Markdown"
        };

        var content = new StringContent(JsonSerializer.Serialize(payload), System.Text.Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync(url, content, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private void PlaySound(string? soundPath)
    {
#if WINDOWS
        if (string.IsNullOrEmpty(soundPath))
        {
            SystemSounds.Beep.Play();
            return;
        }

        try
        {
            using var player = new SoundPlayer(soundPath);
            player.Play();
        }
        catch
        {
            SystemSounds.Beep.Play();
        }
    
#else
        throw new PlatformNotSupportedException("Sound playback requires a host implementation.");
#endif
    }

    private string ReplaceVariables(string text, Dictionary<string, object> variables)
    {
        if (string.IsNullOrWhiteSpace(text))
            return text;

        foreach (var kvp in variables)
        {
            var placeholder = $"{{{{{kvp.Key}}}}}";
            text = text.Replace(placeholder, kvp.Value?.ToString() ?? string.Empty);
        }
        
        return text;
    }
}

public class NotificationConfig
{
    public string Title { get; set; } = "Notification";
    public string Message { get; set; } = string.Empty;
    public string Type { get; set; } = "toast"; // toast, email, telegram, sound, all
    
    // Email settings
    public string? EmailTo { get; set; }
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    public bool SmtpUseSsl { get; set; } = true;
    public string? SmtpUsername { get; set; }
    public string? SmtpPassword { get; set; }
    
    // Telegram settings
    public string? TelegramBotToken { get; set; }
    public string? TelegramChatId { get; set; }
    
    // Sound settings
    public string? SoundPath { get; set; }
}
