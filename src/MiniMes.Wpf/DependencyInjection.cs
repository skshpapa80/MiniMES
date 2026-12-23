using Microsoft.Extensions.DependencyInjection;
using MiniMes.ApiClient;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf;

public static class DependencyInjection
{
    public static IServiceCollection AddMiniMesWpf(this IServiceCollection services, HttpClient http)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new MesApiClient(http));
        services.AddSingleton(new LiveOptions(http.BaseAddress!));
        services.AddSingleton(sp => new LiveUpdates(sp.GetRequiredService<LiveOptions>(), sp.GetRequiredService<MesApiClient>().Session));
        services.AddSingleton<LoginViewModel>();
        services.AddSingleton<ItemsViewModel>();
        services.AddSingleton<RoutesViewModel>();
        services.AddSingleton<WorkOrdersViewModel>();
        services.AddSingleton<LotsViewModel>();
        services.AddSingleton<PopViewModel>();
        services.AddSingleton<DashboardViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
        return services;
    }
}
