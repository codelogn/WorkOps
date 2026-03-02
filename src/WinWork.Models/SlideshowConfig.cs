using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinWork.Models;

/// <summary>
/// Layout options for Slideshow panels
/// </summary>
public enum SlideshowLayout
{
    /// <summary>Single full-screen WebView panel</summary>
    FullScreen = 0,
    
    /// <summary>Two panels side by side (left | right)</summary>
    TwoColumns = 1,
    
    /// <summary>Two panels stacked (top / bottom)</summary>
    TwoRows = 2,
    
    /// <summary>Four panels in a 2×2 grid</summary>
    FourSquares = 3
}

/// <summary>
/// Transition animation effects for Slideshow page cycling
/// </summary>
public enum SlideTransition
{
    /// <summary>No animation, instant switch</summary>
    None = 0,

    /// <summary>Cross-fade between pages</summary>
    Fade = 1,

    /// <summary>New page slides in from the right</summary>
    SlideLeft = 2,

    /// <summary>New page slides in from the left</summary>
    SlideRight = 3,

    /// <summary>New page slides in from the bottom</summary>
    SlideUp = 4,

    /// <summary>New page slides in from the top</summary>
    SlideDown = 5
}

/// <summary>
/// Configuration for a single panel in a Slideshow layout.
/// Each panel has its own ordered URL list and refresh interval.
/// </summary>
public class SlideshowPanelConfig
{
    /// <summary>Ordered list of URLs to cycle through</summary>
    [JsonPropertyName("urls")]
    public List<string> Urls { get; set; } = new();
    
    /// <summary>Refresh interval in seconds (how long each URL is displayed)</summary>
    [JsonPropertyName("refreshIntervalSeconds")]
    public int RefreshIntervalSeconds { get; set; } = 30;

    /// <summary>The transition animation effect when cycling between URLs in this panel</summary>
    [JsonPropertyName("transitionEffect")]
    public SlideTransition TransitionEffect { get; set; } = SlideTransition.None;
}

/// <summary>
/// Full slideshow configuration stored as JSON on the Link entity.
/// Contains the layout choice and per-panel URL lists with intervals.
/// </summary>
public class SlideshowConfig
{
    /// <summary>The layout arrangement of WebView panels</summary>
    [JsonPropertyName("layout")]
    public SlideshowLayout Layout { get; set; } = SlideshowLayout.FullScreen;

    /// <summary>Configuration for each panel (1, 2, or 4 depending on layout)</summary>
    [JsonPropertyName("panels")]
    public List<SlideshowPanelConfig> Panels { get; set; } = new();

    /// <summary>
    /// Returns the number of panels required for the current layout
    /// </summary>
    [JsonIgnore]
    public int RequiredPanelCount => Layout switch
    {
        SlideshowLayout.FullScreen => 1,
        SlideshowLayout.TwoColumns => 2,
        SlideshowLayout.TwoRows => 2,
        SlideshowLayout.FourSquares => 4,
        _ => 1
    };

    /// <summary>
    /// Serialize this config to a JSON string for storage
    /// </summary>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, new JsonSerializerOptions 
        { 
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
    }

    /// <summary>
    /// Deserialize a JSON string to a SlideshowConfig
    /// </summary>
    public static SlideshowConfig? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        
        try
        {
            return JsonSerializer.Deserialize<SlideshowConfig>(json, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Create a default config for the given layout with empty panels
    /// </summary>
    public static SlideshowConfig CreateDefault(SlideshowLayout layout = SlideshowLayout.FullScreen)
    {
        var config = new SlideshowConfig { Layout = layout };
        for (int i = 0; i < config.RequiredPanelCount; i++)
        {
            config.Panels.Add(new SlideshowPanelConfig());
        }
        return config;
    }
}
