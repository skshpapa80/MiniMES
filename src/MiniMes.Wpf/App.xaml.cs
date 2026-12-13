using System.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace MiniMes.Wpf;

public partial class App : Application
{
    private ServiceProvider? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "오류", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        try
        {
            var http = new HttpClient
            {
                BaseAddress = new Uri(GetServerUrl()),
                Timeout = TimeSpan.FromSeconds(15),
            };
            _services = new ServiceCollection().AddMiniMesWpf(http).BuildServiceProvider();
            _services.GetRequiredService<MainWindow>().Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"앱을 시작할 수 없습니다.\n{ex.Message}", "Mini-MES");
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        base.OnExit(e);
    }

    /// <summary>기본 주소는 이 PC의 서버. 환경 변수 MINIMES_API 로 바꿀 수 있다.</summary>
    private static string GetServerUrl() =>
        Environment.GetEnvironmentVariable("MINIMES_API") ?? "http://localhost:5080";
}
