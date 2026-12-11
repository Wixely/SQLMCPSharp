using System.Text.Json.Nodes;
using DnaX.MCPFab;
using SQLMCPSharp.Services;

namespace SQLMCPSharp.Tools;

/// <summary>
/// The payload shapes every engine's tools share, built with <see cref="McpJson"/>.
/// </summary>
/// <remarks>
/// Replaces <c>JsonSerializer.Serialize(new { ... })</c>, which returns <c>{}</c> once trimmed.
/// Property order and null handling match what the reflection-based serializer produced: members
/// appear in declaration order, and a null member is omitted (<c>WhenWritingNull</c>). A cell
/// value is converted by <see cref="McpJson.Scalar"/>, so a provider type the switch does not
/// know is written as its string form rather than reflected over.
/// </remarks>
internal static class SqlJson
{
    /// <summary>A result set as an array of column-name-to-value objects.</summary>
    public static JsonArray Rows(IEnumerable<Dictionary<string, object?>> rows) =>
        McpJson.Array(rows, row => Row(row));

    /// <summary>One row, or null when there is none - so the member is omitted, as before.</summary>
    public static JsonObject? Row(Dictionary<string, object?>? row) =>
        row is null ? null : McpJson.Map(row, McpJson.Scalar);

    /// <summary>A list of strings, such as column names or plan lines.</summary>
    public static JsonArray Strings(IEnumerable<string> values) =>
        McpJson.Array(values, value => JsonValue.Create(value));

    /// <summary>The <c>*_list_servers</c> payload.</summary>
    public static string Servers(SqlServerRegistry reg, SqlEngine engine)
    {
        reg.RequireEnabled(engine);
        return McpJson.Object()
            .Set("defaultAlias", reg.DefaultAlias(engine))
            .Set("servers", McpJson.Array(
                reg.ListAliases(engine).Values,
                s => McpJson.Object().Set("alias", s.Alias).Set("description", s.Description)))
            .ToJsonString();
    }

    /// <summary>The <c>*_query</c> and <c>*_query_with_params</c> payload.</summary>
    public static string Query(string? alias, QueryResult result) =>
        McpJson.Object()
            .Set("alias", alias)
            .Set("columns", Strings(result.Columns))
            .Set("types", Strings(result.ColumnTypes))
            .Set("rowCount", result.RowCount)
            .Set("truncated", result.Truncated)
            .Set("cellsTruncated", result.CellsTruncated)
            .Set("rows", Rows(result.Rows))
            .ToJsonString();

    /// <summary>The <c>*_test_connection</c> payload.</summary>
    public static string Connection(string? alias, bool ok, long elapsedMs, string? error = null) =>
        McpJson.Object()
            .Set("alias", alias)
            .Set("ok", ok)
            .Set("elapsedMs", elapsedMs)
            .Set("error", error)
            .ToJsonString();
}
