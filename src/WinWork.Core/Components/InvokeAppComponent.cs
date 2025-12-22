using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component for invoking another app
/// </summary>
public class InvokeAppComponent : IAppComponent
{
    private readonly IAppService _appService;

    public InvokeAppComponent(IAppService appService)
    {
        _appService = appService ?? throw new ArgumentNullException(nameof(appService));
    }

    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<InvokeAppConfig>(configuration);
        if (config == null)
            throw new InvalidOperationException("Invalid InvokeApp configuration");

        // Build the input variables for the invoked app
        var invokeInputs = new Dictionary<string, object>();
        
        if (!string.IsNullOrWhiteSpace(config.InputMapping))
        {
            // Parse input mapping (format: "sourceVar:targetVar,sourceVar2:targetVar2")
            var mappings = config.InputMapping.Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var mapping in mappings)
            {
                var parts = mapping.Split(':', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2)
                {
                    var sourceVar = parts[0].Trim();
                    var targetVar = parts[1].Trim();
                    
                    if (inputs.ContainsKey(sourceVar))
                    {
                        invokeInputs[targetVar] = inputs[sourceVar];
                    }
                }
            }
        }

        // Execute the app
        var result = await _appService.ExecuteAppAsync(config.AppId, invokeInputs, null, cancellationToken);

        return new Dictionary<string, object>
        {
            { "AppId", config.AppId },
            { "ExecutionId", result.ExecutionLogId },
            { "Status", result.Success ? "Success" : "Failed" },
            { "ExecutedAt", result.StartedAt },
            { "CompletedAt", result.CompletedAt },
            { "ErrorMessage", result.ErrorMessage ?? string.Empty },
            { "Variables", result.Variables }
        };
    }
}

public class InvokeAppConfig
{
    public int AppId { get; set; }
    public string? InputMapping { get; set; } // Format: "sourceVar:targetVar,sourceVar2:targetVar2"
}
