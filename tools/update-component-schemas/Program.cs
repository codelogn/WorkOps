using Microsoft.EntityFrameworkCore;
using WinWork.Data;
using WinWork.Models;

// Update component types with proper ConfigSchema (Langflow-style with typed inputs/outputs)
// Also seeds sample component instances

Console.WriteLine("=== Component Schema Update & Instance Seeding Tool ===\n");

var dbPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
    "WinWork", "winwork.db");

if (!File.Exists(dbPath))
{
    Console.WriteLine($"Database not found at: {dbPath}");
    return 1;
}

Console.WriteLine($"Database path: {dbPath}");

var optionsBuilder = new DbContextOptionsBuilder<WinWorkDbContext>();
optionsBuilder.UseSqlite($"Data Source={dbPath}");

using var context = new WinWorkDbContext(optionsBuilder.Options);

// ============================================
// Update Component Type ConfigSchemas
// ============================================
Console.WriteLine("\nUpdating component type schemas...\n");

var componentSchemas = new Dictionary<string, string>
{
    ["http_request"] = @"{
        ""inputs"": [
            { ""name"": ""url_params"", ""label"": ""URL Parameters"", ""type"": ""object"" },
            { ""name"": ""body_data"", ""label"": ""Request Body"", ""type"": ""object"" },
            { ""name"": ""headers"", ""label"": ""Headers"", ""type"": ""object"" }
        ],
        ""outputs"": [
            { ""name"": ""response"", ""label"": ""Response"", ""type"": ""object"" },
            { ""name"": ""body"", ""label"": ""Body"", ""type"": ""string"" },
            { ""name"": ""status_code"", ""label"": ""Status Code"", ""type"": ""number"" },
            { ""name"": ""is_success"", ""label"": ""Success"", ""type"": ""boolean"" }
        ],
        ""settings"": [
            { ""name"": ""url"", ""label"": ""URL"", ""type"": ""string"", ""required"": true },
            { ""name"": ""method"", ""label"": ""Method"", ""type"": ""select"", ""options"": [""GET"", ""POST"", ""PUT"", ""DELETE"", ""PATCH""], ""default"": ""GET"" },
            { ""name"": ""contentType"", ""label"": ""Content Type"", ""type"": ""string"", ""default"": ""application/json"" },
            { ""name"": ""body"", ""label"": ""Request Body"", ""type"": ""textarea"" },
            { ""name"": ""timeout"", ""label"": ""Timeout (ms)"", ""type"": ""number"", ""default"": 30000 }
        ]
    }",
    
    ["display_modal"] = @"{
        ""inputs"": [
            { ""name"": ""data"", ""label"": ""Data"", ""type"": ""any"" },
            { ""name"": ""title_var"", ""label"": ""Title Variable"", ""type"": ""string"" },
            { ""name"": ""message_var"", ""label"": ""Message Variable"", ""type"": ""string"" }
        ],
        ""outputs"": [
            { ""name"": ""clicked"", ""label"": ""Clicked"", ""type"": ""boolean"" },
            { ""name"": ""button"", ""label"": ""Button Pressed"", ""type"": ""string"" }
        ],
        ""settings"": [
            { ""name"": ""title"", ""label"": ""Title"", ""type"": ""string"", ""default"": ""Message"" },
            { ""name"": ""message"", ""label"": ""Message"", ""type"": ""textarea"" },
            { ""name"": ""type"", ""label"": ""Type"", ""type"": ""select"", ""options"": [""info"", ""warning"", ""error"", ""success""], ""default"": ""info"" },
            { ""name"": ""buttons"", ""label"": ""Buttons"", ""type"": ""select"", ""options"": [""ok"", ""okcancel"", ""yesno""], ""default"": ""ok"" },
            { ""name"": ""showData"", ""label"": ""Show Input Data"", ""type"": ""boolean"", ""default"": false }
        ]
    }",
    
    ["show_notification"] = @"{
        ""inputs"": [
            { ""name"": ""title_var"", ""label"": ""Title Variable"", ""type"": ""string"" },
            { ""name"": ""message_var"", ""label"": ""Message Variable"", ""type"": ""string"" }
        ],
        ""outputs"": [
            { ""name"": ""shown"", ""label"": ""Was Shown"", ""type"": ""boolean"" }
        ],
        ""settings"": [
            { ""name"": ""title"", ""label"": ""Title"", ""type"": ""string"", ""required"": true },
            { ""name"": ""message"", ""label"": ""Message"", ""type"": ""textarea"", ""required"": true },
            { ""name"": ""type"", ""label"": ""Type"", ""type"": ""select"", ""options"": [""info"", ""warning"", ""error"", ""success""], ""default"": ""info"" },
            { ""name"": ""duration"", ""label"": ""Duration (seconds)"", ""type"": ""number"", ""default"": 5 }
        ]
    }",
    
    ["condition"] = @"{
        ""inputs"": [
            { ""name"": ""value"", ""label"": ""Value to Check"", ""type"": ""any"" }
        ],
        ""outputs"": [
            { ""name"": ""true"", ""label"": ""True"", ""type"": ""any"" },
            { ""name"": ""false"", ""label"": ""False"", ""type"": ""any"" },
            { ""name"": ""result"", ""label"": ""Result"", ""type"": ""boolean"" }
        ],
        ""settings"": [
            { ""name"": ""variable"", ""label"": ""Variable Name"", ""type"": ""string"", ""required"": true },
            { ""name"": ""operator"", ""label"": ""Operator"", ""type"": ""select"", ""options"": [""equals"", ""notequals"", ""contains"", ""notcontains"", ""startswith"", ""endswith"", ""isempty"", ""isnotempty"", ""greaterthan"", ""lessthan"", ""regex""], ""default"": ""equals"" },
            { ""name"": ""value"", ""label"": ""Compare Value"", ""type"": ""string"" }
        ]
    }",
    
    ["invoke_app"] = @"{
        ""inputs"": [
            { ""name"": ""params"", ""label"": ""Parameters"", ""type"": ""object"" }
        ],
        ""outputs"": [
            { ""name"": ""result"", ""label"": ""Result"", ""type"": ""object"" },
            { ""name"": ""success"", ""label"": ""Success"", ""type"": ""boolean"" }
        ],
        ""settings"": [
            { ""name"": ""appId"", ""label"": ""App to Invoke"", ""type"": ""app_select"", ""required"": true },
            { ""name"": ""waitForCompletion"", ""label"": ""Wait for Completion"", ""type"": ""boolean"", ""default"": true }
        ]
    }",
    
    ["variable_set"] = @"{
        ""inputs"": [
            { ""name"": ""value"", ""label"": ""Value"", ""type"": ""any"" }
        ],
        ""outputs"": [
            { ""name"": ""value"", ""label"": ""Value"", ""type"": ""any"" }
        ],
        ""settings"": [
            { ""name"": ""variableName"", ""label"": ""Variable Name"", ""type"": ""string"", ""required"": true },
            { ""name"": ""value"", ""label"": ""Static Value"", ""type"": ""string"" },
            { ""name"": ""valueType"", ""label"": ""Value Type"", ""type"": ""select"", ""options"": [""string"", ""number"", ""boolean"", ""json""], ""default"": ""string"" }
        ]
    }",
    
    ["wait"] = @"{
        ""inputs"": [
            { ""name"": ""trigger"", ""label"": ""Trigger"", ""type"": ""any"" }
        ],
        ""outputs"": [
            { ""name"": ""completed"", ""label"": ""Completed"", ""type"": ""boolean"" }
        ],
        ""settings"": [
            { ""name"": ""duration"", ""label"": ""Duration (ms)"", ""type"": ""number"", ""default"": 1000, ""required"": true }
        ]
    }",
    
    ["form_input"] = @"{
        ""inputs"": [],
        ""outputs"": [
            { ""name"": ""formData"", ""label"": ""Form Data"", ""type"": ""object"" },
            { ""name"": ""submitted"", ""label"": ""Was Submitted"", ""type"": ""boolean"" }
        ],
        ""settings"": [
            { ""name"": ""title"", ""label"": ""Form Title"", ""type"": ""string"", ""default"": ""Input Form"" },
            { ""name"": ""fields"", ""label"": ""Form Fields"", ""type"": ""json"", ""default"": ""[]"" },
            { ""name"": ""submitLabel"", ""label"": ""Submit Button Label"", ""type"": ""string"", ""default"": ""Submit"" }
        ]
    }"
};

// Update categories to Langflow-style
var categoryUpdates = new Dictionary<string, string>
{
    ["http_request"] = "Web & APIs",
    ["display_modal"] = "Input/Output",
    ["show_notification"] = "Input/Output",
    ["condition"] = "Logic & Flow",
    ["invoke_app"] = "Logic & Flow",
    ["variable_set"] = "Variables",
    ["wait"] = "Logic & Flow",
    ["form_input"] = "Input/Output",
    ["data_transform"] = "Data Processing",
    ["run_command"] = "Utilities"
};

var componentTypes = await context.ComponentTypes.ToListAsync();

foreach (var ct in componentTypes)
{
    bool updated = false;
    
    // Update ConfigSchema
    if (componentSchemas.TryGetValue(ct.Name, out var schema))
    {
        ct.ConfigSchema = schema.Replace("\n", "").Replace("    ", "");
        updated = true;
        Console.WriteLine($"  ✓ Updated schema for '{ct.Name}'");
    }
    
    // Update Category to Langflow-style
    if (categoryUpdates.TryGetValue(ct.Name, out var category))
    {
        ct.Category = category;
        updated = true;
    }
    
    if (updated)
    {
        ct.UpdatedAt = DateTime.UtcNow;
    }
}

// ============================================
// Add new component types
// ============================================
Console.WriteLine("\nAdding new component types...\n");

var existingNames = componentTypes.Select(c => c.Name).ToHashSet();

var newComponentTypes = new List<ComponentType>();

if (!existingNames.Contains("variable_get"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "variable_get",
        Category = "Variables",
        DisplayName = "Get Variable",
        Description = "Get a variable value by name",
        Icon = "📤",
        ConfigSchema = @"{""inputs"":[{""name"":""key"",""label"":""Variable Name"",""type"":""string""}],""outputs"":[{""name"":""value"",""label"":""Value"",""type"":""any""}],""settings"":[{""name"":""variableName"",""label"":""Variable Name"",""type"":""string"",""required"":true}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.VariableGetComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'variable_get' component");
}

if (!existingNames.Contains("text_input"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "text_input",
        Category = "Input/Output",
        DisplayName = "Text Input",
        Description = "Prompt user for text input",
        Icon = "📝",
        ConfigSchema = @"{""inputs"":[],""outputs"":[{""name"":""text"",""label"":""Text"",""type"":""string""},{""name"":""submitted"",""label"":""Was Submitted"",""type"":""boolean""}],""settings"":[{""name"":""prompt"",""label"":""Prompt"",""type"":""string"",""default"":""Enter text:""},{""name"":""placeholder"",""label"":""Placeholder"",""type"":""string""},{""name"":""defaultValue"",""label"":""Default Value"",""type"":""string""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.TextInputComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'text_input' component");
}

if (!existingNames.Contains("number_input"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "number_input",
        Category = "Input/Output",
        DisplayName = "Number Input",
        Description = "Prompt user for a number",
        Icon = "🔢",
        ConfigSchema = @"{""inputs"":[],""outputs"":[{""name"":""number"",""label"":""Number"",""type"":""number""},{""name"":""submitted"",""label"":""Was Submitted"",""type"":""boolean""}],""settings"":[{""name"":""prompt"",""label"":""Prompt"",""type"":""string"",""default"":""Enter number:""},{""name"":""min"",""label"":""Minimum"",""type"":""number""},{""name"":""max"",""label"":""Maximum"",""type"":""number""},{""name"":""defaultValue"",""label"":""Default Value"",""type"":""number""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.NumberInputComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'number_input' component");
}

if (!existingNames.Contains("text_output"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "text_output",
        Category = "Input/Output",
        DisplayName = "Text Output",
        Description = "Display formatted text output",
        Icon = "📄",
        ConfigSchema = @"{""inputs"":[{""name"":""data"",""label"":""Data"",""type"":""any""}],""outputs"":[{""name"":""displayed"",""label"":""Was Displayed"",""type"":""boolean""}],""settings"":[{""name"":""format"",""label"":""Format"",""type"":""select"",""options"":[""plain"",""json"",""markdown"",""html""],""default"":""plain""},{""name"":""title"",""label"":""Title"",""type"":""string""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.TextOutputComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'text_output' component");
}

if (!existingNames.Contains("json_parse"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "json_parse",
        Category = "Data Processing",
        DisplayName = "Parse JSON",
        Description = "Parse JSON and extract values using JSONPath expressions. Supports full JSONPath syntax including filters, wildcards, and array access.",
        Icon = "📋",
        ConfigSchema = @"{""inputs"":[{""name"":""json"",""label"":""JSON Input"",""type"":""string"",""description"":""JSON string to parse (also accepts: body, response, data)""},{""name"":""body"",""label"":""Body"",""type"":""string"",""hidden"":true},{""name"":""response"",""label"":""Response"",""type"":""string"",""hidden"":true},{""name"":""data"",""label"":""Data"",""type"":""string"",""hidden"":true}],""outputs"":[{""name"":""success"",""label"":""Success"",""type"":""boolean""},{""name"":""rawJson"",""label"":""Raw JSON"",""type"":""string""},{""name"":""parsed"",""label"":""Parsed Values"",""type"":""object""},{""name"":""object"",""label"":""Object (legacy)"",""type"":""object""}],""settings"":[{""name"":""path"",""label"":""JSONPath (legacy single path)"",""type"":""string"",""description"":""e.g., $.data.ip""},{""name"":""extractions"",""label"":""Extractions"",""type"":""array"",""description"":""List of JSONPath extraction rules"",""items"":{""type"":""object"",""properties"":{""outputName"":{""label"":""Output Name"",""type"":""string""},""jsonPath"":{""label"":""JSONPath"",""type"":""string"",""description"":""e.g., $.data.ip, $.items[*].name, $.users[?(@.active==true)].email""},""defaultValue"":{""label"":""Default Value"",""type"":""string""}}}}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.JsonParseComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'json_parse' component");
}

if (!existingNames.Contains("set_variable"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "set_variable",
        Category = "Variables",
        DisplayName = "Set Variable",
        Description = "Store a value in a variable for later use",
        Icon = "📌",
        ConfigSchema = @"{""inputs"":[{""name"":""value"",""label"":""Value"",""type"":""any""}],""outputs"":[{""name"":""variableName"",""label"":""Variable Name"",""type"":""string""},{""name"":""value"",""label"":""Value"",""type"":""any""}],""settings"":[{""name"":""variableName"",""label"":""Variable Name"",""type"":""string"",""default"":""myVariable""},{""name"":""value"",""label"":""Default Value"",""type"":""string""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.SetVariableComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'set_variable' component");
}

if (!existingNames.Contains("initialize_variable"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "initialize_variable",
        Category = "Variables",
        DisplayName = "Initialize Variable",
        Description = "Initialize a variable with a specific type and value",
        Icon = "🔤",
        ConfigSchema = @"{""inputs"":[],""outputs"":[{""name"":""value"",""label"":""Value"",""type"":""any""}],""settings"":[{""name"":""variableName"",""label"":""Variable Name"",""type"":""string"",""required"":true,""default"":""variable""},{""name"":""type"",""label"":""Type"",""type"":""select"",""options"":[""string"",""integer"",""float"",""boolean"",""array"",""object""],""default"":""string""},{""name"":""value"",""label"":""Initial Value"",""type"":""string""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.InitializeVariableComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'initialize_variable' component");
}

if (!existingNames.Contains("increment_variable"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "increment_variable",
        Category = "Variables",
        DisplayName = "Increment Variable",
        Description = "Increment a numeric variable by a specified amount",
        Icon = "➕",
        ConfigSchema = @"{""inputs"":[],""outputs"":[{""name"":""value"",""label"":""New Value"",""type"":""number""}],""settings"":[{""name"":""variableName"",""label"":""Variable Name"",""type"":""string"",""required"":true,""default"":""counter""},{""name"":""incrementBy"",""label"":""Increment By"",""type"":""number"",""default"":1}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.IncrementVariableComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'increment_variable' component");
}

if (!existingNames.Contains("decrement_variable"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "decrement_variable",
        Category = "Variables",
        DisplayName = "Decrement Variable",
        Description = "Decrement a numeric variable by a specified amount",
        Icon = "➖",
        ConfigSchema = @"{""inputs"":[],""outputs"":[{""name"":""value"",""label"":""New Value"",""type"":""number""}],""settings"":[{""name"":""variableName"",""label"":""Variable Name"",""type"":""string"",""required"":true,""default"":""counter""},{""name"":""decrementBy"",""label"":""Decrement By"",""type"":""number"",""default"":1}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.DecrementVariableComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'decrement_variable' component");
}

if (!existingNames.Contains("append_to_array"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "append_to_array",
        Category = "Variables",
        DisplayName = "Append to Array Variable",
        Description = "Append a value to an array variable",
        Icon = "📝",
        ConfigSchema = @"{""inputs"":[{""name"":""value"",""label"":""Value to Append"",""type"":""any""}],""outputs"":[{""name"":""array"",""label"":""Array"",""type"":""array""},{""name"":""length"",""label"":""Array Length"",""type"":""number""}],""settings"":[{""name"":""variableName"",""label"":""Variable Name"",""type"":""string"",""required"":true,""default"":""array""},{""name"":""value"",""label"":""Static Value"",""type"":""string""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.AppendToArrayComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'append_to_array' component");
}

if (!existingNames.Contains("append_to_string"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "append_to_string",
        Category = "Variables",
        DisplayName = "Append to String Variable",
        Description = "Append text to a string variable",
        Icon = "📄",
        ConfigSchema = @"{""inputs"":[{""name"":""value"",""label"":""Value to Append"",""type"":""string""}],""outputs"":[{""name"":""value"",""label"":""String Value"",""type"":""string""},{""name"":""length"",""label"":""String Length"",""type"":""number""}],""settings"":[{""name"":""variableName"",""label"":""Variable Name"",""type"":""string"",""required"":true,""default"":""text""},{""name"":""value"",""label"":""Static Value"",""type"":""string""},{""name"":""separator"",""label"":""Separator"",""type"":""string""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.AppendToStringComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'append_to_string' component");
}

if (!existingNames.Contains("string_concat"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "string_concat",
        Category = "Data Processing",
        DisplayName = "String Concat",
        Description = "Concatenate multiple strings together",
        Icon = "🔗",
        ConfigSchema = @"{""inputs"":[{""name"":""string1"",""label"":""String 1"",""type"":""string""},{""name"":""string2"",""label"":""String 2"",""type"":""string""},{""name"":""string3"",""label"":""String 3"",""type"":""string""}],""outputs"":[{""name"":""result"",""label"":""Result"",""type"":""string""},{""name"":""length"",""label"":""Length"",""type"":""number""}],""settings"":[{""name"":""separator"",""label"":""Separator"",""type"":""string"",""default"":""""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.StringConcatComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'string_concat' component");
}

if (!existingNames.Contains("string_split"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "string_split",
        Category = "Data Processing",
        DisplayName = "String Split",
        Description = "Split a string into an array",
        Icon = "✂️",
        ConfigSchema = @"{""inputs"":[{""name"":""input"",""label"":""Input String"",""type"":""string""}],""outputs"":[{""name"":""parts"",""label"":""Parts"",""type"":""array""},{""name"":""count"",""label"":""Count"",""type"":""number""},{""name"":""firstPart"",""label"":""First Part"",""type"":""string""},{""name"":""lastPart"",""label"":""Last Part"",""type"":""string""}],""settings"":[{""name"":""delimiter"",""label"":""Delimiter"",""type"":""string"",""default"":"",""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.StringSplitComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'string_split' component");
}

if (!existingNames.Contains("array_filter"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "array_filter",
        Category = "Data Processing",
        DisplayName = "Array Filter",
        Description = "Filter array elements based on a condition",
        Icon = "🔍",
        ConfigSchema = @"{""inputs"":[{""name"":""array"",""label"":""Array"",""type"":""array""}],""outputs"":[{""name"":""filtered"",""label"":""Filtered Array"",""type"":""array""},{""name"":""count"",""label"":""Count"",""type"":""number""},{""name"":""originalCount"",""label"":""Original Count"",""type"":""number""}],""settings"":[{""name"":""filterType"",""label"":""Filter Type"",""type"":""select"",""options"":[""non-empty"",""unique""],""default"":""non-empty""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.ArrayFilterComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'array_filter' component");
}

if (!existingNames.Contains("array_join"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "array_join",
        Category = "Data Processing",
        DisplayName = "Array Join",
        Description = "Join array elements into a string",
        Icon = "🔗",
        ConfigSchema = @"{""inputs"":[{""name"":""array"",""label"":""Array"",""type"":""array""}],""outputs"":[{""name"":""result"",""label"":""Result"",""type"":""string""},{""name"":""length"",""label"":""Length"",""type"":""number""},{""name"":""itemCount"",""label"":""Item Count"",""type"":""number""}],""settings"":[{""name"":""separator"",""label"":""Separator"",""type"":""string"",""default"":"", ""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.ArrayJoinComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'array_join' component");
}

if (!existingNames.Contains("math_operation"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "math_operation",
        Category = "Data Processing",
        DisplayName = "Math Operation",
        Description = "Perform mathematical operations",
        Icon = "🔢",
        ConfigSchema = @"{""inputs"":[{""name"":""number1"",""label"":""Number 1"",""type"":""number""},{""name"":""number2"",""label"":""Number 2"",""type"":""number""}],""outputs"":[{""name"":""result"",""label"":""Result"",""type"":""number""},{""name"":""operation"",""label"":""Operation"",""type"":""string""}],""settings"":[{""name"":""operation"",""label"":""Operation"",""type"":""select"",""options"":[""add"",""subtract"",""multiply"",""divide"",""power"",""modulo""],""default"":""add""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.MathOperationComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'math_operation' component");
}

if (!existingNames.Contains("delay"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "delay",
        Category = "Logic & Flow",
        DisplayName = "Delay",
        Description = "Pause execution for a specified duration",
        Icon = "⏱️",
        ConfigSchema = @"{""inputs"":[],""outputs"":[{""name"":""completed"",""label"":""Completed"",""type"":""boolean""},{""name"":""requestedDuration"",""label"":""Requested Duration (ms)"",""type"":""number""},{""name"":""actualDuration"",""label"":""Actual Duration (ms)"",""type"":""number""},{""name"":""timestamp"",""label"":""Timestamp"",""type"":""string""}],""settings"":[{""name"":""durationMs"",""label"":""Duration (milliseconds)"",""type"":""number"",""default"":1000}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.DelayComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'delay' component");
}

if (!existingNames.Contains("get_current_datetime"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "get_current_datetime",
        Category = "Utilities",
        DisplayName = "Get Current DateTime",
        Description = "Get the current date and time",
        Icon = "📅",
        ConfigSchema = @"{""inputs"":[],""outputs"":[{""name"":""dateTime"",""label"":""DateTime"",""type"":""string""},{""name"":""formatted"",""label"":""Formatted"",""type"":""string""},{""name"":""date"",""label"":""Date"",""type"":""string""},{""name"":""time"",""label"":""Time"",""type"":""string""},{""name"":""year"",""label"":""Year"",""type"":""number""},{""name"":""month"",""label"":""Month"",""type"":""number""},{""name"":""day"",""label"":""Day"",""type"":""number""},{""name"":""hour"",""label"":""Hour"",""type"":""number""},{""name"":""minute"",""label"":""Minute"",""type"":""number""},{""name"":""second"",""label"":""Second"",""type"":""number""},{""name"":""timestamp"",""label"":""Unix Timestamp"",""type"":""number""}],""settings"":[{""name"":""format"",""label"":""Format"",""type"":""string"",""default"":""yyyy-MM-dd HH:mm:ss""},{""name"":""useUtc"",""label"":""Use UTC"",""type"":""boolean"",""default"":false}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.GetCurrentDateTimeComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'get_current_datetime' component");
}

if (!existingNames.Contains("compose"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "compose",
        Category = "Data Processing",
        DisplayName = "Compose",
        Description = "Compose data using a template",
        Icon = "🎨",
        ConfigSchema = @"{""inputs"":[{""name"":""input1"",""label"":""Input 1"",""type"":""any""},{""name"":""input2"",""label"":""Input 2"",""type"":""any""},{""name"":""input3"",""label"":""Input 3"",""type"":""any""}],""outputs"":[{""name"":""output"",""label"":""Output"",""type"":""string""},{""name"":""length"",""label"":""Length"",""type"":""number""}],""settings"":[{""name"":""template"",""label"":""Template (use {{inputName}})"",""type"":""string"",""default"":""{{input1}} {{input2}} {{input3}}""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.ComposeComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'compose' component");
}

if (!existingNames.Contains("switch"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "switch",
        Category = "Logic & Flow",
        DisplayName = "Switch",
        Description = "Route execution based on a value",
        Icon = "🔀",
        ConfigSchema = @"{""inputs"":[{""name"":""value"",""label"":""Value"",""type"":""string""}],""outputs"":[{""name"":""output"",""label"":""Output"",""type"":""string""},{""name"":""matchedCase"",""label"":""Matched Case"",""type"":""string""},{""name"":""inputValue"",""label"":""Input Value"",""type"":""string""}],""settings"":[{""name"":""cases"",""label"":""Cases (JSON)"",""type"":""string"",""default"":""{}""}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.SwitchComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'switch' component");
}

if (!existingNames.Contains("loop"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "loop",
        Category = "Logic & Flow",
        DisplayName = "Loop",
        Description = "Iterate over an array or a fixed number of times",
        Icon = "🔁",
        ConfigSchema = @"{""inputs"":[{""name"":""items"",""label"":""Items"",""type"":""array""}],""outputs"":[{""name"":""item"",""label"":""Current Item"",""type"":""any""},{""name"":""index"",""label"":""Index"",""type"":""number""},{""name"":""completed"",""label"":""Completed"",""type"":""boolean""}],""settings"":[{""name"":""mode"",""label"":""Mode"",""type"":""select"",""options"":[""foreach"",""count""],""default"":""foreach""},{""name"":""count"",""label"":""Count (if mode=count)"",""type"":""number"",""default"":10}]}",
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.LoopComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'loop' component");
}

// === String utilities ===
if (!existingNames.Contains("string_to_upper"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "string_to_upper",
        Category = "Data Processing",
        DisplayName = "To Uppercase",
        Description = "Convert text to uppercase",
        Icon = "🔠",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"text\",\"label\":\"Text\",\"type\":\"string\"}],\"outputs\":[{\"name\":\"result\",\"label\":\"Result\",\"type\":\"string\"},{\"name\":\"length\",\"label\":\"Length\",\"type\":\"number\"}],\"settings\":[{\"name\":\"fallback\",\"label\":\"Fallback Text\",\"type\":\"string\"}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.StringToUpperComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'string_to_upper' component");
}

if (!existingNames.Contains("string_to_lower"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "string_to_lower",
        Category = "Data Processing",
        DisplayName = "To Lowercase",
        Description = "Convert text to lowercase",
        Icon = "🔡",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"text\",\"label\":\"Text\",\"type\":\"string\"}],\"outputs\":[{\"name\":\"result\",\"label\":\"Result\",\"type\":\"string\"},{\"name\":\"length\",\"label\":\"Length\",\"type\":\"number\"}],\"settings\":[{\"name\":\"fallback\",\"label\":\"Fallback Text\",\"type\":\"string\"}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.StringToLowerComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'string_to_lower' component");
}

if (!existingNames.Contains("string_trim"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "string_trim",
        Category = "Data Processing",
        DisplayName = "Trim",
        Description = "Trim whitespace from text",
        Icon = "✂️",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"text\",\"label\":\"Text\",\"type\":\"string\"}],\"outputs\":[{\"name\":\"result\",\"label\":\"Result\",\"type\":\"string\"},{\"name\":\"length\",\"label\":\"Length\",\"type\":\"number\"}],\"settings\":[{\"name\":\"mode\",\"label\":\"Mode\",\"type\":\"select\",\"options\":[\"both\",\"start\",\"end\"],\"default\":\"both\"}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.StringTrimComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'string_trim' component");
}

if (!existingNames.Contains("string_replace"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "string_replace",
        Category = "Data Processing",
        DisplayName = "Replace",
        Description = "Replace text occurrences",
        Icon = "🔁",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"text\",\"label\":\"Text\",\"type\":\"string\"}],\"outputs\":[{\"name\":\"result\",\"label\":\"Result\",\"type\":\"string\"},{\"name\":\"count\",\"label\":\"Replacements\",\"type\":\"number\"}],\"settings\":[{\"name\":\"search\",\"label\":\"Search For\",\"type\":\"string\",\"required\":true},{\"name\":\"replace\",\"label\":\"Replace With\",\"type\":\"string\",\"default\":\"\"}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.StringReplaceComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'string_replace' component");
}

if (!existingNames.Contains("regex_match"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "regex_match",
        Category = "Data Processing",
        DisplayName = "Regex Match",
        Description = "Match text with regex",
        Icon = "🔎",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"text\",\"label\":\"Text\",\"type\":\"string\"}],\"outputs\":[{\"name\":\"isMatch\",\"label\":\"Is Match\",\"type\":\"boolean\"},{\"name\":\"matches\",\"label\":\"Matches\",\"type\":\"array\"},{\"name\":\"firstMatch\",\"label\":\"First Match\",\"type\":\"string\"}],\"settings\":[{\"name\":\"pattern\",\"label\":\"Pattern\",\"type\":\"string\",\"required\":true},{\"name\":\"ignoreCase\",\"label\":\"Ignore Case\",\"type\":\"boolean\",\"default\":true}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.RegexMatchComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'regex_match' component");
}

if (!existingNames.Contains("regex_replace"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "regex_replace",
        Category = "Data Processing",
        DisplayName = "Regex Replace",
        Description = "Replace text using regex",
        Icon = "🧵",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"text\",\"label\":\"Text\",\"type\":\"string\"}],\"outputs\":[{\"name\":\"result\",\"label\":\"Result\",\"type\":\"string\"},{\"name\":\"count\",\"label\":\"Replacements\",\"type\":\"number\"}],\"settings\":[{\"name\":\"pattern\",\"label\":\"Pattern\",\"type\":\"string\",\"required\":true},{\"name\":\"replace\",\"label\":\"Replace With\",\"type\":\"string\",\"default\":\"\"},{\"name\":\"ignoreCase\",\"label\":\"Ignore Case\",\"type\":\"boolean\",\"default\":true}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.RegexReplaceComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'regex_replace' component");
}

// === Array utilities ===
if (!existingNames.Contains("array_map"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "array_map",
        Category = "Data Processing",
        DisplayName = "Array Map",
        Description = "Map array items using a template",
        Icon = "🗺️",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"items\",\"label\":\"Items\",\"type\":\"array\"}],\"outputs\":[{\"name\":\"mapped\",\"label\":\"Mapped Items\",\"type\":\"array\"},{\"name\":\"count\",\"label\":\"Count\",\"type\":\"number\"}],\"settings\":[{\"name\":\"template\",\"label\":\"Template (use {{item}})\",\"type\":\"string\",\"default\":\"{{item}}\"},{\"name\":\"asString\",\"label\":\"Force String Output\",\"type\":\"boolean\",\"default\":false}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.ArrayMapComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'array_map' component");
}

if (!existingNames.Contains("array_unique"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "array_unique",
        Category = "Data Processing",
        DisplayName = "Array Unique",
        Description = "Remove duplicate array items",
        Icon = "🧊",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"items\",\"label\":\"Items\",\"type\":\"array\"}],\"outputs\":[{\"name\":\"unique\",\"label\":\"Unique Items\",\"type\":\"array\"},{\"name\":\"count\",\"label\":\"Count\",\"type\":\"number\"}],\"settings\":[{\"name\":\"stringify\",\"label\":\"Stringify for Comparison\",\"type\":\"boolean\",\"default\":true}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.ArrayUniqueComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'array_unique' component");
}

if (!existingNames.Contains("array_reverse"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "array_reverse",
        Category = "Data Processing",
        DisplayName = "Array Reverse",
        Description = "Reverse array order",
        Icon = "🔄",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"items\",\"label\":\"Items\",\"type\":\"array\"}],\"outputs\":[{\"name\":\"reversed\",\"label\":\"Reversed\",\"type\":\"array\"},{\"name\":\"count\",\"label\":\"Count\",\"type\":\"number\"}],\"settings\":[]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.ArrayReverseComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'array_reverse' component");
}

// === Date/Time utilities ===
if (!existingNames.Contains("format_date"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "format_date",
        Category = "Utilities",
        DisplayName = "Format Date",
        Description = "Format a date/time string",
        Icon = "🗓️",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"value\",\"label\":\"Date Value\",\"type\":\"string\"}],\"outputs\":[{\"name\":\"formatted\",\"label\":\"Formatted\",\"type\":\"string\"},{\"name\":\"timestamp\",\"label\":\"Unix Timestamp\",\"type\":\"number\"}],\"settings\":[{\"name\":\"format\",\"label\":\"Output Format\",\"type\":\"string\",\"default\":\"yyyy-MM-dd HH:mm:ss\"},{\"name\":\"assumeUtc\",\"label\":\"Assume UTC\",\"type\":\"boolean\",\"default\":true}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.FormatDateComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'format_date' component");
}

if (!existingNames.Contains("parse_date"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "parse_date",
        Category = "Utilities",
        DisplayName = "Parse Date",
        Description = "Parse date string into parts",
        Icon = "⏰",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"value\",\"label\":\"Date Value\",\"type\":\"string\"}],\"outputs\":[{\"name\":\"year\",\"label\":\"Year\",\"type\":\"number\"},{\"name\":\"month\",\"label\":\"Month\",\"type\":\"number\"},{\"name\":\"day\",\"label\":\"Day\",\"type\":\"number\"},{\"name\":\"time\",\"label\":\"Time\",\"type\":\"string\"},{\"name\":\"timestamp\",\"label\":\"Unix Timestamp\",\"type\":\"number\"}],\"settings\":[{\"name\":\"assumeUtc\",\"label\":\"Assume UTC\",\"type\":\"boolean\",\"default\":true}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.ParseDateComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'parse_date' component");
}

if (!existingNames.Contains("add_duration"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "add_duration",
        Category = "Utilities",
        DisplayName = "Add Duration",
        Description = "Add duration to a date/time",
        Icon = "➕🕒",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"value\",\"label\":\"Date Value\",\"type\":\"string\"}],\"outputs\":[{\"name\":\"result\",\"label\":\"Result\",\"type\":\"string\"},{\"name\":\"timestamp\",\"label\":\"Unix Timestamp\",\"type\":\"number\"}],\"settings\":[{\"name\":\"amount\",\"label\":\"Amount\",\"type\":\"number\",\"default\":1},{\"name\":\"unit\",\"label\":\"Unit\",\"type\":\"select\",\"options\":[\"seconds\",\"minutes\",\"hours\",\"days\"],\"default\":\"minutes\"},{\"name\":\"assumeUtc\",\"label\":\"Assume UTC\",\"type\":\"boolean\",\"default\":true}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.AddDurationComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'add_duration' component");
}

// === Object utilities ===
if (!existingNames.Contains("get_prop"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "get_prop",
        Category = "Data Processing",
        DisplayName = "Get Property",
        Description = "Get a property using dot notation",
        Icon = "🧭",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"object\",\"label\":\"Object\",\"type\":\"object\"}],\"outputs\":[{\"name\":\"value\",\"label\":\"Value\",\"type\":\"any\"}],\"settings\":[{\"name\":\"path\",\"label\":\"Path (dot notation)\",\"type\":\"string\",\"required\":true},{\"name\":\"defaultValue\",\"label\":\"Default Value\",\"type\":\"string\"}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.GetPropComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'get_prop' component");
}

if (!existingNames.Contains("set_prop"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "set_prop",
        Category = "Data Processing",
        DisplayName = "Set Property",
        Description = "Set a property using dot notation",
        Icon = "🧱",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"object\",\"label\":\"Object\",\"type\":\"object\"},{\"name\":\"value\",\"label\":\"Value\",\"type\":\"any\"}],\"outputs\":[{\"name\":\"result\",\"label\":\"Result Object\",\"type\":\"object\"}],\"settings\":[{\"name\":\"path\",\"label\":\"Path (dot notation)\",\"type\":\"string\",\"required\":true},{\"name\":\"createMissing\",\"label\":\"Create Missing Nodes\",\"type\":\"boolean\",\"default\":true}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.SetPropComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'set_prop' component");
}

if (!existingNames.Contains("merge_objects"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "merge_objects",
        Category = "Data Processing",
        DisplayName = "Merge Objects",
        Description = "Merge two objects with second overriding first",
        Icon = "🧬",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"primary\",\"label\":\"Primary Object\",\"type\":\"object\"},{\"name\":\"secondary\",\"label\":\"Secondary Object\",\"type\":\"object\"}],\"outputs\":[{\"name\":\"merged\",\"label\":\"Merged Object\",\"type\":\"object\"}],\"settings\":[{\"name\":\"deepMerge\",\"label\":\"Deep Merge\",\"type\":\"boolean\",\"default\":true}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.MergeObjectsComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'merge_objects' component");
}

// === Flow & validation ===
if (!existingNames.Contains("try_catch"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "try_catch",
        Category = "Logic & Flow",
        DisplayName = "Try/Catch",
        Description = "Handle errors and continue",
        Icon = "🛟",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"input\",\"label\":\"Input\",\"type\":\"any\"},{\"name\":\"error\",\"label\":\"Error\",\"type\":\"any\"}],\"outputs\":[{\"name\":\"success\",\"label\":\"Success\",\"type\":\"boolean\"},{\"name\":\"result\",\"label\":\"Result\",\"type\":\"any\"},{\"name\":\"caughtError\",\"label\":\"Caught Error\",\"type\":\"any\"}],\"settings\":[{\"name\":\"rethrow\",\"label\":\"Rethrow Error\",\"type\":\"boolean\",\"default\":false}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.TryCatchComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'try_catch' component");
}

if (!existingNames.Contains("validate_schema"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "validate_schema",
        Category = "Data Processing",
        DisplayName = "Validate Schema",
        Description = "Validate object against a simple schema",
        Icon = "✅",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"object\",\"label\":\"Object\",\"type\":\"object\"}],\"outputs\":[{\"name\":\"isValid\",\"label\":\"Is Valid\",\"type\":\"boolean\"},{\"name\":\"errors\",\"label\":\"Errors\",\"type\":\"array\"}],\"settings\":[{\"name\":\"requiredFields\",\"label\":\"Required Fields (comma-separated)\",\"type\":\"string\"}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.ValidateSchemaComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'validate_schema' component");
}

// === File utilities ===
if (!existingNames.Contains("read_file"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "read_file",
        Category = "Files",
        DisplayName = "Read File",
        Description = "Read a text file from a sandboxed path",
        Icon = "📖",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"relativePath\",\"label\":\"Relative Path\",\"type\":\"string\"}],\"outputs\":[{\"name\":\"content\",\"label\":\"Content\",\"type\":\"string\"},{\"name\":\"exists\",\"label\":\"Exists\",\"type\":\"boolean\"},{\"name\":\"fullPath\",\"label\":\"Full Path\",\"type\":\"string\"}],\"settings\":[{\"name\":\"basePath\",\"label\":\"Base Directory\",\"type\":\"string\",\"required\":true},{\"name\":\"relativePath\",\"label\":\"Relative Path\",\"type\":\"string\"}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.ReadFileComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'read_file' component");
}

if (!existingNames.Contains("write_file"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "write_file",
        Category = "Files",
        DisplayName = "Write File",
        Description = "Write text to a sandboxed path",
        Icon = "✍️",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"content\",\"label\":\"Content\",\"type\":\"string\"},{\"name\":\"relativePath\",\"label\":\"Relative Path\",\"type\":\"string\"}],\"outputs\":[{\"name\":\"written\",\"label\":\"Written\",\"type\":\"boolean\"},{\"name\":\"fullPath\",\"label\":\"Full Path\",\"type\":\"string\"}],\"settings\":[{\"name\":\"basePath\",\"label\":\"Base Directory\",\"type\":\"string\",\"required\":true},{\"name\":\"relativePath\",\"label\":\"Relative Path\",\"type\":\"string\"},{\"name\":\"append\",\"label\":\"Append\",\"type\":\"boolean\",\"default\":false}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.WriteFileComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'write_file' component");
}

// === Database utility ===
if (!existingNames.Contains("sql_query"))
{
    newComponentTypes.Add(new ComponentType
    {
        Name = "sql_query",
        Category = "Databases",
        DisplayName = "SQL Query",
        Description = "Execute SQL queries (SQLite/MySQL/PostgreSQL)",
        Icon = "🗄️",
        ConfigSchema = @"{\"inputs\":[{\"name\":\"parameters\",\"label\":\"Parameters\",\"type\":\"object\"}],\"outputs\":[{\"name\":\"rows\",\"label\":\"Rows\",\"type\":\"array\"},{\"name\":\"count\",\"label\":\"Row Count\",\"type\":\"number\"}],\"settings\":[{\"name\":\"provider\",\"label\":\"Provider\",\"type\":\"select\",\"options\":[\"sqlite\",\"mysql\",\"postgres\"],\"default\":\"sqlite\"},{\"name\":\"connectionString\",\"label\":\"Connection String\",\"type\":\"string\",\"required\":true},{\"name\":\"query\",\"label\":\"Query\",\"type\":\"textarea\",\"required\":true}]}" ,
        IsBuiltIn = true,
        IsEnabled = true,
        ExecutorClass = "WinWork.Core.Components.SqlQueryComponent, WinWork.Core",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added 'sql_query' component");
}

if (newComponentTypes.Count > 0)
{
    await context.ComponentTypes.AddRangeAsync(newComponentTypes);
}

// ============================================
// Seed Sample Component Instances
// ============================================
Console.WriteLine("\nSeeding sample component instances...\n");

var existingInstances = await context.ComponentInstances.Select(i => i.Name).ToListAsync();

// Get component type IDs
var httpRequestType = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "http_request");
var displayModalType = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "display_modal");
var notificationType = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "show_notification");
var conditionType = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "condition");

var newInstances = new List<ComponentInstance>();

if (httpRequestType != null && !existingInstances.Contains("[Sample] JSONPlaceholder API"))
{
    newInstances.Add(new ComponentInstance
    {
        ComponentTypeId = httpRequestType.Id,
        Name = "[Sample] JSONPlaceholder API",
        Description = "Sample HTTP request to JSONPlaceholder test API - returns sample posts",
        Configuration = @"{""url"":""https://jsonplaceholder.typicode.com/posts/1"",""method"":""GET"",""contentType"":""application/json""}",
        Icon = "🌐",
        Color = "#10b981",
        Version = 1,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added '[Sample] JSONPlaceholder API' instance");
}

if (httpRequestType != null && !existingInstances.Contains("[Sample] GitHub API"))
{
    newInstances.Add(new ComponentInstance
    {
        ComponentTypeId = httpRequestType.Id,
        Name = "[Sample] GitHub API",
        Description = "Sample HTTP request to GitHub API - returns GitHub zen message",
        Configuration = @"{""url"":""https://api.github.com/zen"",""method"":""GET"",""contentType"":""application/json""}",
        Icon = "🐙",
        Color = "#6366f1",
        Version = 1,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added '[Sample] GitHub API' instance");
}

if (displayModalType != null && !existingInstances.Contains("[Sample] Success Dialog"))
{
    newInstances.Add(new ComponentInstance
    {
        ComponentTypeId = displayModalType.Id,
        Name = "[Sample] Success Dialog",
        Description = "Pre-configured success message dialog",
        Configuration = @"{""title"":""Success!"",""message"":""Operation completed successfully."",""type"":""success"",""buttons"":""ok""}",
        Icon = "✅",
        Color = "#10b981",
        Version = 1,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added '[Sample] Success Dialog' instance");
}

if (displayModalType != null && !existingInstances.Contains("[Sample] Error Dialog"))
{
    newInstances.Add(new ComponentInstance
    {
        ComponentTypeId = displayModalType.Id,
        Name = "[Sample] Error Dialog",
        Description = "Pre-configured error message dialog",
        Configuration = @"{""title"":""Error"",""message"":""An error occurred. Please try again."",""type"":""error"",""buttons"":""ok""}",
        Icon = "❌",
        Color = "#ef4444",
        Version = 1,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added '[Sample] Error Dialog' instance");
}

if (notificationType != null && !existingInstances.Contains("[Sample] Info Notification"))
{
    newInstances.Add(new ComponentInstance
    {
        ComponentTypeId = notificationType.Id,
        Name = "[Sample] Info Notification",
        Description = "Pre-configured info notification",
        Configuration = @"{""title"":""Information"",""message"":""This is an informational notification."",""type"":""info"",""duration"":5}",
        Icon = "ℹ️",
        Color = "#3b82f6",
        Version = 1,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added '[Sample] Info Notification' instance");
}

if (conditionType != null && !existingInstances.Contains("[Sample] Is Empty Check"))
{
    newInstances.Add(new ComponentInstance
    {
        ComponentTypeId = conditionType.Id,
        Name = "[Sample] Is Empty Check",
        Description = "Check if a value is empty",
        Configuration = @"{""variable"":""value"",""operator"":""isempty"",""value"":""""}",
        Icon = "❓",
        Color = "#f59e0b",
        Version = 1,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added '[Sample] Is Empty Check' instance");
}

// JSON Parse instances
var jsonParseType = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "json_parse");

if (jsonParseType != null && !existingInstances.Contains("[Sample] Extract IP Address"))
{
    newInstances.Add(new ComponentInstance
    {
        ComponentTypeId = jsonParseType.Id,
        Name = "[Sample] Extract IP Address",
        Description = "Extract IP address from ip-api.com response using JSONPath",
        Configuration = @"{""extractions"":[{""outputName"":""ip"",""jsonPath"":""$.query""},{""outputName"":""city"",""jsonPath"":""$.city""},{""outputName"":""country"",""jsonPath"":""$.country""}]}",
        Icon = "📍",
        Color = "#8b5cf6",
        Version = 1,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added '[Sample] Extract IP Address' instance");
}

if (jsonParseType != null && !existingInstances.Contains("[Sample] Extract Array Items"))
{
    newInstances.Add(new ComponentInstance
    {
        ComponentTypeId = jsonParseType.Id,
        Name = "[Sample] Extract Array Items",
        Description = "Extract all items from a JSON array using JSONPath wildcard",
        Configuration = @"{""extractions"":[{""outputName"":""allItems"",""jsonPath"":""$[*]""},{""outputName"":""firstItem"",""jsonPath"":""$[0]""},{""outputName"":""lastItem"",""jsonPath"":""$[-1:]""}]}",
        Icon = "📋",
        Color = "#06b6d4",
        Version = 1,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added '[Sample] Extract Array Items' instance");
}

if (httpRequestType != null && !existingInstances.Contains("[Sample] Get Public IP"))
{
    newInstances.Add(new ComponentInstance
    {
        ComponentTypeId = httpRequestType.Id,
        Name = "[Sample] Get Public IP",
        Description = "Get public IP address and location info from ip-api.com",
        Configuration = @"{""url"":""http://ip-api.com/json"",""method"":""GET"",""contentType"":""application/json""}",
        Icon = "🌍",
        Color = "#14b8a6",
        Version = 1,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added '[Sample] Get Public IP' instance");
}

if (httpRequestType != null && !existingInstances.Contains("[Sample] Get Random Quote"))
{
    newInstances.Add(new ComponentInstance
    {
        ComponentTypeId = httpRequestType.Id,
        Name = "[Sample] Get Random Quote",
        Description = "Get a random inspirational quote from quotable.io",
        Configuration = @"{""url"":""https://api.quotable.io/random"",""method"":""GET"",""contentType"":""application/json""}",
        Icon = "💬",
        Color = "#ec4899",
        Version = 1,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    });
    Console.WriteLine("  ✓ Added '[Sample] Get Random Quote' instance");
}

if (newInstances.Count > 0)
{
    await context.ComponentInstances.AddRangeAsync(newInstances);
}

// Save all changes
await context.SaveChangesAsync();

Console.WriteLine($"\n=== Complete ===");
Console.WriteLine($"Updated {componentSchemas.Count} component schemas");
Console.WriteLine($"Added {newComponentTypes.Count} new component types");
Console.WriteLine($"Added {newInstances.Count} sample instances");

return 0;
