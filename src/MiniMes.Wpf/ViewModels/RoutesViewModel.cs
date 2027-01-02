using MiniMes.ApiClient;
using System.Collections.ObjectModel;
using MiniMes.Core.Common;
using MiniMes.Core.Routes;
using MiniMes.Core.Services;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

public class RoutesViewModel : PageViewModel
{
    private readonly MesApiClient _api;
    private string? _selectedRoute;
    private string _routeCode = "", _opSeq = "", _opCode = "", _opName = "", _equipment = "", _stdSeconds = "";
    private bool _isInspection;
    private int _request;

    public RoutesViewModel(MesApiClient api)
    {
        _api = api;
        SaveCommand = new AsyncCommand(SaveAsync,
            () => _api.Session.IsManager && !string.IsNullOrWhiteSpace(RouteCode) && !string.IsNullOrWhiteSpace(OpSeq));
    }

    public override string Title => "공정 루트";
    public AsyncCommand SaveCommand { get; }
    public ObservableCollection<string> RouteCodes { get; } = [];
    public ObservableCollection<RouteStep> Steps { get; } = [];
    public ObservableCollection<EquipmentItem> Equipments { get; } = [];

    /// <summary>루트를 고르면 공정 목록을 바로 조회한다.</summary>
    public string? SelectedRoute
    {
        get => _selectedRoute;
        set
        {
            if (!Set(ref _selectedRoute, value)) return;
            StepsLoaded = TryAsync(LoadStepsAsync);
            ReportErrors(StepsLoaded);
        }
    }

    /// <summary>가장 최근에 시작한 자동 조회.</summary>
    public Task StepsLoaded { get; private set; } = Task.CompletedTask;

    public string RouteCode { get => _routeCode; set => Set(ref _routeCode, value); }
    public string OpSeq { get => _opSeq; set => Set(ref _opSeq, value); }
    public string OpCode { get => _opCode; set => Set(ref _opCode, value); }
    public string OpName { get => _opName; set => Set(ref _opName, value); }
    public string Equipment { get => _equipment; set => Set(ref _equipment, value ?? ""); }
    public string StdSeconds { get => _stdSeconds; set => Set(ref _stdSeconds, value); }
    public bool IsInspection { get => _isInspection; set => Set(ref _isInspection, value); }

    public override async Task LoadAsync()
    {
        var facilities = await _api.GetFacilitiesAsync();
        var equipment = Equipment;   // 목록을 비우면 고른 값도 지워진다
        Equipments.Fill(facilities);
        Equipment = Equipments.Any(x => x.Code == equipment) ? equipment : "";
        await ReloadAsync(SelectedRoute);
    }

    private async Task ReloadAsync(string? select)
    {
        var codes = await _api.GetRouteCodesAsync();
        RouteCodes.Clear();
        foreach (var code in codes) RouteCodes.Add(code);
        // 자동 조회를 거치지 않고 선택만 바꾼 뒤, 여기서 한 번만 조회한다.
        Set(ref _selectedRoute, codes.Contains(select) ? select : codes.FirstOrDefault(), nameof(SelectedRoute));
        await LoadStepsAsync();
    }

    private async Task LoadStepsAsync()
    {
        var request = ++_request;
        var route = SelectedRoute;
        IReadOnlyList<RouteStep> steps = route == null ? [] :
            await _api.GetStepsAsync(route);

        if (request != _request) return;   // 그사이 새 조회가 시작됐다면 버린다
        Steps.Clear();
        foreach (var step in steps) Steps.Add(step);
        if (route != null) RouteCode = route;
    }

    /// <summary>기다리지 않는 작업의 오류도 앱의 오류 처리로 전달한다.</summary>
    private static async void ReportErrors(Task task) => await task;

    private Task SaveAsync() => TryAsync(async () =>
    {
        if (!int.TryParse(OpSeq, out var seq)) throw new DomainException("공정 순서는 숫자로 입력하세요.");
        var std = 0.0;
        if (!string.IsNullOrWhiteSpace(StdSeconds) && (!double.TryParse(StdSeconds, out std) || !double.IsFinite(std)))
            throw new DomainException("표준 시간은 숫자로 입력하세요.");
        var step = await _api.RegisterStepAsync(RouteCode, seq, OpCode, OpName, Equipment, IsInspection, std);

        OpSeq = OpCode = OpName = Equipment = StdSeconds = "";
        IsInspection = false;
        await ShowSavedAsync($"저장했습니다: {step.RouteCode} {step.OpSeq}번 공정", () => ReloadAsync(step.RouteCode));
    });
}
