using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MiniMes.Infrastructure.Persistence;

/// <summary>dotnet ef 명령이 DbContext 를 만들 때 사용한다. (앱 실행과는 무관)</summary>
public class MesDbContextFactory : IDesignTimeDbContextFactory<MesDbContext>
{
    public MesDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<MesDbContext>()
            .UseSqlite("Data Source=minimes.db")
            .Options);
}
