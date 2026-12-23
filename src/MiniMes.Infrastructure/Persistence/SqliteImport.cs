using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using MiniMes.Core.Audit;
using MiniMes.Core.Common;

namespace MiniMes.Infrastructure.Persistence;

/// <summary>SQLite 파일의 모든 데이터를 비어 있는 SQL Server DB 로 옮긴다. 전부 옮기거나, 하나도 옮기지 않는다. (EP17)</summary>
public static class SqliteImport
{
    private const int BatchSize = 5000;

    public static async Task<IReadOnlyList<(string Table, int Rows)>> RunAsync(string file, MesDbContext target)
    {
        if (!File.Exists(file)) throw new DomainException($"없는 파일입니다: {file}");
        if (await target.Users.AnyAsync() || await target.AuditLogs.AnyAsync())
            throw new DomainException("이미 사용 중인 DB 입니다. 비어 있는 DB 로만 옮길 수 있습니다.");

        await using var source = OpenReadOnly(file);
        await source.Database.OpenConnectionAsync();
        // 읽는 동안 원본이 바뀌어도 한 시점의 데이터만 보인다
        await using var snapshot = ((SqliteConnection)source.Database.GetDbConnection()).BeginTransaction(deferred: true);
        await source.Database.UseTransactionAsync(snapshot);
        await CheckVersionAsync(source);

        await using var transaction = await target.Database.BeginTransactionAsync();
        var tables = InForeignKeyOrder(target.Model);
        foreach (var type in tables.Reverse())   // 마이그레이션이 넣은 기준정보를 비운다. 원본에 고친 값이 있다.
            await ExecuteAsync(target, $"DELETE FROM [{type.GetTableName()}]");

        var result = new List<(string, int)>();
        foreach (var type in tables)
        {
            var copied = await (Task<int>)typeof(SqliteImport).GetMethod(nameof(CopyAsync))!
                .MakeGenericMethod(type.ClrType).Invoke(null, [source, target, type])!;
            var saved = await ExecuteAsync(target, $"SELECT COUNT(*) FROM [{type.GetTableName()}]");
            if (saved != copied) throw new InvalidOperationException($"{type.GetTableName()}: {copied}행 중 {saved}행만 저장됨");
            result.Add((type.GetTableName()!, copied));
        }
        await transaction.CommitAsync();
        return result;
    }

    private static MesDbContext OpenReadOnly(string file)
    {
        var connection = new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
        return new(new DbContextOptionsBuilder<MesDbContext>().UseSqlite(connection.ToString()).Options);
    }

    private static async Task CheckVersionAsync(MesDbContext source)
    {
        var applied = await source.Database.GetAppliedMigrationsAsync();
        if (!applied.SequenceEqual(source.Database.GetMigrations()))
            throw new DomainException("DB 의 버전이 다릅니다. 이 버전의 서버를 SQLite 로 한 번 실행한 뒤 다시 하세요.");
    }

    /// <summary>외래 키가 가리키는 테이블이 먼저 오게 늘어놓는다.</summary>
    private static IReadOnlyList<IEntityType> InForeignKeyOrder(IModel model)
    {
        var rest = model.GetEntityTypes().ToList();
        var ordered = new List<IEntityType>();
        while (rest.Count > 0)
        {
            var next = rest.First(x => x.GetForeignKeys().All(f => f.PrincipalEntityType == x || !rest.Contains(f.PrincipalEntityType)));
            ordered.Add(next);
            rest.Remove(next);
        }
        return ordered;
    }

    public static async Task<int> CopyAsync<T>(MesDbContext source, MesDbContext target, IEntityType type) where T : class
    {
        var properties = type.GetProperties().ToList();
        using var rows = new DataTable();
        foreach (var p in properties) rows.Columns.Add(p.GetColumnName(), typeof(object));

        using var bulk = new SqlBulkCopy((SqlConnection)target.Database.GetDbConnection(),
            SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.CheckConstraints,   // 번호를 유지하고 외래 키도 검사
            (SqlTransaction)target.Database.CurrentTransaction!.GetDbTransaction());
        bulk.DestinationTableName = type.GetTableName();
        bulk.BulkCopyTimeout = 0;
        foreach (DataColumn c in rows.Columns) bulk.ColumnMappings.Add(c.ColumnName, c.ColumnName);

        var count = 0;
        await foreach (var entity in source.Set<T>().AsNoTracking().AsAsyncEnumerable())
        {
            rows.Rows.Add(properties.Select(p => ToDb(p, p.PropertyInfo!.GetValue(entity))).ToArray());
            count++;
            if (rows.Rows.Count == BatchSize) await FlushAsync();
        }
        await FlushAsync();
        return count;

        async Task FlushAsync()
        {
            await bulk.WriteToServerAsync(rows);
            rows.Clear();
        }
    }

    private static object ToDb(IProperty property, object? value)
    {
        if (value != null && property.GetTypeMapping().Converter is { } converter) value = converter.ConvertToProvider(value);
        // SQLite 는 글자 수 제한을 지키지 않아서, 정한 길이보다 긴 값이 들어 있을 수 있다
        if (value is string text && text.Length > property.GetMaxLength())
        {
            if (property.DeclaringType.ClrType != typeof(AuditLog))
                throw new DomainException($"{property.DeclaringType.GetTableName()}.{property.GetColumnName()} 의 값이 너무 깁니다: {text}");
            value = AuditLog.Shorten(text);
        }
        return value switch
        {
            null => DBNull.Value,
            DateOnly date => date.ToDateTime(TimeOnly.MinValue),
            TimeOnly time => time.ToTimeSpan(),
            _ => value,
        };
    }

    private static async Task<int> ExecuteAsync(MesDbContext db, string sql)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        return await command.ExecuteScalarAsync() as int? ?? 0;
    }
}
