using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniMes.Core.Abstractions;
using MiniMes.Infrastructure.Persistence;
using MiniMes.Infrastructure.Repositories;

namespace MiniMes.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddMiniMesInfrastructure(
        this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<MesDbContext>(o => o.UseSqlite(connectionString));
        services.AddScoped<IItemRepository, EfItemRepository>();
        services.AddScoped<IRouteRepository, EfRouteRepository>();
        services.AddScoped<IWorkOrderRepository, EfWorkOrderRepository>();
        services.AddScoped<ILotRepository, EfLotRepository>();
        services.AddScoped<IUserRepository, EfUserRepository>();
        services.AddScoped<IAuditRepository, EfAuditRepository>();
        services.AddScoped<IBomRepository, EfBomRepository>();
        services.AddScoped<IMaterialLotRepository, EfMaterialLotRepository>();
        services.AddScoped<IDefectCodeRepository, EfDefectCodeRepository>();
        services.AddScoped<ICalendarRepository, EfCalendarRepository>();
        services.AddScoped<IEquipmentRepository, EfEquipmentRepository>();
        services.AddScoped<EfUnitOfWork>();
        services.AddScoped<IUnitOfWork, DuplicateAwareUnitOfWork>();
        return services;
    }
}
