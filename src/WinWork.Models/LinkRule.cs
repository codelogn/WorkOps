namespace WinWork.Models;

public class LinkRule
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsEnabled { get; set; } = true;
    public RuleTriggerEvent TriggerEvent { get; set; } = RuleTriggerEvent.OnOpen;
    public int? LinkId { get; set; }
    public string ConditionsJson { get; set; } = "[]";
    public string ConditionLogic { get; set; } = "AND";
    public int Priority { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public virtual Link? Link { get; set; }
    public virtual ICollection<LinkRuleAction> Actions { get; set; } = new List<LinkRuleAction>();
}
