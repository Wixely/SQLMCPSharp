using System.Data.Common;
using DnaX.MCPFab;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace SQLMCPSharp.Tools;

/// <summary>
/// Turns a database error escaping a tool into the shared error envelope, with the engine's own
/// text.
/// </summary>
/// <remarks>
/// <para>
/// MCPFab surfaces deliberate refusals (InvalidOperationException, ArgumentException, ...) but
/// reports anything else by type alone, because an arbitrary message may leak secrets. For this
/// server that hides the one thing an agent needs to correct a query: "Invalid object name
/// 'dbo.Userz'", "no such column: nmae", "ORA-00942: table or view does not exist". Before MCPFab
/// it was worse - the caller saw only "An error occurred invoking 'mssql_query'".
/// </para>
/// <para>
/// Every provider's exception derives from <see cref="DbException"/>, so one filter covers all four
/// engines. Those messages are written by the database for the person who sent the statement, and
/// that is the caller. It is registered after MCPFab's filter, which makes it the inner of the two:
/// database errors stop here, everything else carries on outward unchanged.
/// </para>
/// </remarks>
internal static class SqlToolErrors
{
    /// <summary>Renders a database failure as the error envelope.</summary>
    /// <param name="tool">Tool name, echoed so a batch of calls can be told apart.</param>
    /// <param name="exception">What the tool threw.</param>
    internal static string Describe(string tool, DbException exception)
    {
        // Not ErrorCode: for these providers it is the COM HResult (E_FAIL for SQLite), which tells
        // the caller nothing the message does not.
        var detail = McpJson.Object()
            .Set("provider", exception.GetType().Name)
            .Set("sqlState", exception.SqlState);

        return McpJson.Error("sql_error", exception.Message, detail)
            .Set("tool", tool)
            .ToJsonString();
    }

    /// <summary>
    /// Builds the call-tool filter. MCPEXP002 is suppressed here for the same reason MCPFab gives:
    /// the filter pipeline is the only hook that reaches every tool, and keeping the suppression in
    /// this file keeps the dependency on an experimental API greppable.
    /// </summary>
#pragma warning disable MCPEXP002
    internal static McpRequestFilter<CallToolRequestParams, CallToolResult> Create(ILoggerFactory loggerFactory)
    {
        ILogger logger = loggerFactory.CreateLogger(typeof(SqlToolErrors).FullName!);

        return next => async (context, cancellationToken) =>
        {
            try
            {
                return await next(context, cancellationToken).ConfigureAwait(false);
            }
            catch (DbException exception)
            {
                string tool = context.Params?.Name ?? "unknown";
                logger.LogError(exception, "Tool {Tool} failed.", tool);

                return new CallToolResult
                {
                    IsError = true,
                    Content = [new TextContentBlock { Text = Describe(tool, exception) }],
                };
            }
        };
    }
#pragma warning restore MCPEXP002
}
