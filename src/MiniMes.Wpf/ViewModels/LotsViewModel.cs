using MiniMes.Contracts;
using MiniMes.ApiClient;
using System.Collections.ObjectModel;
using MiniMes.Core.Common;
using MiniMes.Core.Equipments;
using MiniMes.Core.Materials;
using MiniMes.Wpf.Labels;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

public class LotsViewModel : PageViewModel
{
    private readonly MesApiClient _api;
    private readonly LabelIssuer _labels;
    private WorkOrderDto? _targetOrder;
    private LotDto? _selected;
    private string _lineCode = "", _qty = "", _forecastNote = "", _labelReason = "";
    private int _request;

    public LotsViewModel(MesApiClient api, LabelIssuer labels)
    {
        (_api, _labels) = (api, labels);
        LabelCommand = new AsyncCommand(LabelAsync, () => Selected != null);
        CreateCommand = new AsyncCommand(CreateAsync, () => _api.Session.IsManager && TargetOrder != null && !string.IsNullOrWhiteSpace(Qty));
    }

    public override string Title => "Lot 관리";
    public AsyncCommand CreateCommand { get; }
    public AsyncCommand LabelCommand { get; }
    public ObservableCollection<WorkOrderDto> OpenOrders { get; } = [];
    public ObservableCollection<LotDto> Lots { get; } = [];
    public ObservableCollection<Line> Lines { get; } = [];

    public WorkOrderDto? TargetOrder { get => _targetOrder; set { if (Set(ref _targetOrder, value)) StartForecast(); } }
    public LotDto? Selected { get => _selected; set => Set(ref _selected, value); }
    public string LabelReason { get => _labelReason; set => Set(ref _labelReason, value); }
    public string LineCode { get => _lineCode; set => Set(ref _lineCode, value ?? ""); }
    public string Qty { get => _qty; set { if (Set(ref _qty, value)) StartForecast(); } }

    /// <summary>이 수량으로 Lot 을 만들면 필요한 원자재 (EP19)</summary>
    public ObservableCollection<MaterialForecast> Forecast { get; } = [];
    public string ForecastNote { get => _forecastNote; private set => Set(ref _forecastNote, value); }
    /// <summary>가장 최근에 시작한 예상 계산.</summary>
    public Task Forecasted { get; private set; } = Task.CompletedTask;

    private void StartForecast()
    {
        Forecasted = TryAsync(ForecastAsync);
        ReportErrors(Forecasted);
    }

    private static async void ReportErrors(Task task) => await task;

    /// <summary>입력하는 동안 계산한다. 늦게 온 답은 버린다.</summary>
    private async Task ForecastAsync()
    {
        var request = ++_request;
        Forecast.Clear();
        ForecastNote = "";
        if (TargetOrder is not { } order || !int.TryParse(Qty, out var qty) || qty <= 0) return;
        var items = await _api.ForecastAsync(order.ItemCode, qty);
        if (request != _request) return;
        foreach (var item in items) Forecast.Add(item);
        ForecastNote = items.Count == 0 ? "BOM 이 없는 제품입니다. 원자재 기록 없이 투입됩니다."
            : items.Any(x => x.Short > 0) ? "Lot 은 만들 수 있지만, 투입하기 전에 입고해야 합니다." : "";
    }

    private Task LabelAsync() => TryAsync(async () =>
    {
        if (await _labels.IssueAsync(Selected!.LotId, LabelReason) is not { } done) return;
        LabelReason = "";
        Show(done);
    });

    public override Task LoadAsync() => ReloadAsync(Selected?.LotId);

    private async Task ReloadAsync(string? selectLotId)
    {
        var orderNo = TargetOrder?.OrderNo;
        var orders = await _api.GetOpenOrdersAsync();
        var lots = await _api.GetLotsAsync();
        var facilities = await _api.GetFacilitiesAsync();
        var line = LineCode;   // 목록을 비우면 고른 값도 지워진다

        OpenOrders.Clear();
        foreach (var order in orders) OpenOrders.Add(order);
        TargetOrder = OpenOrders.FirstOrDefault(x => x.OrderNo == orderNo);

        Lines.Clear();
        foreach (var x in facilities.Lines.Where(x => x.IsActive)) Lines.Add(x);
        LineCode = (Lines.FirstOrDefault(x => x.Code == line) ?? Lines.FirstOrDefault())?.Code ?? "";

        Lots.Clear();
        foreach (var lot in lots) Lots.Add(lot);
        Selected = Lots.FirstOrDefault(x => x.LotId == selectLotId);
    }

    private Task CreateAsync() => TryAsync(async () =>
    {
        if (!int.TryParse(Qty, out var qty)) throw new DomainException("Lot 수량은 숫자로 입력하세요.");
        var orderNo = TargetOrder!.OrderNo;
        var lot = await _api.CreateLotAsync(orderNo, LineCode, qty);

        Qty = "";
        await ShowSavedAsync($"Lot을 만들었습니다: {lot.LotId}", () => ReloadAsync(lot.LotId));
    });
}
