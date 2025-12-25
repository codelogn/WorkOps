using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WinWork.Models;

/// <summary>
/// Stores a published version snapshot of an App workflow.
/// Each publish creates a new version with the complete workflow JSON.
/// </summary>
public class AppVersion
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    /// <summary>
    /// Reference to the parent App.
    /// </summary>
    [Required]
    public int AppId { get; set; }

    /// <summary>
    /// Version number (1, 2, 3, ...). Auto-incremented per App.
    /// </summary>
    public int VersionNumber { get; set; }

    /// <summary>
    /// Complete workflow snapshot as JSON (nodes, edges, configurations).
    /// </summary>
    [Required]
    public string WorkflowJson { get; set; } = "{}";

    /// <summary>
    /// Optional release notes or change description.
    /// </summary>
    [MaxLength(1000)]
    public string? ReleaseNotes { get; set; }

    /// <summary>
    /// Whether this version is the currently active/published version.
    /// Only one version per App should be active at a time.
    /// </summary>
    public bool IsActive { get; set; } = false;

    /// <summary>
    /// User who published this version (for future multi-user support).
    /// </summary>
    [MaxLength(200)]
    public string? PublishedBy { get; set; }

    /// <summary>
    /// Timestamp when this version was published.
    /// </summary>
    public DateTime PublishedAt { get; set; } = DateTime.UtcNow;

    // Navigation property
    public virtual App App { get; set; } = null!;
}
