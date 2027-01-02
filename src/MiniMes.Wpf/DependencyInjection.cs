using Microsoft.Extensions.DependencyInjection;
using MiniMes.ApiClient;
using MiniMes.Wpf.Labels;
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
        services.AddSingleton<ILabelPrinter, WindowsLabelPrinter>();
        services.AddSingleton<LabelIssuer>();
        services.AddSingleton<LoginViewModel>();
        services.AddTransient<ItemsViewModel>();
        services.AddTransient<FacilitiesViewModel>();
        services.AddTransient<RoutesViewModel>();
        services.AddTransient<BomViewModel>();
        services.AddTransient<MaterialsViewModel>();
        services.AddTransient<WorkOrdersViewModel>();
        services.AddTransient<LotsViewModel>();
        services.AddTransient<PopViewModel>();
        services.AddTransient<DashboardViewModel>();
        // 메뉴 순서. MainViewModel 이 로그인할 때마다 불러 화면을 새로 만든다.
        services.AddSingleton<Func<IReadOnlyList<PageViewModel>>>(sp => () =>
        [
            sp.GetRequiredService<ItemsViewModel>(), sp.GetRequiredService<FacilitiesViewModel>(), sp.GetRequiredService<RoutesViewModel>(),
            sp.GetRequiredService<BomViewModel>(), sp.GetRequiredService<MaterialsViewModel>(),
            sp.GetRequiredService<WorkOrdersViewModel>(), sp.GetRequiredService<LotsViewModel>(),
            sp.GetRequiredService<PopViewModel>(), sp.GetRequiredService<DashboardViewModel>(),
        ]);
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
        return services;
    }
}
