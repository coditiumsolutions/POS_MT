using Microsoft.EntityFrameworkCore;
using POS_MT.Data;

namespace POS_MT.Services;

public interface IUserSchemaService
{
    Task EnsureSchemaAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Ensures Users.TerminalName / Users.Branch exist and RoleName is wide enough for "Administrator".
/// Missing columns or a short RoleName cause /Users/Index (and login) to fail on older databases.
/// </summary>
public sealed class UserSchemaService : IUserSchemaService
{
    private readonly POSDbContext _db;
    private bool _ready;

    public UserSchemaService(POSDbContext db) => _db = db;

    public async Task EnsureSchemaAsync(CancellationToken cancellationToken = default)
    {
        if (_ready)
            return;

        try
        {
            if (_db.Database.IsSqlite())
            {
                await EnsureSqliteColumnAsync("Users", "TerminalName",
                    "ALTER TABLE Users ADD COLUMN TerminalName TEXT NULL", cancellationToken);
                await EnsureSqliteColumnAsync("Users", "Branch",
                    "ALTER TABLE Users ADD COLUMN Branch TEXT NULL", cancellationToken);
            }
            else
            {
                await _db.Database.ExecuteSqlRawAsync("""
                    IF COL_LENGTH(N'dbo.Users', N'TerminalName') IS NULL
                        ALTER TABLE dbo.Users ADD [TerminalName] NVARCHAR(100) NULL;
                    """, cancellationToken);
                await _db.Database.ExecuteSqlRawAsync("""
                    IF COL_LENGTH(N'dbo.Users', N'Branch') IS NULL
                        ALTER TABLE dbo.Users ADD [Branch] NVARCHAR(150) NULL;
                    """, cancellationToken);
                // Legacy RoleName may be too short for "Administrator" (e.g. NVARCHAR(10)).
                await _db.Database.ExecuteSqlRawAsync("""
                    IF COL_LENGTH(N'dbo.Users', N'RoleName') IS NOT NULL
                       AND COL_LENGTH(N'dbo.Users', N'RoleName') < 50
                    BEGIN
                        ALTER TABLE dbo.Users ALTER COLUMN [RoleName] NVARCHAR(50) NOT NULL;
                    END
                    """, cancellationToken);
            }

            _ready = true;
        }
        catch
        {
            // Leave _ready false so a later request retries.
        }
    }

    private async Task EnsureSqliteColumnAsync(string table, string column, string alterSql, CancellationToken ct)
    {
        var conn = _db.Database.GetDbConnection();
        await _db.Database.OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({table})";
        var found = false;
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                if (string.Equals(reader["name"]?.ToString(), column, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }
        }

        if (!found)
            await _db.Database.ExecuteSqlRawAsync(alterSql, ct);
    }
}
