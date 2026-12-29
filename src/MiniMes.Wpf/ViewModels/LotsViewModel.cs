using MiniMes.Contracts;
using MiniMes.ApiClient;
using System.Collections.ObjectModel;
using MiniMes.Core.Common;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

public class LotsViewModel : PageViewModel
{
    private readonly MesApiClient _api;
    private WorkOrderDto? _targetOrder;
    private LotDto? _selected;
    private string _lineCode = "A", _qty = "";

    public LotsViewModel(MesApiClient api)
    {
        _api = api;
        CreateCommand = new AsyncCommand(CreateAsync, () => _api.Session.IsManager && TargetOrder != null && !string.IsNullOrWhiteSpace(Qty));
    }

    public override string Title => "Lot 관리";
    public AsyncCommand CreateCommand { get; }
    public ObservableCollection<WorkOrderDto> OpenOrders { get; } = [];
    public ObservableCollection<LotDto> Lots { get; } = [];

    public WorkOrderDto? TargetOrder { get => _targetOrder; set => Set(ref _targetOrder, value); }
    public LotDto? Selected { get => _selected; set => Set(ref _selected, value); }
    public string LineCode { get => _lineCode; set => Set(ref _lineCode, value); }
    public string Qty { get => _qty; set => Set(ref _qty, value); }

    public override Task LoadAsync() => ReloadAsync(Selected?.LotId);

    private async Task ReloadAsync(string? selectLotId)
    {
        var orderNo = TargetOrder?.OrderNo;
        var orders = await _api.GetOpenOrdersAsync();
        var lots = await _api.GetLotsAsync();

        OpenOrders.Clear();
        foreach (var order in orders) OpenOrders.Add(order);
        TargetOrder = OpenOrders.FirstOrDefault(x => x.OrderNo == orderNo);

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
