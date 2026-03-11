using System.Diagnostics;
using System.Media;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Evaluates Event Automation configs: fetches source data, checks conditions, runs actions.
/// </summary>
public class EventAutomationEvaluator
{
    private readonly IToastService _toastService;
    private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(30) };

    public EventAutomationEvaluator(IToastService toastService)
    {
        _toastService = toastService;
    }

    /// <summary>
    /// Evaluate an Event Automation link: fetch source, check conditions, execute actions.
    /// </summary>
    public async Task EvaluateAsync(Link link)
    {
        if (string.IsNullOrWhiteSpace(link.EventAutomationConfigJson))
            return;

        var config = EventAutomationConfig.FromJson(link.EventAutomationConfigJson);
        if (config == null)
            return;

        try
        {
            // 1. Fetch all source data (multi-source, alias-namespaced)
            var data = await FetchAllSourcesAsync(config.Sources);

            // 2. Evaluate conditions against merged data
            if (config.Conditions.Count > 0 && !EvaluateConditions(config, data))
            {
                Debug.WriteLine($"[EventAutomation] Conditions not met for '{link.Name}'");
                return;
            }

            Debug.WriteLine($"[EventAutomation] Conditions met for '{link.Name}', executing {config.Actions.Count} action(s)");

            // 3. Execute actions
            foreach (var action in config.Actions)
            {
                await ExecuteActionAsync(action, link, data);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[EventAutomation] Error evaluating '{link.Name}': {ex.Message}");
        }
    }

    // ─── Source Data Fetching ──────────────────────────────────────

    /// <summary>
    /// Fetches data from all configured sources and merges into one dictionary.
    /// Keys are prefixed with "{alias}." so conditions can target specific sources.
    /// For single-source configs, unprefixed keys are also added for backward compat.
    /// </summary>
    private async Task<Dictionary<string, string>> FetchAllSourcesAsync(List<EventSource> sources)
    {
        var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (sources.Count == 0)
            return merged;

        foreach (var source in sources)
        {
            var sourceData = await FetchSourceDataAsync(source);

            // Add alias-prefixed keys (e.g., "site1.content", "site2.statusCode")
            foreach (var kvp in sourceData)
            {
                merged[$"{source.Alias}.{kvp.Key}"] = kvp.Value;
            }

            // For single-source backward compat, also add unprefixed keys
            if (sources.Count == 1)
            {
                foreach (var kvp in sourceData)
                {
                    merged[kvp.Key] = kvp.Value;
                }
            }
        }

        return merged;
    }

    private async Task<Dictionary<string, string>> FetchSourceDataAsync(EventSource source)
    {
        var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            switch (source.SourceType)
            {
                case EventSourceType.Web:
                    await FetchWebDataAsync(source.WebConfig ?? new WebEventConfig(), data);
                    break;
                case EventSourceType.FileSystem:
                    FetchFileSystemData(source.FileSystemConfig ?? new FileSystemEventConfig(), data);
                    break;
                case EventSourceType.Time:
                    FetchTimeData(source.TimeConfig ?? new TimeEventConfig(), data);
                    break;
                case EventSourceType.OS:
                    await FetchOSDataAsync(source.OsConfig ?? new OSEventConfig(), data);
                    break;
                case EventSourceType.Network:
                    await FetchNetworkDataAsync(source.NetworkConfig ?? new NetworkEventConfig(), data);
                    break;
                case EventSourceType.Audio:
                    data["level"] = "0";
                    data["status"] = "unsupported";
                    break;
            }
        }
        catch (Exception ex)
        {
            data["error"] = ex.Message;
            Debug.WriteLine($"[EventAutomation] Source '{source.Alias}' fetch error: {ex.Message}");
        }

        return data;
    }

    private async Task FetchWebDataAsync(WebEventConfig wc, Dictionary<string, string> data)
    {
        if (string.IsNullOrWhiteSpace(wc.Url))
            return;

        if (!Uri.TryCreate(wc.Url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "http" && uri.Scheme != "https"))
            return;

        var request = new HttpRequestMessage(new HttpMethod(wc.Method), uri);
        foreach (var h in wc.Headers)
            request.Headers.TryAddWithoutValidation(h.Key, h.Value);

        if (wc.Method is "POST" or "PUT" && !string.IsNullOrEmpty(wc.Body))
            request.Content = new StringContent(wc.Body, Encoding.UTF8, "application/json");

        var response = await _httpClient.SendAsync(request);
        data["statusCode"] = ((int)response.StatusCode).ToString();
        data["status"] = response.StatusCode.ToString();

        var content = await response.Content.ReadAsStringAsync();
        data["content"] = content;
        data["contentLength"] = content.Length.ToString();

        // Extract specific field from JSON if configured
        if (!string.IsNullOrWhiteSpace(wc.ExtractField))
        {
            try
            {
                using var doc = JsonDocument.Parse(content);
                if (doc.RootElement.TryGetProperty(wc.ExtractField, out var prop))
                    data["extractedValue"] = prop.ToString();
            }
            catch { /* not JSON or field not found */ }
        }
    }

    private void FetchFileSystemData(FileSystemEventConfig fc, Dictionary<string, string> data)
    {
        if (string.IsNullOrWhiteSpace(fc.Path))
            return;

        if (File.Exists(fc.Path))
        {
            var info = new FileInfo(fc.Path);
            data["exists"] = "true";
            data["size"] = info.Length.ToString();
            data["lastModified"] = info.LastWriteTimeUtc.ToString("O");
            data["name"] = info.Name;
            if (fc.ReadContent && info.Length < 1_000_000) // limit to 1MB
                data["content"] = File.ReadAllText(fc.Path);
        }
        else if (Directory.Exists(fc.Path))
        {
            var dir = new DirectoryInfo(fc.Path);
            var searchOption = fc.WatchSubdirectories ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            var files = dir.GetFiles(fc.FileFilter, searchOption);
            data["exists"] = "true";
            data["fileCount"] = files.Length.ToString();
            data["totalSize"] = files.Sum(f => f.Length).ToString();
            if (files.Length > 0)
            {
                data["newestFile"] = files.OrderByDescending(f => f.LastWriteTimeUtc).First().Name;
                data["lastModified"] = files.Max(f => f.LastWriteTimeUtc).ToString("O");
            }
        }
        else
        {
            data["exists"] = "false";
        }
    }

    private void FetchTimeData(TimeEventConfig tc, Dictionary<string, string> data)
    {
        data["now"] = DateTime.UtcNow.ToString("O");
        data["localTime"] = DateTime.Now.ToString("O");
        data["dayOfWeek"] = DateTime.Now.DayOfWeek.ToString();
        data["hour"] = DateTime.Now.Hour.ToString();
        if (!string.IsNullOrWhiteSpace(tc.Payload))
            data["payload"] = tc.Payload;
    }

    private async Task FetchOSDataAsync(OSEventConfig oc, Dictionary<string, string> data)
    {
        switch (oc.Metric)
        {
            case "BatteryLevel":
                try
                {
                    var psi = new ProcessStartInfo("cmd.exe", "/c WMIC PATH Win32_Battery Get EstimatedChargeRemaining /value")
                    {
                        RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true
                    };
                    using var batProc = Process.Start(psi);
                    if (batProc != null)
                    {
                        var output = await batProc.StandardOutput.ReadToEndAsync();
                        await batProc.WaitForExitAsync();
                        var match = Regex.Match(output, @"EstimatedChargeRemaining=(\d+)");
                        data["value"] = match.Success ? match.Groups[1].Value : "0";
                    }
                }
                catch { data["value"] = "0"; }
                break;
            case "CpuUsage":
                // Quick snapshot via PerformanceCounter (takes ~1s)
                using (var cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total"))
                {
                    cpuCounter.NextValue(); // first call always returns 0
                    await Task.Delay(500);
                    data["value"] = ((int)cpuCounter.NextValue()).ToString();
                }
                break;
            case "MemoryUsage":
                var gcInfo = GC.GetGCMemoryInfo();
                var totalMem = gcInfo.TotalAvailableMemoryBytes;
                var usedMem = totalMem - gcInfo.HighMemoryLoadThresholdBytes;
                data["totalMB"] = (totalMem / (1024 * 1024)).ToString();
                data["value"] = ((int)(100.0 * (totalMem - GC.GetTotalMemory(false)) / totalMem)).ToString();
                break;
            case "DiskSpace":
                var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
                data["totalGB"] = (drive.TotalSize / (1024L * 1024 * 1024)).ToString();
                data["freeGB"] = (drive.AvailableFreeSpace / (1024L * 1024 * 1024)).ToString();
                data["value"] = ((int)(100.0 * (drive.TotalSize - drive.AvailableFreeSpace) / drive.TotalSize)).ToString();
                break;
            case "Custom":
                if (!string.IsNullOrWhiteSpace(oc.CustomCommand))
                {
                    var psi = new ProcessStartInfo("cmd.exe", $"/c {oc.CustomCommand}")
                    {
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using var proc = Process.Start(psi);
                    if (proc != null)
                    {
                        var output = await proc.StandardOutput.ReadToEndAsync();
                        await proc.WaitForExitAsync();
                        data["value"] = output.Trim();
                        data["exitCode"] = proc.ExitCode.ToString();
                    }
                }
                break;
        }
    }

    private async Task FetchNetworkDataAsync(NetworkEventConfig nc, Dictionary<string, string> data)
    {
        if (string.IsNullOrWhiteSpace(nc.Host))
            return;

        switch (nc.CheckType)
        {
            case "Ping":
                using (var ping = new System.Net.NetworkInformation.Ping())
                {
                    try
                    {
                        var reply = await ping.SendPingAsync(nc.Host, 5000);
                        data["status"] = reply.Status.ToString();
                        data["roundtrip"] = reply.RoundtripTime.ToString();
                        data["reachable"] = (reply.Status == System.Net.NetworkInformation.IPStatus.Success).ToString();
                    }
                    catch
                    {
                        data["reachable"] = "false";
                        data["status"] = "Error";
                    }
                }
                break;
            case "HttpStatus":
                try
                {
                    var scheme = nc.Host.StartsWith("http") ? "" : "https://";
                    var portPart = nc.Port.HasValue ? $":{nc.Port}" : "";

                    if (!Uri.TryCreate($"{scheme}{nc.Host}{portPart}", UriKind.Absolute, out var httpUri) ||
                        (httpUri.Scheme != "http" && httpUri.Scheme != "https"))
                        return;

                    var resp = await _httpClient.GetAsync(httpUri);
                    data["statusCode"] = ((int)resp.StatusCode).ToString();
                    data["status"] = resp.StatusCode.ToString();
                    if (nc.ExpectedStatusCode.HasValue)
                        data["matches"] = ((int)resp.StatusCode == nc.ExpectedStatusCode.Value).ToString();
                }
                catch (Exception ex)
                {
                    data["statusCode"] = "0";
                    data["status"] = ex.Message;
                    data["matches"] = "false";
                }
                break;
            case "TcpConnect":
                try
                {
                    using var tcp = new System.Net.Sockets.TcpClient();
                    var connectTask = tcp.ConnectAsync(nc.Host, nc.Port ?? 80);
                    var completed = await Task.WhenAny(connectTask, Task.Delay(5000)) == connectTask;
                    data["connected"] = (completed && tcp.Connected).ToString();
                }
                catch
                {
                    data["connected"] = "false";
                }
                break;
        }
    }

    // ─── Condition Evaluation ──────────────────────────────────────

    private bool EvaluateConditions(EventAutomationConfig config, Dictionary<string, string> data)
    {
        if (config.Conditions.Count == 0) return true;

        if (config.ConditionLogic == ConditionLogic.And)
            return config.Conditions.All(c => EvaluateCondition(c, data));
        else
            return config.Conditions.Any(c => EvaluateCondition(c, data));
    }

    private bool EvaluateCondition(EventCondition cond, Dictionary<string, string> data)
    {
        if (!data.TryGetValue(cond.Field, out var actual))
            actual = "";

        var expected = cond.Value;

        return cond.Operator switch
        {
            ConditionOperator.Contains => actual.Contains(expected, StringComparison.OrdinalIgnoreCase),
            ConditionOperator.NotContains => !actual.Contains(expected, StringComparison.OrdinalIgnoreCase),
            ConditionOperator.Equals => string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase),
            ConditionOperator.NotEquals => !string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase),
            ConditionOperator.StartsWith => actual.StartsWith(expected, StringComparison.OrdinalIgnoreCase),
            ConditionOperator.EndsWith => actual.EndsWith(expected, StringComparison.OrdinalIgnoreCase),
            ConditionOperator.GreaterThan => double.TryParse(actual, out var a) && double.TryParse(expected, out var b) && a > b,
            ConditionOperator.LessThan => double.TryParse(actual, out var a2) && double.TryParse(expected, out var b2) && a2 < b2,
            ConditionOperator.GreaterOrEqual => double.TryParse(actual, out var a3) && double.TryParse(expected, out var b3) && a3 >= b3,
            ConditionOperator.LessOrEqual => double.TryParse(actual, out var a4) && double.TryParse(expected, out var b4) && a4 <= b4,
            ConditionOperator.Matches => Regex.IsMatch(actual, expected, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2)),
            ConditionOperator.Exists => !string.IsNullOrWhiteSpace(actual),
            ConditionOperator.NotExists => string.IsNullOrWhiteSpace(actual),
            ConditionOperator.Changed => false, // Changed detection requires state tracking
            _ => false
        };
    }

    // ─── Action Execution ──────────────────────────────────────────

    private async Task ExecuteActionAsync(EventAction action, Link link, Dictionary<string, string> data)
    {
        try
        {
            switch (action.Type)
            {
                case EventActionType.Toast:
                    var title = Substitute(action.Config.GetValueOrDefault("title", "Event Automation"), link, data);
                    var message = Substitute(action.Config.GetValueOrDefault("message", "Event triggered for {Name}"), link, data);
                    _toastService.ShowReminder(title, message, 1);
                    break;

                case EventActionType.Email:
                    await SendEmailAsync(action.Config, link, data);
                    break;

                case EventActionType.TextToSpeech:
                    var ttsText = Substitute(action.Config.GetValueOrDefault("text", "Event triggered for {Name}"), link, data);
                    _toastService.ShowReminder("Event Automation", ttsText, 3); // TTS mode
                    break;

                case EventActionType.Popup:
                    var popTitle = Substitute(action.Config.GetValueOrDefault("title", "Event Automation"), link, data);
                    var popMsg = Substitute(action.Config.GetValueOrDefault("message", "Event triggered"), link, data);
                    _toastService.ShowReminder(popTitle, popMsg, 2); // Custom overlay
                    break;

                case EventActionType.Webhook:
                    await SendWebhookAsync(action.Config, link, data);
                    break;

                case EventActionType.AudioAlarm:
                    PlaySound(action.Config.GetValueOrDefault("filePath", ""));
                    break;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[EventAutomation] Action {action.Type} error: {ex.Message}");
        }
    }

    private static string Substitute(string template, Link link, Dictionary<string, string> data)
    {
        var result = template
            .Replace("{Name}", link.Name)
            .Replace("{Url}", link.Url ?? "")
            .Replace("{Description}", link.Description ?? "");

        // Also substitute {key} from source data
        foreach (var kvp in data)
        {
            result = result.Replace($"{{{kvp.Key}}}", kvp.Value);
        }

        return result;
    }

    private async Task SendWebhookAsync(Dictionary<string, string> config, Link link, Dictionary<string, string> data)
    {
        var url = config.GetValueOrDefault("url", "");
        if (string.IsNullOrWhiteSpace(url)) return;

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "http" && uri.Scheme != "https"))
            return;

        var method = config.GetValueOrDefault("method", "POST").ToUpperInvariant();
        var body = Substitute(config.GetValueOrDefault("body", "{}"), link, data);

        var request = new HttpRequestMessage(new HttpMethod(method), uri);
        if (method != "GET")
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        await _httpClient.SendAsync(request);
    }

    private async Task SendEmailAsync(Dictionary<string, string> config, Link link, Dictionary<string, string> data)
    {
        var smtpHost = config.GetValueOrDefault("smtpHost", "");
        var to = config.GetValueOrDefault("to", "");
        if (string.IsNullOrWhiteSpace(smtpHost) || string.IsNullOrWhiteSpace(to)) return;

        var port = int.TryParse(config.GetValueOrDefault("smtpPort", "587"), out var p) ? p : 587;
        var from = config.GetValueOrDefault("from", "winwork@localhost");
        var username = config.GetValueOrDefault("username", "");
        var password = config.GetValueOrDefault("password", "");

        using var client = new SmtpClient(smtpHost, port)
        {
            EnableSsl = true,
            Credentials = !string.IsNullOrEmpty(username) ? new NetworkCredential(username, password) : null
        };

        var msg = new MailMessage(from, to)
        {
            Subject = Substitute(config.GetValueOrDefault("subject", "Event: {Name}"), link, data),
            Body = Substitute(config.GetValueOrDefault("body", "Event triggered for: {Name}"), link, data)
        };

        await client.SendMailAsync(msg);
    }

    private static void PlaySound(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            SystemSounds.Beep.Play();
            return;
        }
        using var player = new SoundPlayer(path);
        player.Play();
    }
}
