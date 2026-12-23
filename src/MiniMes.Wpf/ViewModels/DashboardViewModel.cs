using MiniMes.ApiClient;
using MiniMes.Core.Services;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

public class DashboardViewModel : PageViewModel
{
    private readonly MesApiClient _api;
    private readonly TimeProvider _clock;
    private DateTime _today, _date;
    private DashboardData? _data;

    public DashboardViewModel(MesApiClient api, TimeProvider clock)
    {
        _api = api;
        _clock = clock;
        _today = _date = Today;
        RefreshCommand = new AsyncCommand(OpenAsync);
    }

    public override string Title => "대시보드";
    public AsyncCommand RefreshCommand { get; }
    public double Target => DashboardService.TargetOee;
    public DashboardData? Data
    {
        get => _data;
        private set { if (Set(ref _data, value)) OnPropertyChanged(nameof(PlanText)); }
    }

    /// <summary>그날의 근무 계획과 계획 정지 (EP14)</summary>
    public string PlanText => Data == null ? "" : string.Join("   |   ", Data.Stops
        .Select(s => $"계획 정지 {s.From:HH:mm}~{s.To:HH:mm} {s.Equipment ?? "전체"} · {s.Reason}").Prepend(Data.Plan.Summary));
    public Task Loaded { get; private set; } = Task.CompletedTask;

    /// <summary>날짜를 고르면 바로 조회한다.</summary>
    public DateTime Date
    {
        get => _date;
        set
        {
            if (!Set(ref _date, value.Date)) return;
            Loaded = TryAsync(ReadAsync);
            ReportErrors(Loaded);
        }
    }

    public override Task LoadAsync()
    {
        // 오늘을 보던 중 자정이 지나면 새 날짜로 넘어간다
        var today = Today;
        if (_date == _today) Set(ref _date, today, nameof(Date));
        _today = today;
        return ReadAsync();
    }

    private DateTime Today => _clock.GetLocalNow().Date;

    private async Task ReadAsync()
    {
        var date = Date;
        var data = await _api.GetDashboardAsync(date);
        if (date != Date) return;   // 그사이 다른 날짜를 골랐다면 버린다
        Data = data;
        Show("");                   // 다시 연결되면 오류 안내를 지운다
    }

    private static async void ReportErrors(Task task) => await task;
}
