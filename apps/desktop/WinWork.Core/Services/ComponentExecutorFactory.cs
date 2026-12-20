using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Components;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Services;

/// <summary>
/// Factory that creates component executors based on component type name.
/// </summary>
public class ComponentExecutorFactory : IComponentExecutorFactory
{
    private readonly IServiceProvider _serviceProvider;
    private readonly Dictionary<string, Type> _executorTypes;

    public ComponentExecutorFactory(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        _executorTypes = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
        
        // Register all known component executors
        RegisterDefaultExecutors();
    }

    /// <summary>
    /// Registers the default set of component executors.
    /// </summary>
    private void RegisterDefaultExecutors()
    {
        // Core components
        RegisterExecutor("set_variable", typeof(SetVariableComponent));
        RegisterExecutor("compose", typeof(ComposeComponent));
        RegisterExecutor("condition", typeof(ConditionComponent));
        RegisterExecutor("delay", typeof(DelayComponent));
        RegisterExecutor("http_request", typeof(HttpRequestComponent));
        RegisterExecutor("json_parse", typeof(JsonParseComponent));
        RegisterExecutor("loop", typeof(LoopComponent));
        RegisterExecutor("math_operation", typeof(MathOperationComponent));
        RegisterExecutor("notification", typeof(NotificationComponent));
        RegisterExecutor("show_notification", typeof(NotificationComponent));
        RegisterExecutor("number_input", typeof(NumberInputComponent));
        RegisterExecutor("display_modal", typeof(DisplayModalComponent));
        RegisterExecutor("get_current_datetime", typeof(GetCurrentDateTimeComponent));
        RegisterExecutor("invoke_app", typeof(InvokeAppComponent));
        RegisterExecutor("array_join", typeof(ArrayJoinComponent));
        RegisterExecutor("string_to_upper", typeof(StringToUpperComponent));
        RegisterExecutor("string_to_lower", typeof(StringToLowerComponent));
        RegisterExecutor("string_trim", typeof(StringTrimComponent));
        RegisterExecutor("string_replace", typeof(StringReplaceComponent));
        RegisterExecutor("regex_match", typeof(RegexMatchComponent));
        RegisterExecutor("regex_replace", typeof(RegexReplaceComponent));
        RegisterExecutor("array_map", typeof(ArrayMapComponent));
        RegisterExecutor("array_unique", typeof(ArrayUniqueComponent));
        RegisterExecutor("array_reverse", typeof(ArrayReverseComponent));
        RegisterExecutor("format_date", typeof(FormatDateComponent));
        RegisterExecutor("parse_date", typeof(ParseDateComponent));
        RegisterExecutor("add_duration", typeof(AddDurationComponent));
        RegisterExecutor("get_prop", typeof(GetPropComponent));
        RegisterExecutor("set_prop", typeof(SetPropComponent));
        RegisterExecutor("merge_objects", typeof(MergeObjectsComponent));
        RegisterExecutor("try_catch", typeof(TryCatchComponent));
        RegisterExecutor("validate_schema", typeof(ValidateSchemaComponent));
        RegisterExecutor("read_file", typeof(ReadFileComponent));
        RegisterExecutor("write_file", typeof(WriteFileComponent));
        RegisterExecutor("sql_query", typeof(SqlQueryComponent));
        
        // Components in Services folder
        RegisterExecutor("form", typeof(Services.Components.FormComponent));
        RegisterExecutor("database", typeof(Services.Components.DatabaseComponent));
        RegisterExecutor("web_search", typeof(Services.Components.WebSearchComponent));
#if WINDOWS
        RegisterExecutor("text_to_speech", typeof(Services.Components.TextToSpeechComponent));
#endif
    }

    /// <summary>
    /// Registers an executor type for a component type name.
    /// </summary>
    public void RegisterExecutor(string componentTypeName, Type executorType)
    {
        if (!typeof(IAppComponent).IsAssignableFrom(executorType))
            throw new ArgumentException($"Type {executorType.Name} does not implement IAppComponent", nameof(executorType));

        _executorTypes[componentTypeName] = executorType;
    }

    /// <summary>
    /// Gets an executor instance for the given component type name.
    /// </summary>
    public IAppComponent? GetExecutor(string componentTypeName)
    {
        if (string.IsNullOrEmpty(componentTypeName))
            return null;

        if (!_executorTypes.TryGetValue(componentTypeName, out var executorType))
        {
            // Try to find by partial match (for backwards compatibility)
            foreach (var kvp in _executorTypes)
            {
                if (kvp.Key.Equals(componentTypeName, StringComparison.OrdinalIgnoreCase) ||
                    componentTypeName.EndsWith(kvp.Key, StringComparison.OrdinalIgnoreCase))
                {
                    executorType = kvp.Value;
                    break;
                }
            }
        }

        if (executorType == null)
            return null;

        // Try to resolve from DI container first
        var executor = _serviceProvider.GetService(executorType) as IAppComponent;
        
        // If not registered in DI, try to create directly
        if (executor == null)
        {
            executor = ActivatorUtilities.CreateInstance(_serviceProvider, executorType) as IAppComponent;
        }

        return executor;
    }
}
