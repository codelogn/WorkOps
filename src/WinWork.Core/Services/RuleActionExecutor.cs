using System.Diagnostics;
using System.Media;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

public class RuleActionExecutor : IRuleActionExecutor
{
    private readonly IToastService _toastService;
    private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(15) };

    public event EventHandler<ScreenFlashEventArgs>? ScreenFlashRequested;

    public RuleActionExecutor(IToastService toastService)
    {
        _toastService = toastService;
    }

    public async Task ExecuteAsync(LinkRuleAction action, Link link, string? content)
    {
        if (!action.IsEnabled)
            return;

        var config = ParseConfig(action.ActionConfigJson);

        try
        {
            switch (action.ActionType)
            {
                case RuleActionType.Toast:
                    _toastService.ShowReminder(
                        Substitute(GetConfig(config, "title", "Rule Matched"), link, content),
                        Substitute(GetConfig(config, "message", "{Name}"), link, content),
                        1); // Windows Toast
                    break;

                case RuleActionType.Balloon:
                    _toastService.ShowReminder(
                        Substitute(GetConfig(config, "title", "Rule Matched"), link, content),
                        Substitute(GetConfig(config, "message", "{Name}"), link, content),
                        0); // Balloon
                    break;

                case RuleActionType.CustomOverlay:
                    _toastService.ShowReminder(
                        Substitute(GetConfig(config, "title", "Rule Matched"), link, content),
                        Substitute(GetConfig(config, "message", "{Name}"), link, content),
                        2); // Custom overlay
                    break;

                case RuleActionType.TextToSpeech:
                    _toastService.ShowReminder(
                        Substitute(GetConfig(config, "title", "Rule Matched"), link, content),
                        Substitute(GetConfig(config, "message", "{Name}"), link, content),
                        3); // TTS
                    break;

                case RuleActionType.Sound:
                    PlaySound(GetConfig(config, "path", ""));
                    break;

                case RuleActionType.ScreenFlash:
                    var color = GetConfig(config, "color", "#FF0000");
                    var durationMs = int.TryParse(GetConfig(config, "durationMs", "500"), out var d) ? d : 500;
                    ScreenFlashRequested?.Invoke(this, new ScreenFlashEventArgs(color, durationMs));
                    break;

                case RuleActionType.Webhook:
                    await SendWebhookAsync(config, link, content);
                    break;

                case RuleActionType.Email:
                    await SendEmailAsync(config, link, content);
                    break;

                case RuleActionType.Telegram:
                    await SendTelegramAsync(config, link, content);
                    break;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"RuleActionExecutor: Error executing {action.ActionType} for rule {action.LinkRuleId}: {ex.Message}");
        }
    }

    private static void PlaySound(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            SystemSounds.Beep.Play();
            return;
        }

        if (File.Exists(path))
        {
            using var player = new SoundPlayer(path);
            player.Play();
        }
        else
        {
            SystemSounds.Beep.Play();
        }
    }

    private static async Task SendWebhookAsync(Dictionary<string, string> config, Link link, string? content)
    {
        var url = GetConfig(config, "url", "");
        if (string.IsNullOrWhiteSpace(url))
            return;

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "http" && uri.Scheme != "https"))
            return;

        var method = GetConfig(config, "method", "POST").ToUpperInvariant();
        var body = Substitute(GetConfig(config, "body", "{\"name\":\"{Name}\",\"url\":\"{Url}\"}"), link, content);

        var request = new HttpRequestMessage(new HttpMethod(method), uri);
        if (method != "GET")
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        var headerStr = GetConfig(config, "headers", "");
        if (!string.IsNullOrWhiteSpace(headerStr))
        {
            foreach (var line in headerStr.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split(':', 2);
                if (parts.Length == 2)
                    request.Headers.TryAddWithoutValidation(parts[0].Trim(), parts[1].Trim());
            }
        }

        await _httpClient.SendAsync(request);
    }

    private static async Task SendEmailAsync(Dictionary<string, string> config, Link link, string? content)
    {
        var smtpHost = GetConfig(config, "smtpHost", "");
        var to = GetConfig(config, "to", "");
        if (string.IsNullOrWhiteSpace(smtpHost) || string.IsNullOrWhiteSpace(to))
            return;

        var port = int.TryParse(GetConfig(config, "smtpPort", "587"), out var p) ? p : 587;
        var from = GetConfig(config, "from", "winwork@localhost");
        var username = GetConfig(config, "username", "");
        var password = GetConfig(config, "password", "");

        using var client = new SmtpClient(smtpHost, port)
        {
            EnableSsl = true,
            Credentials = !string.IsNullOrEmpty(username)
                ? new NetworkCredential(username, password)
                : null
        };

        var msg = new MailMessage(from, to)
        {
            Subject = Substitute(GetConfig(config, "subject", "WinWork Rule: {Name}"), link, content),
            Body = Substitute(GetConfig(config, "body", "Rule matched for link: {Name}\nURL: {Url}"), link, content)
        };

        await client.SendMailAsync(msg);
    }

    private static async Task SendTelegramAsync(Dictionary<string, string> config, Link link, string? content)
    {
        var botToken = GetConfig(config, "botToken", "");
        var chatId = GetConfig(config, "chatId", "");
        if (string.IsNullOrWhiteSpace(botToken) || string.IsNullOrWhiteSpace(chatId))
            return;

        var text = Substitute(GetConfig(config, "message", "Rule matched: {Name}\n{Url}"), link, content);
        var requestUri = new Uri($"https://api.telegram.org/bot{Uri.EscapeDataString(botToken)}/sendMessage");

        var payload = new { chat_id = chatId, text };
        var jsonContent = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        await _httpClient.PostAsync(requestUri, jsonContent);
    }

    private static string Substitute(string template, Link link, string? content)
    {
        return template
            .Replace("{Name}", link.Name)
            .Replace("{Url}", link.Url ?? "")
            .Replace("{Type}", link.Type.ToString())
            .Replace("{Description}", link.Description ?? "")
            .Replace("{Content}", content ?? "")
            .Replace("{Id}", link.Id.ToString())
            .Replace("{AccessCount}", link.AccessCount.ToString());
    }

    private static Dictionary<string, string> ParseConfig(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                ?? new Dictionary<string, string>();
        }
        catch
        {
            return new Dictionary<string, string>();
        }
    }

    private static string GetConfig(Dictionary<string, string> config, string key, string defaultValue)
    {
        return config.TryGetValue(key, out var value) ? value : defaultValue;
    }
}
