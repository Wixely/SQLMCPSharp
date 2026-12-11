using System.Data.Common;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SQLMCPSharp.Services;
using SQLMCPSharp.Tools;
using Xunit;

namespace SQLMCPSharp.Tests;

/// <summary>
/// The McpJson payloads must keep the shape the reflection-based serializer produced: member
/// order, omitted null members, and null cells kept inside rows.
/// </summary>
public sealed class PayloadTests : IClassFixture<SqliteFixture>
{
    private readonly SqliteFixture _db;

    public PayloadTests(SqliteFixture db) => _db = db;

    [Fact]
    public async Task AQueryKeepsItsShape()
    {
        string payload = await SqliteTools.Query(_db.Registry, "SELECT id, name, score, photo FROM people ORDER BY id");

        // Byte-for-byte what the pre-MCPFab build returned for this query.
        Assert.Equal(
            """{"columns":["id","name","score","photo"],"types":["Int64","String","Double","Byte[]"],"rowCount":2,"truncated":false,"cellsTruncated":0,"rows":[{"id":1,"name":"Ann","score":9.5,"photo":"AQI="},{"id":2,"name":"Bob","score":null,"photo":null}]}""",
            payload);
    }

    [Fact]
    public async Task AnExplicitAliasIsEchoedFirst()
    {
        string payload = await SqliteTools.Query(_db.Registry, "SELECT 1 AS one", alias: "seed");

        Assert.StartsWith("""{"alias":"seed","columns":""", payload);
    }

    [Fact]
    public void ServersListTheDefaultAndEveryAlias()
    {
        Assert.Equal(
            """{"defaultAlias":"seed","servers":[{"alias":"seed","description":""}]}""",
            SqliteTools.ListServers(_db.Registry));
    }

    [Fact]
    public void AMissingRowIsOmittedRatherThanWrittenAsNull()
    {
        Assert.Null(SqlJson.Row(null));
    }

    [Fact]
    public void ADatabaseErrorCarriesTheEnginesOwnText()
    {
        DbException error = new SqliteException("SQLite Error 1: 'no such table: missing'.", 1);

        var envelope = JsonDocument.Parse(SqlToolErrors.Describe("sqlite_query", error)).RootElement;

        Assert.False(envelope.GetProperty("ok").GetBoolean());
        Assert.Equal("sql_error", envelope.GetProperty("code").GetString());
        Assert.Contains("no such table: missing", envelope.GetProperty("error").GetString());
        Assert.Equal("SqliteException", envelope.GetProperty("detail").GetProperty("provider").GetString());
        Assert.Equal("sqlite_query", envelope.GetProperty("tool").GetString());
    }

    [Fact]
    public async Task AnUnknownAliasNamesTheConfiguredOnes()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _db.Registry.OpenAsync(SqlEngine.Sqlite, "nope", CancellationToken.None));

        Assert.Contains("nope", ex.Message);
        Assert.Contains("seed", ex.Message);
    }
}
