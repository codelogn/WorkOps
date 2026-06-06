using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WinWork.Models;

/// <summary>
/// Stores a version snapshot of a ComponentInstance.
/// Each modification creates a new version for audit trail and rollback.
/// </summary>
public class InstanceVersion
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    /// <summary>
    /// Reference to the parent ComponentInstance.
    /// </summary>
    [Required]
    public int ComponentInstanceId { get; set; }

    /// <summary>
    /// Version number (1, 2, 3, ...). Matches ComponentInstance.Version at time of snapshot.
    /// </summary>
    public int VersionNumber { get; set; }

    /// <summary>
    /// Configuration JSON snapshot at this version.
    /// </summary>
    [Required]
    public string Configuration { get; set; } = "{}";

    /// <summary>
    /// Optional change description.
    /// </summary>
    [MaxLength(500)]
    public string? ChangeNotes { get; set; }

    /// <summary>
    /// Timestamp when this version was created.
    /// </summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation property
    public virtual ComponentInstance ComponentInstance { get; set; } = null!;
}
