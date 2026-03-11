namespace WinWork.Models;

public class LinkRuleAction
{
    public int Id { get; set; }
    public int LinkRuleId { get; set; }
    public RuleActionType ActionType { get; set; }
    public string ActionConfigJson { get; set; } = "{}";
    public int SortOrder { get; set; }
    public bool IsEnabled { get; set; } = true;

    // Navigation properties
    public virtual LinkRule LinkRule { get; set; } = null!;
}
