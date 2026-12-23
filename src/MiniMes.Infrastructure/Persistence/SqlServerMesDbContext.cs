using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MiniMes.Infrastructure.Persistence;

/// <summary>SQL Server 용 DbContext. 테이블 정의는 같고, 마이그레이션만 따로 가진다. (EP17)</summary>
public class SqlServerMesDbContext(DbContextOptions<SqlServerMesDbContext> options) : MesDbContext(options)
{
    // SQL Server 의 기본 비교는 대소문자를 구분하지 않는다. SQLite 와 같은 결과가 나오게 맞춘다.
    private const string Exact = "Latin1_General_100_BIN2";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(x => x.GetProperties()))
            if ((property.GetProviderClrType() ?? property.ClrType) == typeof(string))
                property.SetCollation(Exact);
    }
}

/// <summary>dotnet ef 명령이 사용한다. (--context SqlServerMesDbContext)</summary>
public class SqlServerMesDbContextFactory : IDesignTimeDbContextFactory<SqlServerMesDbContext>
{
    public SqlServerMesDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SqlServerMesDbContext>()
            .UseSqlServer(@"Server=(localdb)\MSSQLLocalDB;Database=MiniMES;Integrated Security=True")
            .Options);
}
