# WinWork.Core.Tests

Unit tests for the business logic in **WinWork.Core** and **WinWork.Data**. The suite uses
[xUnit](https://xunit.net/), [Moq](https://github.com/devlooped/moq), and
EF Core's InMemory provider. It targets `net9.0-windows10.0.19041.0` (the same TFM as the
production assemblies).

---

## What this project covers — and what it doesn't

**Covered:** deterministic business logic — workflow components, expression/rule evaluators,
services that can be driven through mocked repositories, and repositories exercised against an
in-memory database.

**Deliberately not covered** (they need a real OS/UI/network and belong in integration tests):

| Area | Why it's excluded |
|---|---|
| `WinWork.UI` (WPF windows, code-behind, view models) | No WPF dispatcher/test host in the suite |
| `GlobalHotkeysService`, `AppHotkeyService` | P/Invoke `RegisterHotKey` needs a message loop |
| `ConPtySessionService`, `ExternalTerminalLauncher`, `SshSessionLauncher` | Spawn real processes / ConPTY |
| `SystemTrayService`, `ToastService`, tray/toast variants | Need a live desktop session + dispatcher |
| `AutoMigrationService`, `SyncService`, `McpServerService` | EF migrations / network I/O / long-running loops |
| `SettingsService.UpdateWindowsStartupAsync` | Writes to the `HKCU` registry |
| `RuleActionExecutor` action dispatch (Webhook/Email/Telegram) | Real HTTP/SMTP connections |

The I/O-bound workflow components that *can* be tested are done so safely: `WriteFileComponent` /
`ReadFileComponent` run against a temp directory (see `Components/FileComponentTests.cs`).

---

## Running the tests

```powershell
# From the repo root. Build + run everything:
dotnet test tests/WinWork.Core.Tests/WinWork.Core.Tests.csproj

# Fast iteration (skip rebuild when the binaries are current):
dotnet test tests/WinWork.Core.Tests/WinWork.Core.Tests.csproj --no-build

# Run a single class or method:
dotnet test tests/WinWork.Core.Tests/WinWork.Core.Tests.csproj --filter "FullyQualifiedName~SwitchComponentTests"
dotnet test tests/WinWork.Core.Tests/WinWork.Core.Tests.csproj --filter "Name=Switch_NoMatch_UsesDefaultOutput"
```

---

## Code coverage

Run the helper script from the repo root:

```powershell
pwsh ./scripts/run-coverage.ps1
```

It collects coverage with Coverlet and prints a per-module summary.

### Why the script copies `System.Windows.Forms.dll`

`WinWork.Core` sets `UseWindowsForms=true`, so it references the **Windows Desktop** framework
(`Microsoft.WindowsDesktop.App`). Coverlet instruments assemblies statically with Mono.Cecil,
which must *resolve* every referenced assembly. `System.Windows.Forms.dll` is a framework
reference that lives under `C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App\<ver>\`,
**not** in the NuGet cache — so Cecil fails with a `CecilAssemblyResolutionException` and
`WinWork.Core` silently drops out of the report. The script copies that DLL into the test `bin`
directory before collecting coverage so Cecil can resolve it.

### Reading the numbers

Coverage for `WinWork.Core` looks low (line coverage in the low-teens). That is expected: a large
share of `WinWork.Core` / the app is OS- and UI-bound code in the "not covered" table above. The
meaningful signal is coverage of the **pure business logic** — components, evaluators, and
services — which is high.

---

## Project layout

```
tests/WinWork.Core.Tests/
├── Components/                 # workflow component tests (Pattern A — pure, no mocks)
├── Services/                   # service tests (Pattern B — Moq) and evaluators
├── Models/                     # POCO / config serialization tests
├── Data/Repositories/          # repository tests (Pattern C — EF InMemory)
├── Helpers/
│   ├── LinkBuilder.cs          # fluent Link test-data builder
│   └── DbContextFactory.cs     # isolated InMemory WinWorkDbContext per test
└── README.md                   # this file
```

---

## Conventions

**Naming:** `[Method/Unit]_[Scenario]_[ExpectedBehavior]`
e.g. `Switch_NoMatch_UsesDefaultOutput`, `Merge_DeepMerge_RecursivelyMergesNestedObjects`.

**Three patterns are in use:**

### Pattern A — pure component (no mocking)
Most `Components/*` tests. Instantiate the component and call `ExecuteAsync(inputs, configJson, ct)`:

```csharp
var outputs = await new SwitchComponent().ExecuteAsync(
    new() { ["value"] = "a" },
    """{"Cases":{"a":"Apple"},"DefaultOutput":"none"}""",
    default);
Assert.Equal("Apple", outputs["output"]);
```

### Pattern B — service with Moq
`MockBehavior.Strict` makes any unexpected call fail loudly:

```csharp
private readonly Mock<ILinkRepository> _repo = new(MockBehavior.Strict);
private readonly LinkService _sut;
public LinkServiceTests() => _sut = new LinkService(_repo.Object, /* ... */);
```

### Pattern C — EF InMemory repository
Each test gets its own database name for isolation (see `Helpers/DbContextFactory.cs`):

```csharp
using var ctx = DbContextFactory.Create();   // unique InMemory DB
var repo = new LinkRepository(ctx);
```

---

## Gotchas (lessons already paid for — read before adding component tests)

1. **`System.Text.Json` is case-sensitive by default.** Components deserialize their config with
   `JsonSerializer.Deserialize<T>(configuration)` and **no** options, so JSON keys must match the
   C# property names exactly — **PascalCase**: `{"VariableName":"x"}`, `{"DeepMerge":true}`,
   `{"Separator":"|"}`. Lowercase keys silently bind to defaults and your test will assert against
   the wrong value.

2. **`object` / `object?` properties come back as `JsonElement`.** When a component config or
   output is typed `object?` and was populated from a JSON string, it is a boxed `JsonElement`,
   not a `string`. Assert with `.ToString()`:
   ```csharp
   Assert.Equal("from_config", outputs["value"]?.ToString());
   ```
   Also avoid `Convert.ToInt32(jsonElement)` — `JsonElement` doesn't implement `IConvertible` and
   it throws. Compare the unwrapped value instead.

3. **Dates: input key is `value`, and parse with `RoundtripKind`.** Date components read the input
   under the `"value"` key. `DateTime.Parse` converts an ISO-8601 `Z` string to *local* time; use
   `DateTimeStyles.RoundtripKind` + `.ToUniversalTime()` for stable UTC assertions:
   ```csharp
   var dt = DateTime.Parse((string)outputs["result"], null, DateTimeStyles.RoundtripKind);
   Assert.Equal(11, dt.ToUniversalTime().Hour);
   ```

4. **Components with an optional `ILogger` constructor** (e.g. `GetCurrentDateTimeComponent`,
   `ComposeComponent`, `VariableGetComponent`, `LoopComponent`, `SwitchComponent`) have **no**
   parameterless constructor. Pass `null`: `new ComposeComponent(null)`.

5. **`WorkflowExecutor` cancellation semantics.** A token that is *already cancelled* before
   execution makes the BFS loop exit cleanly → `result.Success == true` with **no** step results.
   Only cancellation that occurs *mid-step* surfaces as `Success == false`. Test both paths
   distinctly.

6. **File components are sandboxed to `BasePath`.** `ReadFileComponent` / `WriteFileComponent`
   reject any `relativePath` that resolves outside `BasePath`. Tests must use a unique temp
   directory as `BasePath` and clean it up (`IDisposable`). Serialize the config from an anonymous
   object so the Windows backslashes get JSON-escaped:
   ```csharp
   var cfg = JsonSerializer.Serialize(new { BasePath = _tempDir });
   ```

---

## Adding a new component test (Pattern A skeleton)

```csharp
using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

public class MyComponentTests
{
    [Fact]
    public async Task Execute_TypicalInput_ProducesExpectedOutput()
    {
        var outputs = await new MyComponent().ExecuteAsync(
            new() { ["someInput"] = "value" },
            """{"SomeConfigKey":"x"}""",   // PascalCase keys!
            default);

        Assert.Equal("expected", outputs["someOutputKey"]);
    }
}
```

Before writing assertions, open the component's source (`apps/desktop/WinWork.Core/Components/`) and
confirm the exact **input keys**, the **config property names**, and the **output keys** — these
vary per component and are the most common cause of a red test.
