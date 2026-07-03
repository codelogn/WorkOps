using System;
using System.ComponentModel.DataAnnotations;

namespace WinWork.Models;

/// <summary>
/// A named point-in-time snapshot of a whiteboard's Excalidraw scene.
/// Allows users to save and restore named versions of their boards.
/// </summary>
public class WhiteboardSnapshot
{
    public int Id { get; set; }

    /// <summary>
    /// The Link this snapshot belongs to (must be LinkType.Whiteboard).
    /// </summary>
    public int LinkId { get; set; }

    /// <summary>
    /// User-provided name for this snapshot (e.g. "Before brainstorm", "Final v1").
    /// </summary>
    [Required]
    [MaxLength(255)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The full Excalidraw scene JSON at the time the snapshot was taken.
    /// </summary>
    [Required]
    public string SceneJson { get; set; } = "{}";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation property
    public virtual Link? Link { get; set; }
}
