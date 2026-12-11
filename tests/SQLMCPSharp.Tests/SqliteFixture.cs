using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using SQLMCPSharp.Configuration;
using SQLMCPSharp.Services;

namespace SQLMCPSharp.Tests;

/// <summary>A registry with one SQLite alias over a throwaway database file.</summary>
public sealed class SqliteFixture : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"sqlmcp-tests-{Guid.NewGuid():N}.db");

    public SqliteFixture()
    {
        using (var conn = new SqliteConnection($"Data Source={_path}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE people (id INTEGER PRIMARY KEY, name TEXT NOT NULL, score REAL, photo BLOB);
                INSERT INTO people VALUES (1, 'Ann', 9.5, x'0102');
                INSERT INTO people VALUES (2, 'Bob', NULL, NULL);
                """;
            cmd.ExecuteNonQuery();
        }

        var options = new SqlOptions();
        options.Sqlite.Enabled = true;
        // Pooling off, so Dispose can delete the file rather than racing a pooled handle.
        options.Sqlite.Servers.Add(new SqlServerEntry { Alias = "seed", ConnectionString = $"Data Source={_path};Pooling=False" });
        Registry = new SqlServerRegistry(Options.Create(options));
    }

    public SqlServerRegistry Registry { get; }

    public void Dispose()
    {
        try { File.Delete(_path); } catch (IOException) { }
    }
}
