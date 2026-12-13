using System.Windows.Threading;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Views;

public partial class DashboardView : PageView
{
    public DashboardView()
    {
        InitializeComponent();

        // 화면이 보이는 동안만 10초마다 새로 고친다.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        timer.Tick += async (_, _) =>
        {
            if (DataContext is DashboardViewModel vm) await vm.RefreshCommand.ExecuteAsync();
        };
        Loaded += (_, _) => timer.Start();
        Unloaded += (_, _) => timer.Stop();
    }
}
