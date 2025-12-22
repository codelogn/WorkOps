using System.Speech.Synthesis;
using System.Text.Json;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Services.Components;

public class TextToSpeechComponent : IAppComponent
{
    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<TextToSpeechConfig>(configuration) ?? new TextToSpeechConfig();
        var outputs = new Dictionary<string, object>();

        try
        {
            // Replace variables in text
            var text = ReplaceVariables(config.Text ?? "", inputs);

            if (string.IsNullOrEmpty(text))
            {
                outputs["Success"] = false;
                outputs["Error"] = "Text is required";
                return outputs;
            }

            await Task.Run(() =>
            {
                using var synthesizer = new SpeechSynthesizer();
                
                // Configure voice
                if (!string.IsNullOrEmpty(config.Voice))
                {
                    try
                    {
                        synthesizer.SelectVoice(config.Voice);
                    }
                    catch
                    {
                        // Use default voice if specified voice not found
                    }
                }

                // Configure rate (-10 to 10, default 0)
                synthesizer.Rate = Math.Clamp(config.Rate, -10, 10);

                // Configure volume (0 to 100, default 100)
                synthesizer.Volume = Math.Clamp(config.Volume, 0, 100);

                // Speak the text
                if (config.Async)
                {
                    synthesizer.SpeakAsync(text);
                }
                else
                {
                    synthesizer.Speak(text);
                }
            }, cancellationToken);

            outputs["Success"] = true;
            outputs["Text"] = text;
            outputs["Voice"] = config.Voice ?? "Default";
        }
        catch (Exception ex)
        {
            outputs["Success"] = false;
            outputs["Error"] = ex.Message;
        }

        return outputs;
    }

    private string ReplaceVariables(string text, Dictionary<string, object> variables)
    {
        foreach (var kvp in variables)
        {
            text = text.Replace($"{{{kvp.Key}}}", kvp.Value?.ToString() ?? "");
        }
        return text;
    }
}

public class TextToSpeechConfig
{
    public string? Text { get; set; }
    public string? Voice { get; set; } // Optional: specific voice name
    public int Rate { get; set; } = 0; // -10 to 10
    public int Volume { get; set; } = 100; // 0 to 100
    public bool Async { get; set; } = false; // Speak asynchronously
}
