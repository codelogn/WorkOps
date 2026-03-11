using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Services;

public class LinkRuleEngine : ILinkRuleEngine
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IContentFetcher _contentFetcher;
    private readonly IRuleActionExecutor _actionExecutor;
    private readonly RuleConditionEvaluator _conditionEvaluator = new();

    public event EventHandler<ScreenFlashEventArgs>? ScreenFlashRequested;

    public LinkRuleEngine(
        IServiceScopeFactory scopeFactory,
        IContentFetcher contentFetcher,
        IRuleActionExecutor actionExecutor)
    {
        _scopeFactory = scopeFactory;
        _contentFetcher = contentFetcher;
        _actionExecutor = actionExecutor;

        // Bubble up ScreenFlash events from action executor
        _actionExecutor.ScreenFlashRequested += (s, e) => ScreenFlashRequested?.Invoke(this, e);
    }

    public async Task EvaluateAsync(Link link, RuleTriggerEvent triggerEvent)
    {
        try
        {
            IEnumerable<LinkRule> rules;
            using (var scope = _scopeFactory.CreateScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<ILinkRuleRepository>();
                rules = await repository.GetEnabledByLinkAndTriggerAsync(link.Id, triggerEvent);
            }

            if (!rules.Any())
                return;

            // Fetch content once if the link type supports it
            string? content = null;
            if (_contentFetcher.CanFetch(link.Type))
            {
                content = await _contentFetcher.FetchAsync(link);
            }

            // Evaluate each rule and execute actions for matching rules
            foreach (var rule in rules)
            {
                if (_conditionEvaluator.Evaluate(rule, link, content))
                {
                    Debug.WriteLine($"LinkRuleEngine: Rule '{rule.Name}' (ID={rule.Id}) matched for link '{link.Name}'");

                    foreach (var action in rule.Actions.Where(a => a.IsEnabled).OrderBy(a => a.SortOrder))
                    {
                        await _actionExecutor.ExecuteAsync(action, link, content);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"LinkRuleEngine.EvaluateAsync error: {ex.Message}");
        }
    }
}
