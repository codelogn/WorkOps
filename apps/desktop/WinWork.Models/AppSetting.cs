namespace WinWork.Models;

/// <summary>
/// App-specific settings that override global defaults.
/// Settings cascade: App Setting -> Global Setting -> Built-in Default
/// </summary>
public class AppSetting
{
    public int Id { get; set; }
    
    /// <summary>
    /// Foreign key to the App this setting belongs to
    /// </summary>
    public int AppId { get; set; }
    
    /// <summary>
    /// Key for the setting (same keys as AppSettings for overrides)
    /// </summary>
    public string Key { get; set; } = string.Empty;
    
    /// <summary>
    /// Value for the setting
    /// </summary>
    public string Value { get; set; } = string.Empty;
    
    /// <summary>
    /// Last modified timestamp
    /// </summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    
    /// <summary>
    /// Navigation property to the parent App
    /// </summary>
    public virtual App? App { get; set; }
}
