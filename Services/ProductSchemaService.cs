using Microsoft.EntityFrameworkCore;
using POS_MT.Data;

namespace POS_MT.Services;

public interface IProductSchemaService
{
    Task EnsureSchemaAsync(CancellationToken cancellationToken = default);
}

/// <summary>Ensures Products.PosQuantityStep exists (fractional POS add qty, e.g. 0.5 / 1.5).</summary>
public sealed class ProductSchemaService : IProductSchemaService
{
    private readonly POSDbContext _db;
    private bool _ready;

    public ProductSchemaService(POSDbContext db) => _db = db;

    public async Task EnsureSchemaAsync(CancellationToken cancellationToken = default)
    {
        if (_ready)
            return;

        try
        {
            if (_db.Database.IsSqlite())
            {
                await EnsureSqliteColumnAsync(
                    "Products",
                    "PosQuantityStep",
                    "ALTER TABLE Products ADD COLUMN PosQuantityStep REAL NOT NULL DEFAULT 1",
                    cancellationToken);
            }
            else
            {
                // ALTER + UPDATE must be separate batches — SQL Server cannot use a new column in the same batch.
                await _db.Database.ExecuteSqlRawAsync("""
                    IF COL_LENGTH(N'dbo.Products', N'PosQuantityStep') IS NULL
                        ALTER TABLE dbo.Products ADD [PosQuantityStep] DECIMAL(18, 3) NOT NULL
                            CONSTRAINT DF_Products_PosQuantityStep DEFAULT (1);
                    """, cancellationToken);

                await _db.Database.ExecuteSqlRawAsync("""
                    IF COL_LENGTH(N'dbo.Products', N'PosQuantityStep') IS NOT NULL
                    BEGIN
                        UPDATE p
                        SET p.PosQuantityStep = 0.5
                        FROM dbo.Products p
                        INNER JOIN dbo.ProductUnits u ON u.[uid] = p.[UnitUID]
                        WHERE p.PosQuantityStep = 1
                          AND (
                              u.UnitCode IN (N'KG', N'LTR', N'L', N'ML', N'GM')
                              OR u.UnitName LIKE N'%kilo%'
                              OR u.UnitName LIKE N'%liter%'
                              OR u.UnitName LIKE N'%litre%'
                              OR u.UnitName LIKE N'%gram%'
                          );
                    END
                    """, cancellationToken);
            }

            _ready = true;
        }
        catch
        {
            // Retry on a later request if the DB was briefly unavailable.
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
