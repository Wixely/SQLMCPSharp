using Microsoft.Extensions.Options;
using SQLMCPSharp.Configuration;
using SQLMCPSharp.Services;
using Xunit;

namespace SQLMCPSharp.Tests;

public sealed class ConfigurationTests
{
    private static SqlServerRegistry Registry(SqlOptions options) => new(Options.Create(options));

    [Fact]
    public void TheSupersededAllowDangerousKeyIsStillHonoured()
    {
        // An operator who set AllowDangerous=true before the rename must not silently lose it.
        var registry = Registry(new SqlOptions { AllowDangerous = true });

        Assert.True(registry.AllowDestructive);
        Assert.Contains(registry.ConfigurationProblems, p => p.Contains("AllowDangerous"));
    }

    [Fact]
    public void ALegacyFalseDoesNotDowngradeTheCanonicalKey()
    {
        var registry = Registry(new SqlOptions { AllowDestructive = true, AllowDangerous = false });

        Assert.True(registry.AllowDestructive);
        Assert.Empty(registry.ConfigurationProblems);
    }

    [Fact]
    public void DestructiveToolsAreRefusedByDefault()
    {
        var registry = Registry(new SqlOptions { ReadOnly = false });

        var ex = Assert.Throws<InvalidOperationException>(() => registry.RequireDestructive("mssql_drop_object"));
        Assert.Contains("Sql:AllowDestructive", ex.Message);
    }

    [Fact]
    public void AnEntryWithoutAnAliasGetsOneNamedForItsEngine()
    {
        var options = new SqlOptions();
        options.Mssql.Enabled = true;
        options.Mssql.Servers.Add(new SqlServerEntry { ConnectionString = "Server=a" });
        options.Mssql.Servers.Add(new SqlServerEntry { Alias = "named", ConnectionString = "Server=b" });

        var registry = Registry(options);

        Assert.Equal(["mssql-1", "named"], registry.ListAliases(SqlEngine.Mssql).Keys.Order());
        Assert.Equal("mssql-1", registry.DefaultAlias(SqlEngine.Mssql));
    }

    [Fact]
    public void ANamedDefaultIsUsed()
    {
        var options = new SqlOptions();
        options.Oracle.Enabled = true;
        options.Oracle.DefaultAlias = "second";
        options.Oracle.Servers.Add(new SqlServerEntry { Alias = "first" });
        options.Oracle.Servers.Add(new SqlServerEntry { Alias = "second" });

        Assert.Equal("second", Registry(options).ResolveAlias(SqlEngine.Oracle, null).Alias);
    }

    [Fact]
    public void ADuplicateAliasIsReportedForAnEnabledEngineOnly()
    {
        var options = new SqlOptions();
        options.Mysql.Enabled = true;
        options.Mysql.Servers.Add(new SqlServerEntry { Alias = "db", ConnectionString = "one" });
        options.Mysql.Servers.Add(new SqlServerEntry { Alias = "db", ConnectionString = "two" });
        options.Sqlite.Servers.Add(new SqlServerEntry { Alias = "x" });
        options.Sqlite.Servers.Add(new SqlServerEntry { Alias = "x" });

        var registry = Registry(options);

        Assert.Equal("one", registry.ResolveAlias(SqlEngine.Mysql, "db").ConnectionString);
        Assert.Contains(registry.ConfigurationProblems, p => p.StartsWith("Mysql:") && p.Contains("duplicated"));
        Assert.DoesNotContain(registry.ConfigurationProblems, p => p.StartsWith("Sqlite:"));
    }

    [Fact]
    public void ADisabledEngineRefusesWithTheKeyToSet()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Registry(new SqlOptions()).RequireEnabled(SqlEngine.Oracle));

        Assert.Contains("Sql:Oracle:Enabled=true", ex.Message);
    }
}
