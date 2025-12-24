using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WinWork.Data;
using WinWork.Models;

Console.WriteLine("=== Sample Apps Seeding Tool ===\n");
Console.WriteLine("This tool creates educational sample apps to help you learn\n");

var dbPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
    "WinWork", "winwork.db");

if (!File.Exists(dbPath))
{
    Console.WriteLine($"Database not found at: {dbPath}");
    Console.WriteLine("Please run the WinWork app first to create the database.");
    return 1;
}

Console.WriteLine($"Database path: {dbPath}");

var optionsBuilder = new DbContextOptionsBuilder<WinWorkDbContext>();
optionsBuilder.UseSqlite($"Data Source={dbPath}");

using var context = new WinWorkDbContext(optionsBuilder.Options);

Console.WriteLine("\nSeeding sample apps with component flows...\n");

// Get component types
var httpRequest = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "http_request");
var displayModal = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "display_modal");
var showNotification = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "show_notification");
var condition = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "condition");
var runCommand = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "run_command");
var invokeApp = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "invoke_app");
var formInput = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "form_input");
var dataTransform = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "data_transform");

if (httpRequest == null || displayModal == null || showNotification == null)
{
    Console.WriteLine("ERROR: Required component types not found!");
    Console.WriteLine("Please run the update-component-schemas tool first.");
    return 1;
}

Console.WriteLine("Found component types:");
Console.WriteLine($"  - http_request: {(httpRequest != null ? "✓" : "✗")}");
Console.WriteLine($"  - display_modal: {(displayModal != null ? "✓" : "✗")}");
Console.WriteLine($"  - show_notification: {(showNotification != null ? "✓" : "✗")}");
Console.WriteLine($"  - condition: {(condition != null ? "✓" : "✗")}");
Console.WriteLine($"  - run_command: {(runCommand != null ? "✓" : "✗")}");
Console.WriteLine($"  - invoke_app: {(invokeApp != null ? "✓" : "✗")}");
Console.WriteLine($"  - form_input: {(formInput != null ? "✓" : "✗")}");
Console.WriteLine($"  - data_transform: {(dataTransform != null ? "✓" : "✗")}");
Console.WriteLine();

// Delete existing sample apps and their related data using raw SQL to avoid FK issues
var existingSamples = await context.Apps
    .Where(a => a.Name.StartsWith("Sample:") || 
                a.Name.StartsWith("Learn:") ||
                a.Name == "Weather Checker" || 
                a.Name == "Math Calculator" || 
                a.Name == "Daily Greeting" || 
                a.Name == "Delayed Notification")
    .ToListAsync();

if (existingSamples.Any())
{
    Console.WriteLine($"Deleting {existingSamples.Count} existing sample apps...");
    var appIdsList = string.Join(",", existingSamples.Select(a => a.Id));
    
    // Delete in correct order to respect foreign keys
    await context.Database.ExecuteSqlRawAsync($"DELETE FROM StepConnections WHERE AppId IN ({appIdsList})");
    await context.Database.ExecuteSqlRawAsync($"DELETE FROM AppExecutionLogs WHERE AppId IN ({appIdsList})");
    await context.Database.ExecuteSqlRawAsync($"DELETE FROM AppTriggers WHERE AppId IN ({appIdsList})");
    await context.Database.ExecuteSqlRawAsync($"DELETE FROM AppSteps WHERE AppId IN ({appIdsList})");
    await context.Database.ExecuteSqlRawAsync($"DELETE FROM Apps WHERE Id IN ({appIdsList})");
    
    Console.WriteLine("  ✓ Cleanup complete\n");
}

// ============================================
// LESSON 1: Hello World - Basic Notification
// Purpose: Learn the simplest workflow - one component
// ============================================
Console.WriteLine("Creating Learn 1: Hello World (simplest workflow)...");

var helloApp = new WinWork.Models.App
{
    Name = "Learn: 1. Hello World",
    Description = "The simplest workflow - just one notification component. Start here to understand the basics.",
    Icon = "👋",
    IsActive = true
};
context.Apps.Add(helloApp);
await context.SaveChangesAsync();

var helloSteps = new List<AppStep>
{
    new AppStep
    {
        AppId = helloApp.Id,
        ComponentTypeId = showNotification.Id,
        StepName = "Say Hello",
        StepOrder = 1,
        PositionX = 250,
        PositionY = 150,
        Configuration = @"{""title"":""Hello, World!"",""message"":""Congratulations! You just ran your first workflow."",""type"":""success"",""duration"":5}"
    }
};
context.AppSteps.AddRange(helloSteps);
await context.SaveChangesAsync();
Console.WriteLine($"  ✓ Created (ID: {helloApp.Id}) - Run this first!");

// ============================================
// LESSON 2: Two Steps Connected
// Purpose: Learn how to connect components
// ============================================
Console.WriteLine("Creating Learn 2: Two Steps Connected...");

var twoStepsApp = new WinWork.Models.App
{
    Name = "Learn: 2. Connected Steps",
    Description = "Learn how to connect two components. The output of the first flows to the second.",
    Icon = "🔗",
    IsActive = true
};
context.Apps.Add(twoStepsApp);
await context.SaveChangesAsync();

var twoStepsSteps = new List<AppStep>
{
    new AppStep
    {
        AppId = twoStepsApp.Id,
        ComponentTypeId = showNotification.Id,
        StepName = "Step 1",
        StepOrder = 1,
        PositionX = 100,
        PositionY = 150,
        Configuration = @"{""title"":""Step 1 of 2"",""message"":""This runs first. When done, the next step runs automatically."",""type"":""info"",""duration"":3}"
    },
    new AppStep
    {
        AppId = twoStepsApp.Id,
        ComponentTypeId = showNotification.Id,
        StepName = "Step 2",
        StepOrder = 2,
        PositionX = 450,
        PositionY = 150,
        Configuration = @"{""title"":""Step 2 of 2"",""message"":""This is the second step. Workflow complete!"",""type"":""success"",""duration"":4}"
    }
};
context.AppSteps.AddRange(twoStepsSteps);
await context.SaveChangesAsync();

var twoStepsConnections = new List<StepConnection>
{
    new StepConnection
    {
        AppId = twoStepsApp.Id,
        FromStepId = twoStepsSteps[0].Id,
        ToStepId = twoStepsSteps[1].Id,
        FromOutput = "",
        ToInput = ""
    }
};
context.StepConnections.AddRange(twoStepsConnections);
await context.SaveChangesAsync();
Console.WriteLine($"  ✓ Created (ID: {twoStepsApp.Id}) - Shows how data flows between steps");

// ============================================
// LESSON 3: HTTP Request Basics
// Purpose: Learn to fetch data from the web
// ============================================
Console.WriteLine("Creating Learn 3: Web API Basics...");

var apiApp = new WinWork.Models.App
{
    Name = "Learn: 3. Web API Request",
    Description = "Learn to fetch data from web APIs. This example gets your public IP address.",
    Icon = "🌐",
    IsActive = true
};
context.Apps.Add(apiApp);
await context.SaveChangesAsync();

var apiSteps = new List<AppStep>
{
    new AppStep
    {
        AppId = apiApp.Id,
        ComponentTypeId = httpRequest.Id,
        StepName = "Get My IP",
        StepOrder = 1,
        PositionX = 100,
        PositionY = 150,
        Configuration = @"{""url"":""https://api.ipify.org?format=json"",""method"":""GET"",""timeout"":10000}"
    },
    new AppStep
    {
        AppId = apiApp.Id,
        ComponentTypeId = displayModal.Id,
        StepName = "Show Result",
        StepOrder = 2,
        PositionX = 450,
        PositionY = 150,
        Configuration = @"{""title"":""Your Public IP Address"",""message"":""API response shown below"",""type"":""info"",""buttons"":""ok"",""showData"":true}"
    }
};
context.AppSteps.AddRange(apiSteps);
await context.SaveChangesAsync();

var apiConnections = new List<StepConnection>
{
    new StepConnection
    {
        AppId = apiApp.Id,
        FromStepId = apiSteps[0].Id,
        ToStepId = apiSteps[1].Id,
        FromOutput = "",
        ToInput = ""
    }
};
context.StepConnections.AddRange(apiConnections);
await context.SaveChangesAsync();
Console.WriteLine($"  ✓ Created (ID: {apiApp.Id}) - Fetches data from the internet");

// ============================================
// LESSON 4: User Input with Form
// Purpose: Learn to get input from users
// ============================================
if (formInput != null)
{
    Console.WriteLine("Creating Learn 4: User Input Form...");

    var formApp = new WinWork.Models.App
    {
        Name = "Learn: 4. User Input",
        Description = "Learn to collect user input with forms. Enter your name and see personalized output.",
        Icon = "📝",
        IsActive = true
    };
    context.Apps.Add(formApp);
    await context.SaveChangesAsync();

    var formSteps = new List<AppStep>
    {
        new AppStep
        {
            AppId = formApp.Id,
            ComponentTypeId = formInput.Id,
            StepName = "Enter Details",
            StepOrder = 1,
            PositionX = 100,
            PositionY = 150,
            Configuration = @"{""title"":""Welcome Form"",""fields"":[{""name"":""username"",""label"":""Your Name"",""type"":""text"",""required"":true,""placeholder"":""Enter your name""},{""name"":""favoriteColor"",""label"":""Favorite Color"",""type"":""text"",""required"":false,""placeholder"":""e.g., Blue""}]}"
        },
        new AppStep
        {
            AppId = formApp.Id,
            ComponentTypeId = displayModal.Id,
            StepName = "Greet User",
            StepOrder = 2,
            PositionX = 450,
            PositionY = 150,
            Configuration = @"{""title"":""Hello!"",""message"":""Nice to meet you! Here's what you entered:"",""type"":""success"",""buttons"":""ok"",""showData"":true}"
        }
    };
    context.AppSteps.AddRange(formSteps);
    await context.SaveChangesAsync();

    var formConnections = new List<StepConnection>
    {
        new StepConnection
        {
            AppId = formApp.Id,
            FromStepId = formSteps[0].Id,
            ToStepId = formSteps[1].Id,
            FromOutput = "",
            ToInput = ""
        }
    };
    context.StepConnections.AddRange(formConnections);
    await context.SaveChangesAsync();
    Console.WriteLine($"  ✓ Created (ID: {formApp.Id}) - Interactive form input");
}

// ============================================
// LESSON 5: Conditional Logic
// Purpose: Learn branching with conditions
// ============================================
if (condition != null)
{
    Console.WriteLine("Creating Learn 5: Conditional Branching...");

    var conditionApp = new WinWork.Models.App
    {
        Name = "Learn: 5. Conditions",
        Description = "Learn conditional branching. The workflow takes different paths based on input.",
        Icon = "🔀",
        IsActive = true
    };
    context.Apps.Add(conditionApp);
    await context.SaveChangesAsync();

    var conditionSteps = new List<AppStep>
    {
        new AppStep
        {
            AppId = conditionApp.Id,
            ComponentTypeId = formInput!.Id,
            StepName = "Enter Number",
            StepOrder = 1,
            PositionX = 50,
            PositionY = 150,
            Configuration = @"{""title"":""Number Check"",""fields"":[{""name"":""number"",""label"":""Enter a number"",""type"":""text"",""required"":true,""placeholder"":""e.g., 42""}]}"
        },
        new AppStep
        {
            AppId = conditionApp.Id,
            ComponentTypeId = condition.Id,
            StepName = "Check if > 10",
            StepOrder = 2,
            PositionX = 300,
            PositionY = 150,
            Configuration = @"{""expression"":""@{int(input.number) > 10}"",""trueLabel"":""Greater than 10"",""falseLabel"":""10 or less""}"
        },
        new AppStep
        {
            AppId = conditionApp.Id,
            ComponentTypeId = showNotification.Id,
            StepName = "Yes Path",
            StepOrder = 3,
            PositionX = 550,
            PositionY = 50,
            Configuration = @"{""title"":""Big Number!"",""message"":""Your number is greater than 10"",""type"":""success"",""duration"":4}"
        },
        new AppStep
        {
            AppId = conditionApp.Id,
            ComponentTypeId = showNotification.Id,
            StepName = "No Path",
            StepOrder = 4,
            PositionX = 550,
            PositionY = 250,
            Configuration = @"{""title"":""Small Number"",""message"":""Your number is 10 or less"",""type"":""warning"",""duration"":4}"
        }
    };
    context.AppSteps.AddRange(conditionSteps);
    await context.SaveChangesAsync();

    var conditionConnections = new List<StepConnection>
    {
        new StepConnection
        {
            AppId = conditionApp.Id,
            FromStepId = conditionSteps[0].Id,
            ToStepId = conditionSteps[1].Id,
            FromOutput = "",
            ToInput = ""
        },
        new StepConnection
        {
            AppId = conditionApp.Id,
            FromStepId = conditionSteps[1].Id,
            ToStepId = conditionSteps[2].Id,
            FromOutput = "true",
            ToInput = ""
        },
        new StepConnection
        {
            AppId = conditionApp.Id,
            FromStepId = conditionSteps[1].Id,
            ToStepId = conditionSteps[3].Id,
            FromOutput = "false",
            ToInput = ""
        }
    };
    context.StepConnections.AddRange(conditionConnections);
    await context.SaveChangesAsync();
    Console.WriteLine($"  ✓ Created (ID: {conditionApp.Id}) - Shows true/false branching");
}

// ============================================
// LESSON 6: Run System Commands
// Purpose: Learn to execute shell commands
// ============================================
if (runCommand != null)
{
    Console.WriteLine("Creating Learn 6: System Commands...");

    var cmdApp = new WinWork.Models.App
    {
        Name = "Learn: 6. Run Commands",
        Description = "Learn to execute system commands. This example gets system information.",
        Icon = "💻",
        IsActive = true
    };
    context.Apps.Add(cmdApp);
    await context.SaveChangesAsync();

    var cmdSteps = new List<AppStep>
    {
        new AppStep
        {
            AppId = cmdApp.Id,
            ComponentTypeId = runCommand.Id,
            StepName = "Get System Info",
            StepOrder = 1,
            PositionX = 100,
            PositionY = 150,
            Configuration = @"{""command"":""systeminfo | findstr /C:\""OS Name\"" /C:\""System Type\"""",""shell"":""cmd"",""timeout"":30000,""captureOutput"":true}"
        },
        new AppStep
        {
            AppId = cmdApp.Id,
            ComponentTypeId = displayModal.Id,
            StepName = "Show Output",
            StepOrder = 2,
            PositionX = 450,
            PositionY = 150,
            Configuration = @"{""title"":""System Information"",""message"":""Command output:"",""type"":""info"",""buttons"":""ok"",""showData"":true}"
        }
    };
    context.AppSteps.AddRange(cmdSteps);
    await context.SaveChangesAsync();

    var cmdConnections = new List<StepConnection>
    {
        new StepConnection
        {
            AppId = cmdApp.Id,
            FromStepId = cmdSteps[0].Id,
            ToStepId = cmdSteps[1].Id,
            FromOutput = "",
            ToInput = ""
        }
    };
    context.StepConnections.AddRange(cmdConnections);
    await context.SaveChangesAsync();
    Console.WriteLine($"  ✓ Created (ID: {cmdApp.Id}) - Runs shell commands");
}

// ============================================
// PRACTICAL APP 1: Weather Checker
// Purpose: Real-world example - fetch and display weather
// ============================================
Console.WriteLine("Creating Sample: Weather Checker...");

var weatherApp = new WinWork.Models.App
{
    Name = "Sample: Weather Checker",
    Description = "Practical example: Fetches current weather conditions from wttr.in API",
    Icon = "☁️",
    IsActive = true
};
context.Apps.Add(weatherApp);
await context.SaveChangesAsync();

var weatherSteps = new List<AppStep>
{
    new AppStep
    {
        AppId = weatherApp.Id,
        ComponentTypeId = httpRequest.Id,
        StepName = "Get Weather",
        StepOrder = 1,
        PositionX = 100,
        PositionY = 100,
        Configuration = @"{""url"":""https://wttr.in/?format=j1"",""method"":""GET"",""timeout"":15000}"
    },
    new AppStep
    {
        AppId = weatherApp.Id,
        ComponentTypeId = displayModal.Id,
        StepName = "Show Weather",
        StepOrder = 2,
        PositionX = 450,
        PositionY = 100,
        Configuration = @"{""title"":""Current Weather"",""message"":""Weather data from wttr.in"",""type"":""info"",""buttons"":""ok"",""showData"":true}"
    }
};
context.AppSteps.AddRange(weatherSteps);
await context.SaveChangesAsync();

var weatherConnections = new List<StepConnection>
{
    new StepConnection
    {
        AppId = weatherApp.Id,
        FromStepId = weatherSteps[0].Id,
        ToStepId = weatherSteps[1].Id,
        FromOutput = "",
        ToInput = ""
    }
};
context.StepConnections.AddRange(weatherConnections);
await context.SaveChangesAsync();
Console.WriteLine($"  ✓ Created (ID: {weatherApp.Id})");

// ============================================
// PRACTICAL APP 2: Quick Note to Clipboard
// Purpose: Real-world example - user input + command
// ============================================
if (runCommand != null && formInput != null)
{
    Console.WriteLine("Creating Sample: Quick Note to Clipboard...");

    var clipApp = new WinWork.Models.App
    {
        Name = "Sample: Quick Note",
        Description = "Enter a note and copy it to clipboard with timestamp",
        Icon = "📋",
        IsActive = true
    };
    context.Apps.Add(clipApp);
    await context.SaveChangesAsync();

    var clipSteps = new List<AppStep>
    {
        new AppStep
        {
            AppId = clipApp.Id,
            ComponentTypeId = formInput.Id,
            StepName = "Enter Note",
            StepOrder = 1,
            PositionX = 50,
            PositionY = 150,
            Configuration = @"{""title"":""Quick Note"",""fields"":[{""name"":""note"",""label"":""Your note"",""type"":""textarea"",""required"":true,""placeholder"":""Enter your note here...""}]}"
        },
        new AppStep
        {
            AppId = clipApp.Id,
            ComponentTypeId = runCommand.Id,
            StepName = "Copy to Clipboard",
            StepOrder = 2,
            PositionX = 300,
            PositionY = 150,
            Configuration = @"{""command"":""powershell -Command \""$note = Get-Date -Format 'yyyy-MM-dd HH:mm'; Set-Clipboard -Value $note\"""",""shell"":""cmd"",""timeout"":5000}"
        },
        new AppStep
        {
            AppId = clipApp.Id,
            ComponentTypeId = showNotification.Id,
            StepName = "Confirm",
            StepOrder = 3,
            PositionX = 550,
            PositionY = 150,
            Configuration = @"{""title"":""Note Copied!"",""message"":""Your note has been copied to clipboard with timestamp"",""type"":""success"",""duration"":3}"
        }
    };
    context.AppSteps.AddRange(clipSteps);
    await context.SaveChangesAsync();

    var clipConnections = new List<StepConnection>
    {
        new StepConnection
        {
            AppId = clipApp.Id,
            FromStepId = clipSteps[0].Id,
            ToStepId = clipSteps[1].Id,
            FromOutput = "",
            ToInput = ""
        },
        new StepConnection
        {
            AppId = clipApp.Id,
            FromStepId = clipSteps[1].Id,
            ToStepId = clipSteps[2].Id,
            FromOutput = "",
            ToInput = ""
        }
    };
    context.StepConnections.AddRange(clipConnections);
    await context.SaveChangesAsync();
    Console.WriteLine($"  ✓ Created (ID: {clipApp.Id})");
}

// ============================================
// PRACTICAL APP 3: GitHub Status Check
// Purpose: Real-world API example
// ============================================
Console.WriteLine("Creating Sample: GitHub Status Check...");

var ghStatusApp = new WinWork.Models.App
{
    Name = "Sample: GitHub Status",
    Description = "Check if GitHub services are operational",
    Icon = "🐙",
    IsActive = true
};
context.Apps.Add(ghStatusApp);
await context.SaveChangesAsync();

var ghStatusSteps = new List<AppStep>
{
    new AppStep
    {
        AppId = ghStatusApp.Id,
        ComponentTypeId = httpRequest.Id,
        StepName = "Check GitHub API",
        StepOrder = 1,
        PositionX = 100,
        PositionY = 150,
        Configuration = @"{""url"":""https://www.githubstatus.com/api/v2/status.json"",""method"":""GET"",""timeout"":10000}"
    },
    new AppStep
    {
        AppId = ghStatusApp.Id,
        ComponentTypeId = displayModal.Id,
        StepName = "Show Status",
        StepOrder = 2,
        PositionX = 450,
        PositionY = 150,
        Configuration = @"{""title"":""GitHub Status"",""message"":""Current GitHub service status:"",""type"":""info"",""buttons"":""ok"",""showData"":true}"
    }
};
context.AppSteps.AddRange(ghStatusSteps);
await context.SaveChangesAsync();

var ghStatusConnections = new List<StepConnection>
{
    new StepConnection
    {
        AppId = ghStatusApp.Id,
        FromStepId = ghStatusSteps[0].Id,
        ToStepId = ghStatusSteps[1].Id,
        FromOutput = "",
        ToInput = ""
    }
};
context.StepConnections.AddRange(ghStatusConnections);
await context.SaveChangesAsync();
Console.WriteLine($"  ✓ Created (ID: {ghStatusApp.Id})");

// ============================================
// PRACTICAL APP 4: Daily Quote
// Purpose: Simple API consumption
// ============================================
Console.WriteLine("Creating Sample: Daily Quote...");

var quoteApp = new WinWork.Models.App
{
    Name = "Sample: Daily Quote",
    Description = "Fetches an inspirational quote to start your day",
    Icon = "💬",
    IsActive = true
};
context.Apps.Add(quoteApp);
await context.SaveChangesAsync();

var quoteSteps = new List<AppStep>
{
    new AppStep
    {
        AppId = quoteApp.Id,
        ComponentTypeId = httpRequest.Id,
        StepName = "Get Quote",
        StepOrder = 1,
        PositionX = 100,
        PositionY = 150,
        Configuration = @"{""url"":""https://api.quotable.io/random"",""method"":""GET"",""timeout"":10000}"
    },
    new AppStep
    {
        AppId = quoteApp.Id,
        ComponentTypeId = displayModal.Id,
        StepName = "Display Quote",
        StepOrder = 2,
        PositionX = 450,
        PositionY = 150,
        Configuration = @"{""title"":""💡 Inspiration"",""message"":""Here's your quote for today:"",""type"":""info"",""buttons"":""ok"",""showData"":true}"
    }
};
context.AppSteps.AddRange(quoteSteps);
await context.SaveChangesAsync();

var quoteConnections = new List<StepConnection>
{
    new StepConnection
    {
        AppId = quoteApp.Id,
        FromStepId = quoteSteps[0].Id,
        ToStepId = quoteSteps[1].Id,
        FromOutput = "",
        ToInput = ""
    }
};
context.StepConnections.AddRange(quoteConnections);
await context.SaveChangesAsync();
Console.WriteLine($"  ✓ Created (ID: {quoteApp.Id})");

// ============================================
// PRACTICAL APP 5: Open Folder Utility
// Purpose: Command execution example
// ============================================
if (runCommand != null && formInput != null)
{
    Console.WriteLine("Creating Sample: Open Folder...");

    var openFolderApp = new WinWork.Models.App
    {
        Name = "Sample: Open Folder",
        Description = "Enter a folder path to open it in Explorer",
        Icon = "📂",
        IsActive = true
    };
    context.Apps.Add(openFolderApp);
    await context.SaveChangesAsync();

    var openFolderSteps = new List<AppStep>
    {
        new AppStep
        {
            AppId = openFolderApp.Id,
            ComponentTypeId = formInput.Id,
            StepName = "Enter Path",
            StepOrder = 1,
            PositionX = 100,
            PositionY = 150,
            Configuration = @"{""title"":""Open Folder"",""fields"":[{""name"":""path"",""label"":""Folder Path"",""type"":""text"",""required"":true,""placeholder"":""C:\\Users\\...""}]}"
        },
        new AppStep
        {
            AppId = openFolderApp.Id,
            ComponentTypeId = runCommand.Id,
            StepName = "Open Explorer",
            StepOrder = 2,
            PositionX = 400,
            PositionY = 150,
            Configuration = @"{""command"":""explorer ."",""shell"":""cmd"",""timeout"":5000}"
        },
        new AppStep
        {
            AppId = openFolderApp.Id,
            ComponentTypeId = showNotification.Id,
            StepName = "Done",
            StepOrder = 3,
            PositionX = 650,
            PositionY = 150,
            Configuration = @"{""title"":""Opened!"",""message"":""Folder opened in Explorer"",""type"":""success"",""duration"":2}"
        }
    };
    context.AppSteps.AddRange(openFolderSteps);
    await context.SaveChangesAsync();

    var openFolderConnections = new List<StepConnection>
    {
        new StepConnection
        {
            AppId = openFolderApp.Id,
            FromStepId = openFolderSteps[0].Id,
            ToStepId = openFolderSteps[1].Id,
            FromOutput = "",
            ToInput = ""
        },
        new StepConnection
        {
            AppId = openFolderApp.Id,
            FromStepId = openFolderSteps[1].Id,
            ToStepId = openFolderSteps[2].Id,
            FromOutput = "",
            ToInput = ""
        }
    };
    context.StepConnections.AddRange(openFolderConnections);
    await context.SaveChangesAsync();
    Console.WriteLine($"  ✓ Created (ID: {openFolderApp.Id})");
}

// ============================================
// ADVANCED APP: Multi-API Workflow
// Purpose: Complex real-world example
// ============================================
if (dataTransform != null)
{
    Console.WriteLine("Creating Sample: Multi-API Dashboard...");

    var dashApp = new WinWork.Models.App
    {
        Name = "Sample: API Dashboard",
        Description = "Advanced: Fetches data from multiple APIs and combines results",
        Icon = "📊",
        IsActive = true
    };
    context.Apps.Add(dashApp);
    await context.SaveChangesAsync();

    var dashSteps = new List<AppStep>
    {
        new AppStep
        {
            AppId = dashApp.Id,
            ComponentTypeId = showNotification.Id,
            StepName = "Starting...",
            StepOrder = 1,
            PositionX = 50,
            PositionY = 100,
            Configuration = @"{""title"":""Fetching Data"",""message"":""Getting data from multiple APIs..."",""type"":""info"",""duration"":2}"
        },
        new AppStep
        {
            AppId = dashApp.Id,
            ComponentTypeId = httpRequest.Id,
            StepName = "Get Time",
            StepOrder = 2,
            PositionX = 300,
            PositionY = 50,
            Configuration = @"{""url"":""http://worldtimeapi.org/api/ip"",""method"":""GET"",""timeout"":10000}"
        },
        new AppStep
        {
            AppId = dashApp.Id,
            ComponentTypeId = httpRequest.Id,
            StepName = "Get IP Info",
            StepOrder = 3,
            PositionX = 300,
            PositionY = 200,
            Configuration = @"{""url"":""https://api.ipify.org?format=json"",""method"":""GET"",""timeout"":10000}"
        },
        new AppStep
        {
            AppId = dashApp.Id,
            ComponentTypeId = displayModal.Id,
            StepName = "Show Dashboard",
            StepOrder = 4,
            PositionX = 600,
            PositionY = 125,
            Configuration = @"{""title"":""📊 Dashboard"",""message"":""Data from multiple sources:"",""type"":""success"",""buttons"":""ok"",""showData"":true}"
        }
    };
    context.AppSteps.AddRange(dashSteps);
    await context.SaveChangesAsync();

    var dashConnections = new List<StepConnection>
    {
        new StepConnection
        {
            AppId = dashApp.Id,
            FromStepId = dashSteps[0].Id,
            ToStepId = dashSteps[1].Id,
            FromOutput = "",
            ToInput = ""
        },
        new StepConnection
        {
            AppId = dashApp.Id,
            FromStepId = dashSteps[0].Id,
            ToStepId = dashSteps[2].Id,
            FromOutput = "",
            ToInput = ""
        },
        new StepConnection
        {
            AppId = dashApp.Id,
            FromStepId = dashSteps[1].Id,
            ToStepId = dashSteps[3].Id,
            FromOutput = "",
            ToInput = ""
        },
        new StepConnection
        {
            AppId = dashApp.Id,
            FromStepId = dashSteps[2].Id,
            ToStepId = dashSteps[3].Id,
            FromOutput = "",
            ToInput = ""
        }
    };
    context.StepConnections.AddRange(dashConnections);
    await context.SaveChangesAsync();
    Console.WriteLine($"  ✓ Created (ID: {dashApp.Id}) - Shows parallel execution");
}

Console.WriteLine("\n" + new string('=', 50));
Console.WriteLine("=== Sample Apps Created Successfully! ===");
Console.WriteLine(new string('=', 50));
Console.WriteLine("\n📚 LEARNING PATH:");
Console.WriteLine("   1. Hello World     - Start here! Simplest workflow");
Console.WriteLine("   2. Connected Steps - Learn how steps connect");
Console.WriteLine("   3. Web API Request - Fetch data from internet");
Console.WriteLine("   4. User Input      - Collect user input");
Console.WriteLine("   5. Conditions      - Branching logic");
Console.WriteLine("   6. Run Commands    - Execute shell commands");
Console.WriteLine("\n🎯 PRACTICAL EXAMPLES:");
Console.WriteLine("   - Weather Checker  - Real weather API");
Console.WriteLine("   - Quick Note       - Input + clipboard");
Console.WriteLine("   - GitHub Status    - Service status check");
Console.WriteLine("   - Daily Quote      - Random inspiration");
Console.WriteLine("   - Open Folder      - File system utility");
Console.WriteLine("   - API Dashboard    - Advanced multi-source");
Console.WriteLine("\nOpen the App Designer to explore these workflows!");

return 0;

