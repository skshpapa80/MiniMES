using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace MiniMes.Tests;

/// <summary>
/// 테스트마다 새 DB 를 만들고, 끝나면 지운다.
/// 환경 변수 MINIMES_TEST_DB=SqlServer 를 주면 같은 테스트를 LocalDB 에서 실행한다. (EP17)
/// </summary>
public sealed class TestDb : IDisposable
{
    private const string Server = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;Connect Timeout=60";
    private static readonly bool UseSqlServer = Environment.GetEnvironmentVariable("MINIMES_TEST_DB") == "SqlServer";

    private readonly string _name = $"minimes-test-{Guid.NewGuid():N}";
    private string FilePath => Path.Combine(Path.GetTempPath(), _name + ".db");
    private string Connection => UseSqlServer ? $"{Server};Database={_name}" : $"Data Source={FilePath}";

    public void Configure(IWebHostBuilder b)
    {
        b.UseSetting("Database", UseSqlServer ? "SqlServer" : "Sqlite");
        b.UseSetting("ConnectionStrings:Mes", Connection);
    }

    /// <summary>SQL 을 직접 실행하고, 나온 값을 모두 이어 붙여 돌려준다.</summary>
    public async Task<string> SqlAsync(string sql)
    {
        await using System.Data.Common.DbConnection c = UseSqlServer ? new SqlConnection(Connection) : new SqliteConnection(Connection);
        await c.OpenAsync();
        await using var command = c.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        var text = new System.Text.StringBuilder();
        while (await reader.ReadAsync())
        {
            for (var i = 0; i < reader.FieldCount; i++) text.Append(reader.GetValue(i));
            text.Append('|');
        }
        return text.ToString();
    }

    public void Dispose()
    {
        if (UseSqlServer)
        {
            SqlConnection.ClearAllPools();
            using var c = new SqlConnection(Server);
            c.Open();
            using var command = c.CreateCommand();
            command.CommandText = $"IF DB_ID('{_name}') IS NOT NULL BEGIN "
                + $"ALTER DATABASE [{_name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_name}]; END";
            command.ExecuteNonQuery();
            return;
        }
        for (var attempt = 1; ; attempt++)
        {
            SqliteConnection.ClearAllPools();
            try
            {
                foreach (var f in Directory.GetFiles(Path.GetTempPath(), _name + "*")) File.Delete(f);
                return;
            }
            catch (IOException) when (attempt < 40)
            {
                Thread.Sleep(50);   // 답은 받았지만 서버가 아직 DB 연결을 닫는 중일 수 있다
            }
        }
    }
}
