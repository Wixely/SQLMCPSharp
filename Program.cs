using System.Text.Json;
using System.Text.Json.Nodes;
using DnaX.MCPFab;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using SQLMCPSharp.Configuration;
using SQLMCPSharp.Services;

namespace SQLMCPSharp;

public static class Program
{
    private static readonly SqlEngine[] Engines = [SqlEngine.Mssql, SqlEngine.Mysql, SqlEngine.Sqlite, SqlEngine.Oracle];

    public static async Task<int> Main(string[] args)
    {
        // Content root, the config chain, Kestrel binding, Windows service detection, Serilog,
        // authentication, /healthz, exception handlers and the shutdown path all come from
        // MCPFab. What remains below is only what is actually specific to this server.
        McpFabBuilder builder = McpFabHost.CreateBuilder(
            args,
            new McpFabProduct("SQLMCPSharp", "SQLMCP_", DefaultPort: 5712, LogFilePrefix: "sqlmcp"));

        builder.Services
            .AddOptions<SqlOptions>()
            .Bind(builder.Configuration.GetSection(SqlOptions.SectionName));
        builder.Services.AddSingleton<SqlServerRegistry>();

        // The SDK builds each tool's input schema from its parameter types through a fixed chain of
        // source-generated contexts. The *_query_with_params tools take a Dictionary, which is in
        // none of them, so a trimmed build would throw while the container is built.
        JsonSerializerOptions toolSchema = new(McpJsonUtilities.DefaultOptions);
        toolSchema.TypeInfoResolverChain.Insert(0, Tools.SqlJsonContext.Default);

        // Conditional registration: each engine's tool class is only loaded into the MCP
        // server when its bundle is Enabled. Keeps the tool surface presented to the agent
        // tightly scoped — e.g. a SQLite-only deployment doesn't advertise 60+ mssql/mysql/
        // oracle tools the agent would never be allowed to call.
        SqlOptions sql = builder.Configuration.GetSection(SqlOptions.SectionName).Get<SqlOptions>() ?? new SqlOptions();
        if (sql.Mssql.Enabled) builder.Mcp.WithTools<Tools.MssqlTools>(toolSchema);
        if (sql.Mysql.Enabled) builder.Mcp.WithTools<Tools.MysqlTools>(toolSchema);
        if (sql.Sqlite.Enabled) builder.Mcp.WithTools<Tools.SqliteTools>(toolSchema);
        if (sql.Oracle.Enabled) builder.Mcp.WithTools<Tools.OracleTools>(toolSchema);

        // The database's own error text instead of MCPFab's type-only fallback. Registered after
        // MCPFab's filter, so it runs inside it.
        builder.Services.AddOptions<McpServerOptions>().Configure<ILoggerFactory>((options, loggerFactory) =>
            options.Filters.Request.CallToolFilters.Add(Tools.SqlToolErrors.Create(loggerFactory)));

        builder
            .Banner((services, banner) =>
            {
                SqlServerRegistry registry = services.GetRequiredService<SqlServerRegistry>();
                banner.Line("Read-only", registry.IsReadOnly.ToString());
                banner.Line("Allow destructive", registry.AllowDestructive.ToString());

                foreach (SqlEngine engine in Engines)
                {
                    banner.Line(engine.ToString(), registry.IsEnabled(engine)
                        ? $"enabled ({registry.ListAliases(engine).Count} server(s))"
                        : "disabled");
                }

                foreach (string problem in registry.ConfigurationProblems)
                {
                    banner.Warn(problem);
                }
            })
            .Health(services =>
            {
                SqlServerRegistry registry = services.GetRequiredService<SqlServerRegistry>();
                JsonObject engines = McpJson.Object();
                foreach (SqlEngine engine in Engines)
                {
                    engines.Set(engine.ToString().ToLowerInvariant(), McpJson.Object()
                        .Set("enabled", registry.IsEnabled(engine))
                        .Set("count", registry.ListAliases(engine).Count));
                }

                return McpJson.Object()
                    .Set("path", builder.Server.Path)
                    .Set("readOnly", registry.IsReadOnly)
                    .Set("engines", engines);
            });

        return await builder.Build().RunAsync().ConfigureAwait(false);
    }
}
