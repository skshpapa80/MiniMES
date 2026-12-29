using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using MiniMes.Infrastructure;
using MiniMes.Infrastructure.Persistence;

namespace MiniMes.Api.Tests;

/// <summary>새 버전의 backup 명령도 업데이트 전의 DB 를 그대로 남겨야 한다.</summary>
public sealed class BackupTests : IDisposable
{
    private const string OldVersion = "AddWorkCalendar";   // 설비 테이블이 생기기 전
    private const string Server = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;Connect Timeout=60;Pooling=False";
    private readonly string _name = $"minimes-backup-{Guid.NewGuid():N}";
    private readonly string _folder;

    public BackupTests() => _folder = Directory.CreateTempSubdirectory(_name).FullName;

    private string Source => Path.Combine(_folder, "source.db");
    private string Target => Path.Combine(_folder, "backup.db");

    public void Dispose()
    {
        if (LocalDbFactAttribute.Installed) Sql($"IF DB_ID('{_name}') IS NOT NULL DROP DATABASE [{_name}]");
        Directory.Delete(_folder, true);
    }

    private static object? Sql(string sql)
    {
        using var c = new SqlConnection(Server);
        c.Open();
        using var command = c.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static MesDbContext Open(string file) => new(new DbContextOptionsBuilder<MesDbContext>()
        .UseSqlite(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString()).Options);

    private static async Task<int> RunAsync(string connection, DbKind kind, params string[] args)
    {
        await using var services = new ServiceCollection().AddMiniMesInfrastructure(connection, kind).BuildServiceProvider();
        return await Cli.RunAsync(services, args);
    }

    private Task<int> RunAsync(params string[] args) => RunAsync($"Data Source={Source};Pooling=False", DbKind.Sqlite, args);

    [Fact]
    public async Task 백업은_DB를_새_버전으로_고치지_않는다()
    {
        await using (var db = Open(Source)) await db.GetService<IMigrator>().MigrateAsync(OldVersion);

        Assert.Equal(0, await RunAsync("backup", Target));

        foreach (var file in new[] { Source, Target })
        {
            await using var db = Open(file);
            Assert.EndsWith(OldVersion, (await db.Database.GetAppliedMigrationsAsync()).Last());
            Assert.Equal(3, await db.Items.CountAsync());
        }
    }

    [Fact]
    public async Task 파일_이름을_빠뜨려도_DB를_고치지_않는다()
    {
        await using (var db = Open(Source)) await db.GetService<IMigrator>().MigrateAsync(OldVersion);

        Assert.Equal(2, await RunAsync("backup"));

        await using var after = Open(Source);
        Assert.EndsWith(OldVersion, (await after.Database.GetAppliedMigrationsAsync()).Last());
    }

    [Fact]
    public async Task 백업할_DB가_없으면_빈_백업을_만들지_않고_알린다()
    {
        Assert.Equal(1, await RunAsync("backup", Target));
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [LocalDbFact]
    public async Task SQL_Server도_고치지_않고_백업한다()
    {
        var connection = $"{Server};Database={_name}";
        Assert.Equal(1, await RunAsync(connection, DbKind.SqlServer, "backup", Target));   // 아직 없다
        Assert.Equal(DBNull.Value, Sql($"SELECT DB_ID('{_name}')"));

        Sql($"CREATE DATABASE [{_name}]");
        Assert.Equal(0, await RunAsync(connection, DbKind.SqlServer, "backup", Target));
        Assert.True(File.Exists(Target));
        Assert.Equal(0, Sql($"SELECT COUNT(*) FROM [{_name}].sys.tables"));
    }
}
