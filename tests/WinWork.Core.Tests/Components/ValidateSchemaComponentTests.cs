using System.Text.Json;
using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

public class ValidateSchemaComponentTests
{
    private static Task<Dictionary<string, object>> Run(object? obj, string requiredFields) =>
        new ValidateSchemaComponent().ExecuteAsync(
            obj != null
                ? new Dictionary<string, object> { ["object"] = obj }
                : new Dictionary<string, object>(),
            JsonSerializer.Serialize(new { RequiredFields = requiredFields }));

    [Fact]
    public async Task Execute_AllRequiredFieldsPresent_IsValidTrue()
    {
        var obj = new Dictionary<string, object> { ["name"] = "Alice", ["age"] = 30 };
        var result = await Run(obj, "name,age");
        Assert.True((bool)result["isValid"]);
    }

    [Fact]
    public async Task Execute_MissingOneField_IsValidFalse()
    {
        var obj = new Dictionary<string, object> { ["name"] = "Alice" };
        var result = await Run(obj, "name,age");
        Assert.False((bool)result["isValid"]);
    }

    [Fact]
    public async Task Execute_MissingField_ErrorsContainFieldName()
    {
        var obj = new Dictionary<string, object> { ["name"] = "Alice" };
        var result = await Run(obj, "name,age");
        var errors = (List<string>)result["errors"];
        Assert.Contains(errors, e => e.Contains("age"));
    }

    [Fact]
    public async Task Execute_MissingMultipleFields_AllErrorsListed()
    {
        var obj = new Dictionary<string, object>();
        var result = await Run(obj, "name,age,email");
        var errors = (List<string>)result["errors"];
        Assert.Equal(3, errors.Count);
    }

    [Fact]
    public async Task Execute_EmptyRequiredFields_IsValidTrue()
    {
        var obj = new Dictionary<string, object> { ["name"] = "Alice" };
        var result = await Run(obj, "");
        Assert.True((bool)result["isValid"]);
    }

    [Fact]
    public async Task Execute_NullObject_IsValidFalse()
    {
        var result = await Run(null, "name");
        Assert.False((bool)result["isValid"]);
    }

    [Fact]
    public async Task Execute_ValidObject_ErrorsListIsEmpty()
    {
        var obj = new Dictionary<string, object> { ["name"] = "Alice" };
        var result = await Run(obj, "name");
        var errors = (List<string>)result["errors"];
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Execute_WhitespacePaddedFields_TrimmedAndChecked()
    {
        var obj = new Dictionary<string, object> { ["name"] = "Alice" };
        var result = await Run(obj, " name , age ");
        Assert.False((bool)result["isValid"]);
        var errors = (List<string>)result["errors"];
        Assert.Contains(errors, e => e.Contains("age"));
    }
}
