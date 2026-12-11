using System.Text.Json.Serialization;

namespace SQLMCPSharp.Tools;

/// <summary>
/// Schema metadata for tool parameters whose types the MCP SDK cannot discover once trimmed.
/// </summary>
/// <remarks>
/// The SDK builds each tool's JSON input schema from its parameter types, resolving them through
/// a fixed chain of source-generated contexts. The <c>*_query_with_params</c> tools take a
/// <see cref="Dictionary{TKey, TValue}"/>, which is in none of them, so under PublishTrimmed the
/// server would throw while the DI container is built - before Kestrel starts.
/// </remarks>
[JsonSerializable(typeof(Dictionary<string, object?>))]
internal sealed partial class SqlJsonContext : JsonSerializerContext;
