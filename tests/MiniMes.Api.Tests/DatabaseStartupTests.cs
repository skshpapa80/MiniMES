using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MiniMes.Infrastructure;
using MiniMes.Infrastructure.Persistence;

namespace MiniMes.Api.Tests;

/// <summary>서버가 켜질 때 DB 를 기다리는 방법 (EP17)</summary>
public sealed class DatabaseStartupTests : IDisposable
{
    private const string Server = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;Connect Timeout=60;Pooling=False";
    private readonly string _name = $"minimes-test-{Guid.NewGuid():N}";

    private static DatabaseStartup Create(string connection, int waitSeconds, ILogger<DatabaseStartup>? log = null) => new(
        new ServiceCollection().AddMiniMesInfrastructure(connection, DbKind.SqlServer).BuildServiceProvider(),
        new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["DatabaseWaitSeconds"] = waitSeconds.ToString() }).Build(),
        log ?? NullLogger<DatabaseStartup>.Instance);

    private sealed class ListLogger : ILogger<DatabaseStartup>
    {
        public ConcurrentQueue<string> Lines { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> text) =>
            Lines.Enqueue($"{level}: {text(state, ex)}");
    }

    private static MesDbContext NewContext(string connection) =>
        new SqlServerMesDbContext(new DbContextOptionsBuilder<SqlServerMesDbContext>().UseSqlServer(connection).Options);

    private static async Task ExecuteAsync(string sql)
    {
        await using var c = new SqlConnection(Server);
        await c.OpenAsync();
        await using var command = c.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    public void Dispose()
    {
        if (LocalDbFactAttribute.Installed) ExecuteAsync(
            // 꺼진(OFFLINE) DB 를 지우면 파일이 남으므로 먼저 켠다
            $"IF DB_ID('{_name}') IS NOT NULL BEGIN ALTER DATABASE [{_name}] SET ONLINE; DROP DATABASE [{_name}]; END").GetAwaiter().GetResult();
    }

    [LocalDbFact]
    public async Task DB가_늦게_준비되면_기다렸다가_시작한다()
    {
        var connection = $"{Server};Database={_name}";
        await Create(connection, 60).StartAsync(default);   // 없던 DB 를 만든다
        await ExecuteAsync($"ALTER DATABASE [{_name}] SET OFFLINE WITH ROLLBACK IMMEDIATE");

        var log = new ListLogger();
        var start = Create(connection, 60, log).StartAsync(default);
        await Task.Delay(1500);
        Assert.False(start.IsCompleted);

        await using (var context = NewContext(connection)) Assert.False(await Database.IsUpAsync(context, default));

        await ExecuteAsync($"ALTER DATABASE [{_name}] SET ONLINE");
        await start.WaitAsync(TimeSpan.FromSeconds(30));
        // 새 DB 를 만들려고 하면 안 된다. 권한이 없는 서비스 계정이라면 거기서 멈춰 버린다.
        Assert.All(log.Lines.Where(x => x.StartsWith("Warning")), x => Assert.Matches("SQL (4060|233):", x));   // 233: 꺼진 DB 에 로그인하다 연결이 끊긴 경우
        Assert.Contains(log.Lines, x => x.StartsWith("Warning"));
    }

    [LocalDbFact]
    public async Task 정한_시간까지만_기다린다()
    {
        var connection = $"{Server};Database={_name}";
        await Create(connection, 60).StartAsync(default);
        await ExecuteAsync($"ALTER DATABASE [{_name}] SET OFFLINE WITH ROLLBACK IMMEDIATE");
        try
        {
            var start = Create(connection, 1).StartAsync(default);
            Assert.Same(start, await Task.WhenAny(start, Task.Delay(TimeSpan.FromSeconds(30))));
            Assert.True(start.IsFaulted);
        }
        finally
        {
            await ExecuteAsync($"ALTER DATABASE [{_name}] SET ONLINE");
        }
    }

    [LocalDbFact]
    public async Task 로그인이_틀리면_기다리지_않고_멈춘다()
    {
        var watch = Stopwatch.StartNew();
        var connection = $@"Server=(localdb)\MSSQLLocalDB;User ID=nobody;Password={Guid.NewGuid()};Database={_name};Connect Timeout=60";
        var error = await Assert.ThrowsAsync<SqlException>(() => Create(connection, 60).StartAsync(default));
        Assert.Equal(18456, error.Number);
        await using (var context = NewContext(connection)) Assert.False(await Database.IsUpAsync(context, default));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20));
    }
}
