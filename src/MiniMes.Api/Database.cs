using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Hosting.WindowsServices;
using MiniMes.Core.Common;
using MiniMes.Infrastructure;
using MiniMes.Infrastructure.Persistence;

namespace MiniMes.Api;

/// <summary>DB 를 고르고, 준비하고, 백업한다. (EP17)</summary>
public static class Database
{
    public const int CannotOpenDatabase = 4060;   // 아직 없거나, 여는 중

    public static void AddDatabase(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var kind = config.GetValue("Database", DbKind.Sqlite);
        builder.Services.AddMiniMesInfrastructure(ConnectionString(config, kind), kind);
        builder.Services.AddHostedService<DatabaseStartup>();   // 가장 먼저 등록해야 가장 먼저 실행된다
    }

    private static string ConnectionString(IConfiguration config, DbKind kind)
    {
        if (config.GetConnectionString("Mes") is { Length: > 0 } connection) return connection;
        if (kind == DbKind.SqlServer) throw new InvalidOperationException("ConnectionStrings:Mes 에 SQL Server 주소를 넣으세요.");

        var file = Environment.GetEnvironmentVariable("MINIMES_DB");
        // 서비스 계정의 폴더에 빈 DB 를 새로 만들고 "데이터가 사라졌다" 고 놀라는 일을 막는다
        if (file == null && WindowsServiceHelpers.IsWindowsService())
            throw new InvalidOperationException("서비스로 실행할 때는 ConnectionStrings:Mes 를 지정해야 합니다.");

        // 기본 위치는 1단계 앱과 같은 %LocalAppData%\MiniMes\minimes.db
        var path = Path.GetFullPath(file ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiniMes", "minimes.db"));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return $"Data Source={path}";
    }

    /// <summary>바꿀 것이 있을 때만 바꾼다. 평소에는 테이블을 고치는 권한이 없어도 된다.</summary>
    public static async Task MigrateAsync(IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MesDbContext>().Database;
        if (!await ExistsAsync(db, ct) || (await db.GetPendingMigrationsAsync(ct)).Any()) await db.MigrateAsync(ct);
    }

    // EF 의 CanConnectAsync 는 로그인이 틀려도 1분 동안 다시 시도한다. 직접 열어 보면 이유를 바로 알 수 있다.
    // 확인만 할 때는 지난 실패를 기억하는 연결 풀도, 10초 뒤의 자동 재시도도 쓰지 않는다.
    private static async Task<bool> ExistsAsync(DatabaseFacade db, CancellationToken ct)
    {
        if (db.IsSqlite()) return await db.CanConnectAsync(ct);
        var target = new SqlConnectionStringBuilder(db.GetConnectionString()) { Pooling = false, ConnectRetryCount = 0 };
        try
        {
            await using var connection = new SqlConnection(target.ToString());
            await connection.OpenAsync(ct);
            return true;
        }
        catch (SqlException ex) when (ex.Number == CannotOpenDatabase)
        {
            // 없는 것과, 있지만 아직 열리지 않은 것은 다르다. 있으면 새로 만들지 말고 기다려야 한다.
            if (await IsListedAsync(target, ct)) throw;
            return false;
        }
    }

    private static async Task<bool> IsListedAsync(SqlConnectionStringBuilder target, CancellationToken ct)
    {
        var name = target.InitialCatalog;
        await using var connection = new SqlConnection(new SqlConnectionStringBuilder(target.ToString()) { InitialCatalog = "master" }.ToString());
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("SELECT COUNT(*) FROM sys.databases WHERE name = @name", connection);
        command.Parameters.AddWithValue("@name", name);
        return (int)(await command.ExecuteScalarAsync(ct))! > 0;
    }

    public static async Task<bool> IsUpAsync(MesDbContext context, CancellationToken ct)
    {
        try
        {
            return await ExistsAsync(context.Database, ct);
        }
        catch (DbException)
        {
            return false;
        }
    }

    public static async Task BackupAsync(MesDbContext context, string path)
    {
        var db = context.Database;
        if (!await ExistsAsync(db, default)) throw new DomainException("백업할 DB 가 없습니다. 연결 설정을 확인하세요.");
        if (db.IsSqlite())
        {
            await db.ExecuteSqlAsync($"VACUUM INTO {path}");   // 서버가 켜져 있어도 안전하게 복사된다
            return;
        }
        db.SetCommandTimeout(TimeSpan.FromHours(1));
        var name = db.GetDbConnection().Database;
        await db.ExecuteSqlAsync($"BACKUP DATABASE {name} TO DISK = {path} WITH COPY_ONLY, CHECKSUM");
        await db.ExecuteSqlAsync($"RESTORE VERIFYONLY FROM DISK = {path} WITH CHECKSUM");   // 읽히는 백업인지 확인
    }

    /// <summary>서비스 계정에 읽기와 쓰기만 허용한다. 테이블을 고치거나 지울 수는 없다.</summary>
    public static async Task GrantAsync(MesDbContext context, string account)
    {
        if (!context.Database.IsSqlServer()) throw new DomainException("SQL Server 를 쓸 때만 필요한 명령입니다.");
        await context.Database.ExecuteSqlAsync($"""
            DECLARE @name sysname = {account}, @sql nvarchar(max);
            IF SUSER_ID(@name) IS NULL
            BEGIN SET @sql = N'CREATE LOGIN ' + QUOTENAME(@name) + N' FROM WINDOWS'; EXEC(@sql); END
            IF USER_ID(@name) IS NULL
            BEGIN SET @sql = N'CREATE USER ' + QUOTENAME(@name) + N' FOR LOGIN ' + QUOTENAME(@name); EXEC(@sql); END
            SET @sql = N'ALTER ROLE db_datareader ADD MEMBER ' + QUOTENAME(@name)
                     + N'; ALTER ROLE db_datawriter ADD MEMBER ' + QUOTENAME(@name);
            EXEC(@sql);
            """);
    }
}

/// <summary>요청을 받기 전에 DB 를 준비한다. PC 를 켠 직후에는 SQL Server 가 늦게 뜰 수 있어 기다린다.</summary>
public class DatabaseStartup(IServiceProvider services, IConfiguration config, ILogger<DatabaseStartup> logger) : IHostedService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    public async Task StartAsync(CancellationToken ct)
    {
        var limit = DateTime.UtcNow.AddSeconds(config.GetValue("DatabaseWaitSeconds", 120));
        while (true)
        {
            try
            {
                await Database.MigrateAsync(services, ct);
                logger.LogInformation("DB 준비 완료");
                return;
            }
            catch (SqlException ex) when (IsNotReady(ex) && DateTime.UtcNow < limit)
            {
                logger.LogWarning("DB 에 연결할 수 없어 기다립니다. (SQL {Number}: {Message})", ex.Number, ex.Message);
                await Task.Delay(RetryDelay, ct);
            }
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;

    // 20 이상 = 연결 자체의 실패. 나머지는 SQL Server 가 켜지며 DB 를 여는 중일 때 나온다.
    // 비밀번호나 권한이 틀린 것은 기다려도 그대로이므로 바로 멈춘다.
    private static bool IsNotReady(SqlException ex) =>
        ex.Class >= 20 || ex.Number is Database.CannotOpenDatabase or 922 or 18401;
}
