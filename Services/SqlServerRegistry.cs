using System.Data.Common;
using DnaX.MCPFab;
using Microsoft.Data.Sqlite;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using MySqlConnector;
using Oracle.ManagedDataAccess.Client;
using SQLMCPSharp.Configuration;

namespace SQLMCPSharp.Services;

/// <summary>
/// One <see cref="SqlServerRegistry"/> owns every configured SQL connection across every engine.
/// Tools call <see cref="OpenAsync"/> with an engine + optional alias to get an open
/// <see cref="DbConnection"/> they can run commands against. Alias generation, collision checks
/// and default-alias resolution are the shared MCPFab registry, one per engine, so an entry that
/// omits its alias gets a stable <c>&lt;engine&gt;-N</c> name.
/// </summary>
public sealed class SqlServerRegistry
{
    private readonly SqlOptions _options;
    private readonly Dictionary<SqlEngine, McpFabTargetRegistry<SqlServerEntry>> _byEngine = new();
    private readonly Dictionary<SqlEngine, IReadOnlyDictionary<string, SqlServerEntry>> _aliases = new();

    public SqlServerRegistry(IOptions<SqlOptions> options)
    {
        _options = options.Value;

        List<string> problems = [.. _options.ApplySupersededKeys()];
        foreach (var (engine, bundle) in EnumerateBundles())
        {
            var registry = McpFabTargetRegistry<SqlServerEntry>.Create(
                bundle.Servers,
                bundle.DefaultAlias,
                aliasPrefix: engine.ToString().ToLowerInvariant());

            _byEngine[engine] = registry;

            // Config order, first entry winning a duplicated alias - the registry reports the
            // duplicate as a problem and resolves to the same entry.
            var aliases = new Dictionary<string, SqlServerEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in registry.EnabledEntries)
                aliases.TryAdd(entry.Alias, entry);
            _aliases[engine] = aliases;

            // Problems only matter for an engine that is switched on; a disabled bundle's entries
            // are never resolved.
            if (bundle.Enabled)
                problems.AddRange(registry.Problems.Select(p => $"{engine}: {p}"));
        }

        ConfigurationProblems = problems;
    }

    public SqlOptions Options => _options;
    public bool IsReadOnly => _options.ReadOnly;
    public bool AllowDestructive => _options.AllowDestructive;

    /// <summary>Superseded-key notices and registry problems, surfaced in the startup banner.</summary>
    public IReadOnlyList<string> ConfigurationProblems { get; }

    public bool IsEnabled(SqlEngine engine) => BundleFor(engine).Enabled;

    public IReadOnlyDictionary<string, SqlServerEntry> ListAliases(SqlEngine engine) => _aliases[engine];

    public string? DefaultAlias(SqlEngine engine) => _byEngine[engine].Default?.Alias;

    /// <summary>Throws if the engine isn't enabled — every per-engine tool calls this first.</summary>
    public void RequireEnabled(SqlEngine engine)
    {
        if (!IsEnabled(engine))
            throw new InvalidOperationException(
                $"{engine} engine is disabled. Set Sql:{engine}:Enabled=true to expose its tools.");
    }

    public void RequireWritable(string operation)
    {
        if (_options.ReadOnly)
            throw new InvalidOperationException(
                $"Operation '{operation}' is blocked: server is running in read-only mode (Sql:ReadOnly=true).");
    }

    public void RequireDestructive(string operation)
    {
        if (!_options.AllowDestructive)
            throw new InvalidOperationException(
                $"Operation '{operation}' is destructive (drops / destructive grants) and disabled. Set Sql:AllowDestructive=true to permit it.");
    }

    /// <summary>
    /// Open and return a connection for the given engine + optional alias. Caller owns it
    /// and is responsible for disposing.
    /// </summary>
    public async Task<DbConnection> OpenAsync(SqlEngine engine, string? alias, CancellationToken ct)
    {
        RequireEnabled(engine);
        var resolved = ResolveAlias(engine, alias);
        DbConnection conn = engine switch
        {
            SqlEngine.Mssql => new SqlConnection(resolved.ConnectionString),
            SqlEngine.Mysql => new MySqlConnection(resolved.ConnectionString),
            SqlEngine.Sqlite => new SqliteConnection(resolved.ConnectionString),
            SqlEngine.Oracle => new OracleConnection(resolved.ConnectionString),
            _ => throw new ArgumentOutOfRangeException(nameof(engine)),
        };
        await conn.OpenAsync(ct).ConfigureAwait(false);
        return conn;
    }

    public SqlServerEntry ResolveAlias(SqlEngine engine, string? alias)
    {
        if (_aliases[engine].Count == 0) throw new InvalidOperationException($"No {engine} servers configured.");
        return _byEngine[engine].Resolve(alias);
    }

    private EngineBundle BundleFor(SqlEngine engine) => engine switch
    {
        SqlEngine.Mssql => _options.Mssql,
        SqlEngine.Mysql => _options.Mysql,
        SqlEngine.Sqlite => _options.Sqlite,
        SqlEngine.Oracle => _options.Oracle,
        _ => throw new ArgumentOutOfRangeException(nameof(engine)),
    };

    private IEnumerable<(SqlEngine engine, EngineBundle bundle)> EnumerateBundles()
    {
        yield return (SqlEngine.Mssql, _options.Mssql);
        yield return (SqlEngine.Mysql, _options.Mysql);
        yield return (SqlEngine.Sqlite, _options.Sqlite);
        yield return (SqlEngine.Oracle, _options.Oracle);
    }
}

public enum SqlEngine { Mssql, Mysql, Sqlite, Oracle }
