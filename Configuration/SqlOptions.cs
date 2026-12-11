using DnaX.MCPFab;

namespace SQLMCPSharp.Configuration;

/// <summary>
/// Top-level SQLMCPSharp config. One <see cref="EngineBundle"/> per supported DB engine.
/// Setting <c>Enabled=true</c> on a bundle registers its <c>&lt;engine&gt;_*</c> tools with the
/// MCP server at startup; a disabled engine's tools are not advertised at all.
///
/// Each bundle can hold many connection entries with optional aliases. The alias is the
/// stable handle the agent uses to pick a target — e.g. <c>mssql_query(alias="UserDatabase", sql=...)</c>.
/// Missing aliases get auto-generated (<c>mssql-1</c>, <c>mssql-2</c>, …).
/// </summary>
public sealed class SqlOptions
{
    public const string SectionName = "Sql";

    /// <summary>
    /// Master safety switch. When true, every mutating tool (<c>*_execute</c>, <c>*_create_*</c>,
    /// <c>*_alter_*</c>, <c>*_grant</c>, …) is refused. Read tools (<c>*_query</c>, <c>*_list_*</c>,
    /// <c>*_describe_*</c>) stay available. Default true — flip explicitly per environment.
    /// </summary>
    public bool ReadOnly { get; set; } = true;

    /// <summary>
    /// Even with ReadOnly=false, tools that drop databases / users / objects are gated behind
    /// this second switch. Default false — drops require an explicit opt-in.
    /// </summary>
    /// <remarks>Canonical MCPFab name; supersedes <c>AllowDangerous</c>.</remarks>
    public bool AllowDestructive { get; set; }

    /// <summary>Per-query timeout in seconds. Applied via <c>DbCommand.CommandTimeout</c>.</summary>
    public int CommandTimeoutSeconds { get; set; } = 30;

    /// <summary>Max rows returned by <c>*_query</c>. Larger result sets are truncated with a flag.</summary>
    public int MaxRows { get; set; } = 1000;

    /// <summary>Max characters returned per cell before the tool truncates and flags. Keeps a single CLOB from blowing the agent's context.</summary>
    public int MaxCellChars { get; set; } = 8000;

    public EngineBundle Mssql { get; set; } = new();
    public EngineBundle Mysql { get; set; } = new();
    public EngineBundle Sqlite { get; set; } = new();
    public EngineBundle Oracle { get; set; } = new();

    // --- Superseded keys -----------------------------------------------------------------
    // Still bound, still shipped in SQLMCPSharp.json, and still honoured. They cannot simply
    // be deleted: MCPHub's config merge takes object keys from the NEW shipped default, so a key
    // absent from it is dropped from the user's file on update. Removing this before a release
    // that ships both would silently discard an operator's explicit safety setting.

    /// <summary>Superseded by <see cref="AllowDestructive"/>. Honoured when set to true.</summary>
    public bool? AllowDangerous { get; set; }

    /// <summary>
    /// Folds superseded keys into their canonical properties, returning a message for each so the
    /// operator is told at startup rather than discovering it when a gate behaves unexpectedly.
    /// </summary>
    public IReadOnlyList<string> ApplySupersededKeys()
    {
        List<string> notices = [];

        // Stricter wins: a legacy true must not be silently downgraded by a canonical default.
        if (AllowDangerous is true && !AllowDestructive)
        {
            AllowDestructive = true;
            notices.Add("Sql:AllowDangerous is superseded by Sql:AllowDestructive. The old key was honoured; move your setting across.");
        }

        return notices;
    }
}

public sealed class EngineBundle
{
    /// <summary>Master enable for this engine. When false, its <c>&lt;engine&gt;_*</c> tools are not registered.</summary>
    public bool Enabled { get; set; } = false;

    /// <summary>
    /// Alias of the connection picked when a tool omits its <c>alias</c> argument.
    /// Falls back to the first entry in <see cref="Servers"/> when blank.
    /// </summary>
    public string? DefaultAlias { get; set; }

    /// <summary>Configured connection entries for this engine.</summary>
    public List<SqlServerEntry> Servers { get; set; } = new();
}

/// <summary>One configured connection.</summary>
/// <remarks>
/// <c>Alias</c>, <c>Description</c> and <c>Enabled</c> come from <see cref="McpFabTargetEntry"/>,
/// which is the registry shape five servers had each written separately.
/// </remarks>
public sealed class SqlServerEntry : McpFabTargetEntry
{
    /// <summary>Provider-specific connection string (e.g. <c>Server=…;Database=…;Trusted_Connection=true;</c> for MSSQL).</summary>
    public string ConnectionString { get; set; } = "";
}
