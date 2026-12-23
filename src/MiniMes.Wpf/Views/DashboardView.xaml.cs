using System.Windows.Threading;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Views;

public partial class DashboardView : PageView
{
    private const int SlowTicks = 6;   // 연결되어 있으면 1분마다
    private DashboardViewModel? _shown;
    private int _tick;

    public DashboardView()
    {
        InitializeComponent();

        // 보이는 동안만 서버의 알림을 받는다. 끊어지면 10초마다 직접 확인한다.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        timer.Tick += async (_, _) =>
        {
            if (_shown is { } vm && (!vm.Live.IsLive || ++_tick % SlowTicks == 0)) await vm.OpenAsync();
        };
        Loaded += (_, _) =>
        {
            _shown = DataContext as DashboardViewModel;
            if (_shown == null) return;
            _shown.Live.Changed += OnChangedAsync;
            _shown.Live.Start();
            timer.Start();
        };
        Unloaded += (_, _) =>
        {
            timer.Stop();
            if (_shown == null) return;
            _shown.Live.Changed -= OnChangedAsync;
            _shown.Live.Stop();
            _shown = null;
        };
    }

    // 알림은 다른 스레드에서 온다
    private Task OnChangedAsync() => Dispatcher.InvokeAsync(() => _shown?.OpenAsync() ?? Task.CompletedTask).Task.Unwrap();
}
