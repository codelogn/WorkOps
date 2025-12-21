using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WinWork.Data;
using WinWork.Models;

Console.WriteLine("=== Sample Apps Seeding Tool ===\n");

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

Console.WriteLine("\nSeeding sample apps with component flows...\n");

// Get component types
var httpRequest = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "http_request");
var displayModal = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "display_modal");
var showNotification = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "show_notification");
var condition = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "condition");
var setVariable = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "set_variable");
var stringConcat = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "string_concat");
var mathOperation = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "math_operation");
var getCurrentDateTime = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "get_current_datetime");
var delay = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "delay");
var textInput = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "text_input");

if (httpRequest == null || displayModal == null || showNotification == null)
{
    Console.WriteLine("ERROR: Required component types not found!");
    return 1;
}

// Delete existing sample apps
var existingSamples = await context.Apps
    .Where(a => a.Name.StartsWith("Sample:") || 
                a.Name == "Weather Checker" || 
                a.Name == "Math Calculator" || 
                a.Name == "Daily Greeting" || 
                a.Name == "Delayed Notification")
    .ToListAsync();

if (existingSamples.Any())
{
    Console.WriteLine($"Deleting {existingSamples.Count} existing sample apps...");
    context.Apps.RemoveRange(existingSamples);
    await context.SaveChangesAsync();
}

// ============================================
// Sample App 1: Weather Checker
// ============================================
Console.WriteLine("Creating Sample App 1: Weather Checker...");

var weatherApp = new WinWork.Models.App
{
    Name = "Sample: Weather Checker",
    Description = "Fetches weather data and displays it",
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
        Configuration = @"{""url"":""https://wttr.in/?format=j1"",""method"":""GET"",""timeout"":10000}"
    },
    new AppStep
    {
        AppId = weatherApp.Id,
        ComponentTypeId = displayModal.Id,
        StepName = "Show Weather",
        StepOrder = 2,
        PositionX = 400,
        PositionY = 100,
        Configuration = @"{""title"":""Weather Update"",""message"":""Weather data received!"",""type"":""info"",""buttons"":""ok"",""showData"":true}"
    }
};

context.AppSteps.AddRange(weatherSteps);
await context.SaveChangesAsync();

Console.WriteLine($"  ✓ Created Weather Checker (ID: {weatherApp.Id}) with {weatherSteps.Count} steps");

// ============================================
// Sample App 2: Math Calculator
// ============================================
if (mathOperation != null && setVariable != null && stringConcat != null)
{
    Console.WriteLine("Creating Sample App 2: Math Calculator...");

    var mathApp = new WinWork.Models.App
    {
        Name = "Sample: Math Calculator",
        Description = "Performs math operations and shows results",
        Icon = "🔢",
        IsActive = true
    };
    context.Apps.Add(mathApp);
    await context.SaveChangesAsync();

    var mathSteps = new List<AppStep>
    {
        new AppStep
        {
            AppId = mathApp.Id,
            ComponentTypeId = setVariable.Id,
            StepName = "Set Number 1",
            StepOrder = 1,
            PositionX = 50,
            PositionY = 50,
            Configuration = @"{""variableName"":""num1"",""value"":""10""}"
        },
        new AppStep
        {
            AppId = mathApp.Id,
            ComponentTypeId = setVariable.Id,
            StepName = "Set Number 2",
            StepOrder = 2,
            PositionX = 50,
            PositionY = 150,
            Configuration = @"{""variableName"":""num2"",""value"":""5""}"
        },
        new AppStep
        {
            AppId = mathApp.Id,
            ComponentTypeId = mathOperation.Id,
            StepName = "Add Numbers",
            StepOrder = 3,
            PositionX = 250,
            PositionY = 100,
            Configuration = @"{""operation"":""add""}"
        },
        new AppStep
        {
            AppId = mathApp.Id,
            ComponentTypeId = stringConcat.Id,
            StepName = "Format Result",
            StepOrder = 4,
            PositionX = 450,
            PositionY = 100,
            Configuration = @"{""separator"":"" = ""}"
        },
        new AppStep
        {
            AppId = mathApp.Id,
            ComponentTypeId = displayModal.Id,
            StepName = "Show Result",
            StepOrder = 5,
            PositionX = 650,
            PositionY = 100,
            Configuration = @"{""title"":""Calculation Result"",""message"":""The result is shown below"",""type"":""success"",""buttons"":""ok"",""showData"":true}"
        }
    };

    context.AppSteps.AddRange(mathSteps);
    await context.SaveChangesAsync();

    Console.WriteLine($"  ✓ Created Math Calculator (ID: {mathApp.Id}) with {mathSteps.Count} steps");
}

// ============================================
// Sample App 3: Daily Greeting
// ============================================
if (getCurrentDateTime != null && condition != null)
{
    Console.WriteLine("Creating Sample App 3: Daily Greeting...");

    var greetingApp = new WinWork.Models.App
    {
        Name = "Sample: Daily Greeting",
        Description = "Shows time-based greeting with notification",
        Icon = "👋",
        IsActive = true
    };
    context.Apps.Add(greetingApp);
    await context.SaveChangesAsync();

    var greetingSteps = new List<AppStep>
    {
        new AppStep
        {
            AppId = greetingApp.Id,
            ComponentTypeId = getCurrentDateTime.Id,
            StepName = "Get Current Time",
            StepOrder = 1,
            PositionX = 100,
            PositionY = 100,
            Configuration = @"{""format"":""HH:mm:ss"",""useUtc"":false}"
        },
        new AppStep
        {
            AppId = greetingApp.Id,
            ComponentTypeId = showNotification.Id,
            StepName = "Show Greeting",
            StepOrder = 2,
            PositionX = 350,
            PositionY = 100,
            Configuration = @"{""title"":""Good Day!"",""message"":""Have a great day! Current time: {{formatted}}"",""type"":""info"",""duration"":5}"
        }
    };

    context.AppSteps.AddRange(greetingSteps);
    await context.SaveChangesAsync();

    Console.WriteLine($"  ✓ Created Daily Greeting (ID: {greetingApp.Id}) with {greetingSteps.Count} steps");
}

// ============================================
// Sample App 4: Delayed Notification
// ============================================
if (delay != null)
{
    Console.WriteLine("Creating Sample App 4: Delayed Notification...");

    var delayApp = new WinWork.Models.App
    {
        Name = "Sample: Delayed Notification",
        Description = "Waits 3 seconds then shows a notification",
        Icon = "⏱️",
        IsActive = true
    };
    context.Apps.Add(delayApp);
    await context.SaveChangesAsync();

    var delaySteps = new List<AppStep>
    {
        new AppStep
        {
            AppId = delayApp.Id,
            ComponentTypeId = showNotification.Id,
            StepName = "Starting Timer",
            StepOrder = 1,
            PositionX = 100,
            PositionY = 100,
            Configuration = @"{""title"":""Timer Started"",""message"":""Waiting 3 seconds..."",""type"":""info"",""duration"":3}"
        },
        new AppStep
        {
            AppId = delayApp.Id,
            ComponentTypeId = delay.Id,
            StepName = "Wait 3 Seconds",
            StepOrder = 2,
            PositionX = 350,
            PositionY = 100,
            Configuration = @"{""durationMs"":3000}"
        },
        new AppStep
        {
            AppId = delayApp.Id,
            ComponentTypeId = showNotification.Id,
            StepName = "Timer Complete",
            StepOrder = 3,
            PositionX = 600,
            PositionY = 100,
            Configuration = @"{""title"":""Timer Complete!"",""message"":""3 seconds have elapsed"",""type"":""success"",""duration"":5}"
        }
    };

    context.AppSteps.AddRange(delaySteps);
    await context.SaveChangesAsync();

    Console.WriteLine($"  ✓ Created Delayed Notification (ID: {delayApp.Id}) with {delaySteps.Count} steps");
}

// ============================================
// Sample App 5: Simple Notification
// ============================================
Console.WriteLine("Creating Sample App 5: Simple Notification...");

var simpleApp = new WinWork.Models.App
{
    Name = "Sample: Simple Notification",
    Description = "Shows a simple notification (minimal test)",
    Icon = "🔔",
    IsActive = true
};
context.Apps.Add(simpleApp);
await context.SaveChangesAsync();

var simpleSteps = new List<AppStep>
{
    new AppStep
    {
        AppId = simpleApp.Id,
        ComponentTypeId = showNotification.Id,
        StepName = "Hello World",
        StepOrder = 1,
        PositionX = 200,
        PositionY = 150,
        Configuration = @"{""title"":""Hello!"",""message"":""This is a test notification"",""type"":""info"",""duration"":5}"
    }
};

context.AppSteps.AddRange(simpleSteps);
await context.SaveChangesAsync();

Console.WriteLine($"  ✓ Created Simple Notification (ID: {simpleApp.Id}) with {simpleSteps.Count} step");

// ============================================
// Sample App 6: User Input Flow
// ============================================
if (textInput != null)
{
    Console.WriteLine("Creating Sample App 6: User Input Flow...");

    var inputApp = new WinWork.Models.App
    {
        Name = "Sample: User Input Flow",
        Description = "Gets user input and displays it",
        Icon = "📝",
        IsActive = true
    };
    context.Apps.Add(inputApp);
    await context.SaveChangesAsync();

    var inputSteps = new List<AppStep>
    {
        new AppStep
        {
            AppId = inputApp.Id,
            ComponentTypeId = textInput.Id,
            StepName = "Ask Name",
            StepOrder = 1,
            PositionX = 100,
            PositionY = 100,
            Configuration = @"{""prompt"":""What is your name?"",""defaultValue"":"""",""placeholder"":""Enter your name""}"
        },
        new AppStep
        {
            AppId = inputApp.Id,
            ComponentTypeId = displayModal.Id,
            StepName = "Greet User",
            StepOrder = 2,
            PositionX = 400,
            PositionY = 100,
            Configuration = @"{""title"":""Welcome!"",""message"":""Hello {{text}}!"",""type"":""success"",""buttons"":""ok""}"
        }
    };

    context.AppSteps.AddRange(inputSteps);
    await context.SaveChangesAsync();

    Console.WriteLine($"  ✓ Created User Input Flow (ID: {inputApp.Id}) with {inputSteps.Count} steps");
}

Console.WriteLine("\n=== Complete ===");
Console.WriteLine($"Created 6 sample apps with various component flows");
Console.WriteLine("You can now test these apps in the App Designer!");

return 0;

