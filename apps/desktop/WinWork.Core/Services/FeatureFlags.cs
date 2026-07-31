using WinWork.Core.Utils;

namespace WinWork.Core.Services;

/// <summary>
/// The single registry of every gate-able feature — mirrors how <c>LinkTypeProvider</c> centralizes
/// link-type metadata in one place rather than scattering it. See
/// docs/ms-store/FEATURE_FLAGS.md for the full design and rationale.
///
/// Add a row here whenever a new flag is introduced; keep <c>docs/ms-store/FEATURE_FLAGS.md</c>'s
/// candidate table in sync so the doc and the code never quietly drift apart.
/// </summary>
public static class FeatureFlags
{
    /// <summary>
    /// The Apps Management workflow-automation designer. Hidden (Experimental) while it's still
    /// hardening — not yet a Free/Pro decision, so MinEdition is Free for now; revisit once
    /// docs/ms-store/FEATURE_TIERS.md is finalized.
    /// </summary>
    public const string AppsAutomation = "Apps.WorkflowDesigner";

    /// <summary>
    /// Gates the "Remote API" and "Sync & Conflicts" Settings nav tags (SettingsWindow.xaml
    /// Tags "RemoteApi"/"SyncConflicts") and the Remote Only / Local + Sync storage modes they
    /// configure. One flag for both — Sync & Conflicts no-ops outside StorageMode.LocalWithSync,
    /// and only Remote API's page can set that mode, so they're one feature, two nav entries.
    /// </summary>
    public const string RemoteApiSync = "Sync.RemoteAndHybrid";

    /// <summary>Gates the "AiChat" Settings nav tag and MainWindow's SidebarAiChatBtn.</summary>
    public const string AiChat = "Ai.Chat";

    /// <summary>
    /// Gates the "McpServer" Settings nav tag — the standalone MCP server for external AI-agent
    /// integration. Distinct from <see cref="AiChat"/>'s optional in-app "McpBridge" mode, which
    /// is unreachable in Free regardless of this flag since the AiChat page itself is gated.
    /// </summary>
    public const string McpServer = "Mcp.Server";

    public static IReadOnlyList<FeatureFlagDefinition> All { get; } = new[]
    {
        new FeatureFlagDefinition(AppsAutomation, "Apps Management", FeatureMaturity.Experimental, FeatureEdition.Free),
        new FeatureFlagDefinition(RemoteApiSync, "Remote API & Sync", FeatureMaturity.Stable, FeatureEdition.Pro),
        new FeatureFlagDefinition(AiChat, "AI Chat", FeatureMaturity.Stable, FeatureEdition.Pro),
        new FeatureFlagDefinition(McpServer, "MCP Server", FeatureMaturity.Stable, FeatureEdition.Pro),
    };
}
