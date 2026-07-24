using System.Collections.Generic;
using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class BulkTodoTabStateTests
{
    [Fact]
    public void Format_JoinsIdsWithCommas_PreservingOrder()
    {
        Assert.Equal("3,1,2", BulkTodoTabState.Format(new[] { 3, 1, 2 }));
    }

    [Fact]
    public void Format_EmptyOrNull_ReturnsEmptyString()
    {
        Assert.Equal("", BulkTodoTabState.Format(new int[0]));
        Assert.Equal("", BulkTodoTabState.Format(null!));
    }

    [Fact]
    public void Parse_RoundTripsFormat()
    {
        var ids = BulkTodoTabState.Parse(BulkTodoTabState.Format(new[] { 5, 9, 2 }));
        Assert.Equal(new[] { 5, 9, 2 }, ids);
    }

    [Fact]
    public void Parse_NullOrBlank_ReturnsEmpty()
    {
        Assert.Empty(BulkTodoTabState.Parse(null));
        Assert.Empty(BulkTodoTabState.Parse(""));
        Assert.Empty(BulkTodoTabState.Parse("   "));
    }

    [Fact]
    public void Parse_IgnoresNonNumericAndBlankEntries()
    {
        Assert.Equal(new[] { 1, 2 }, BulkTodoTabState.Parse("1, ,abc,2,"));
    }

    [Fact]
    public void Parse_DeduplicatesPreservingFirstOrder()
    {
        Assert.Equal(new[] { 1, 2, 3 }, BulkTodoTabState.Parse("1,2,1,3,2"));
    }

    [Fact]
    public void Reconcile_DropsIdsThatNoLongerExist()
    {
        var existing = new HashSet<int> { 1, 3 };
        Assert.Equal(new[] { 1, 3 }, BulkTodoTabState.Reconcile(new[] { 1, 2, 3 }, existing));
    }

    [Fact]
    public void Reconcile_PreservesPersistedOrderAndDedupes()
    {
        var existing = new HashSet<int> { 1, 2, 3 };
        Assert.Equal(new[] { 3, 1, 2 }, BulkTodoTabState.Reconcile(new[] { 3, 1, 3, 2 }, existing));
    }

    [Fact]
    public void Reconcile_NullInputs_ReturnEmpty()
    {
        Assert.Empty(BulkTodoTabState.Reconcile(null!, new HashSet<int> { 1 }));
        Assert.Empty(BulkTodoTabState.Reconcile(new[] { 1 }, null!));
    }
}
