using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WinWork.Models
{
    /// <summary>
    /// Represents a reusable, pre-configured component instance that can be shared across multiple workflows.
    /// Similar to saved templates in Langflow or Power Automate.
    /// </summary>
    public class ComponentInstance
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        /// <summary>
        /// Reference to the base component type (e.g., HttpRequest, EmailSend).
        /// </summary>
        [Required]
        public int ComponentTypeId { get; set; }

        /// <summary>
        /// Unique name for this instance (e.g., "Get Google News", "Send Admin Email").
        /// </summary>
        [Required]
        [MaxLength(200)]
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Optional description of what this instance does.
        /// </summary>
        [MaxLength(500)]
        public string? Description { get; set; }

        /// <summary>
        /// Pre-configured settings stored as JSON.
        /// When an AppStep references this instance, it uses this configuration.
        /// </summary>
        [Required]
        public string Configuration { get; set; } = "{}";

        /// <summary>
        /// Custom icon/emoji for this instance (e.g., "📰", "📧").
        /// </summary>
        [MaxLength(10)]
        public string? Icon { get; set; }

        /// <summary>
        /// Custom color for visual distinction (hex color code).
        /// </summary>
        [MaxLength(20)]
        public string? Color { get; set; }

        /// <summary>
        /// Version number incremented on each modification.
        /// Used for tracking changes and future version history/audit trail.
        /// </summary>
        public int Version { get; set; } = 1;

        /// <summary>
        /// Timestamp when this instance was created.
        /// </summary>
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Timestamp of last modification.
        /// Updated whenever configuration changes.
        /// </summary>
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        // Navigation properties
        public virtual ComponentType? ComponentType { get; set; }
        public virtual ICollection<AppStep> AppSteps { get; set; } = new List<AppStep>();
        public virtual ICollection<InstanceVersion> VersionHistory { get; set; } = new List<InstanceVersion>();
    }
}
