using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tms.Shared.Abstractions.Exceptions;

namespace Tms.Shared.Infrastructure.Data;

/// <summary>
/// Gapless document numbering per series and year: counter row locked with SELECT ... FOR UPDATE inside
/// the caller's transaction (never MAX+1). Table: {schema}.number_series(series, year, next_value).
/// </summary>
public static class NumberSeries
{
    public static async Task<long> NextAsync(ModuleDbContext db, string series, int year, CancellationToken ct)
    {
        db.EnlistInSharedTransaction();
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Number series must be used inside a transaction (IUnitOfWork).");
        var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        var schema = db.Schema;
        await using (var ins = new NpgsqlCommand(
            $"INSERT INTO \"{schema}\".number_series (series, year, next_value) VALUES (@s, @y, 1) ON CONFLICT (series, year) DO NOTHING", conn))
        {
            ins.Parameters.AddWithValue("s", series);
            ins.Parameters.AddWithValue("y", year);
            await ins.ExecuteNonQueryAsync(ct);
        }
        long value;
        await using (var sel = new NpgsqlCommand(
            $"SELECT next_value FROM \"{schema}\".number_series WHERE series = @s AND year = @y FOR UPDATE", conn))
        {
            sel.Parameters.AddWithValue("s", series);
            sel.Parameters.AddWithValue("y", year);
            value = (long)(await sel.ExecuteScalarAsync(ct) ?? throw new ConflictException("numbering", "Number series is not available."));
        }
        await using (var upd = new NpgsqlCommand(
            $"UPDATE \"{schema}\".number_series SET next_value = next_value + 1 WHERE series = @s AND year = @y", conn))
        {
            upd.Parameters.AddWithValue("s", series);
            upd.Parameters.AddWithValue("y", year);
            await upd.ExecuteNonQueryAsync(ct);
        }
        return value;
    }
}

/// <summary>Counter row entity, so each module's migration creates its own number_series table.</summary>
public sealed class NumberSeriesRow
{
    public string Series { get; set; } = "";
    public int Year { get; set; }
    public long NextValue { get; set; }

    public static void Configure(ModelBuilder b) => b.Entity<NumberSeriesRow>(e =>
    {
        e.ToTable("number_series");
        e.HasKey(x => new { x.Series, x.Year });
        e.Property(x => x.Series).HasMaxLength(20);
    });
}
