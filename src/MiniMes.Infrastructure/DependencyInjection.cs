using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniMes.Core.Abstractions;
using MiniMes.Infrastructure.Persistence;
using MiniMes.Infrastructure.Repositories;

namespace MiniMes.Infrastructure;

public enum DbKind { Sqlite, SqlServer }

public static class DependencyInjection
{
    public static IServiceCollection AddMiniMesInfrastructure(
        this IServiceCollection services, string connectionString, DbKind kind = DbKind.Sqlite)
    {
        // 나머지 코드는 모두 MesDbContext 만 안다. 어느 DB 인지는 여기서만 정한다.
        if (kind == DbKind.SqlServer)
            services.AddDbContext<MesDbContext, SqlServerMesDbContext>(o => o.UseSqlServer(connectionString));
        else
            services.AddDbContext<MesDbContext>(o => o.UseSqlite(connectionString));
        services.AddScoped<IItemRepository, EfItemRepository>();
        services.AddScoped<IRouteRepository, EfRouteRepository>();
        services.AddScoped<IWorkOrderRepository, EfWorkOrderRepository>();
        services.AddScoped<ILotRepository, EfLotRepository>();
        services.AddScoped<IUserRepository, EfUserRepository>();
        services.AddScoped<IAuditRepository, EfAuditRepository>();
        services.AddScoped<IBomRepository, EfBomRepository>();
        services.AddScoped<IMaterialLotRepository, EfMaterialLotRepository>();
        services.AddScoped<ILabelRepository, EfLabelRepository>();
        services.AddScoped<IDefectCodeRepository, EfDefectCodeRepository>();
        services.AddScoped<ICalendarRepository, EfCalendarRepository>();
        services.AddScoped<ILineRepository, EfLineRepository>();
        services.AddScoped<IEquipmentRepository, EfEquipmentRepository>();
        services.AddScoped<EfUnitOfWork>();
        services.AddScoped<IUnitOfWork, DuplicateAwareUnitOfWork>();
        return services;
    }
}
