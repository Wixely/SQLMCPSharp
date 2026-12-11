using System.Text.Json;
using SQLMCPSharp.Services;
using SQLMCPSharp.Tools;
using Xunit;

namespace SQLMCPSharp.Tests;

/// <summary>
/// The *_query_with_params tools receive their values as JsonElement, because the parameter is
/// typed object. Before the fix every call failed - whatever the value - with nothing but
/// "An error occurred invoking" reaching the caller.
/// </summary>
public sealed class ParameterBindingTests : IClassFixture<SqliteFixture>
{
    private readonly SqliteFixture _db;

    public ParameterBindingTests(SqliteFixture db) => _db = db;

    /// <summary>The argument dictionary exactly as the MCP SDK builds it from the request.</summary>
    private static Dictionary<string, object?> Arguments(string json) =>
        JsonDocument.Parse(json).RootElement.EnumerateObject()
            .ToDictionary(property => property.Name, property => (object?)property.Value.Clone());

    [Fact]
    public async Task AParameterisedQueryBindsJsonValues()
    {
        string payload = await SqliteTools.QueryWithParams(
            _db.Registry,
            "SELECT name FROM people WHERE id = @id",
            Arguments("""{ "@id": 1 }"""));

        var rows = JsonDocument.Parse(payload).RootElement.GetProperty("rows");
        Assert.Equal("Ann", Assert.Single(rows.EnumerateArray()).GetProperty("name").GetString());
    }

    [Fact]
    public async Task ANullParameterMatchesNull()
    {
        string payload = await SqliteTools.QueryWithParams(
            _db.Registry,
            "SELECT name FROM people WHERE score IS @score",
            Arguments("""{ "score": null }"""));

        var rows = JsonDocument.Parse(payload).RootElement.GetProperty("rows");
        Assert.Equal("Bob", Assert.Single(rows.EnumerateArray()).GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("\"text\"", "text")]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("42", 42L)]
    [InlineData("-7", -7L)]
    [InlineData("null", null)]
    public void JsonScalarsBecomeClrValues(string json, object? expected)
    {
        Assert.Equal(expected, SqlRunner.ToDbValue(JsonDocument.Parse(json).RootElement.Clone()));
    }

    [Fact]
    public void AFractionKeepsItsExactDecimalValue()
    {
        // decimal, not double: 0.1 must reach a DECIMAL column as 0.1, not 0.1000000000000000055.
        Assert.Equal(0.1m, SqlRunner.ToDbValue(JsonDocument.Parse("0.1").RootElement.Clone()));
    }

    [Fact]
    public void AnObjectOrArrayIsPassedAsItsJsonText()
    {
        Assert.Equal("""{"a":1}""", SqlRunner.ToDbValue(JsonDocument.Parse("""{"a":1}""").RootElement.Clone()));
        Assert.Equal("[1,2]", SqlRunner.ToDbValue(JsonDocument.Parse("[1,2]").RootElement.Clone()));
    }

    [Fact]
    public void AValueThatIsAlreadyClrIsLeftAlone()
    {
        Assert.Equal(5, SqlRunner.ToDbValue(5));
        Assert.Null(SqlRunner.ToDbValue(null));
    }
}
