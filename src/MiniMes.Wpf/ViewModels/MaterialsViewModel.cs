using System.Collections.ObjectModel;
using MiniMes.ApiClient;
using MiniMes.Contracts;
using MiniMes.Core.Common;
using MiniMes.Core.Items;
using MiniMes.Wpf.Labels;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

/// <summary>원자재 입고와 라벨 (EP20). 추적은 웹의 원자재 화면에 있다.</summary>
public class MaterialsViewModel : PageViewModel
{
    private readonly MesApiClient _api;
    private readonly LabelIssuer _labels;
    private readonly TimeProvider _clock;
    private Item? _material;
    private MaterialLotDto? _selected;
    private string _qty = "", _supplierLot = "", _labelReason = "";
    private DateTime _today;
    private DateTime? _receivedOn;

    public MaterialsViewModel(MesApiClient api, LabelIssuer labels, TimeProvider clock)
    {
        (_api, _labels, _clock) = (api, labels, clock);
        ReceiveCommand = new AsyncCommand(ReceiveAsync, () => _api.Session.IsManager && Material != null && !string.IsNullOrWhiteSpace(Qty) && ReceivedOn != null);
        LabelCommand = new AsyncCommand(LabelAsync, () => Selected != null);
    }

    public override string Title => "원자재";
    public AsyncCommand ReceiveCommand { get; }
    public AsyncCommand LabelCommand { get; }
    public ObservableCollection<Item> Materials { get; } = [];
    public ObservableCollection<MaterialLotDto> Lots { get; } = [];

    public Item? Material { get => _material; set => Set(ref _material, value); }
    public string Qty { get => _qty; set => Set(ref _qty, value); }
    public string SupplierLot { get => _supplierLot; set => Set(ref _supplierLot, value); }
    public DateTime? ReceivedOn { get => _receivedOn; set => Set(ref _receivedOn, value); }
    public DateTime Today { get => _today; private set => Set(ref _today, value); }
    public MaterialLotDto? Selected { get => _selected; set => Set(ref _selected, value); }
    public string LabelReason { get => _labelReason; set => Set(ref _labelReason, value); }

    public override async Task LoadAsync()
    {
        CheckToday();
        var material = Material?.ItemCode;
        var items = await _api.GetItemsAsync();
        Materials.Clear();
        foreach (var x in items.Where(x => x.ItemType == ItemType.Raw)) Materials.Add(x);
        Material = Materials.FirstOrDefault(x => x.ItemCode == material);
        await ReloadAsync(Selected?.MaterialLotId);
    }

    /// <summary>어제 열어 둔 화면이면 입고일을 오늘로 되돌린다. 날짜가 그대로면 true.</summary>
    private bool CheckToday()
    {
        var now = _clock.GetLocalNow().Date;
        if (now == Today) return true;
        ReceivedOn = Today = now;
        return false;
    }

    private async Task ReloadAsync(string? select)
    {
        var lots = await _api.GetMaterialLotsAsync();
        Lots.Clear();
        foreach (var x in lots) Lots.Add(x);
        Selected = Lots.FirstOrDefault(x => x.MaterialLotId == select);
    }

    private Task ReceiveAsync() => TryAsync(async () =>
    {
        if (!CheckToday()) throw new DomainException("날짜가 바뀌었습니다. 입고일을 확인하고 다시 누르세요.");
        if (!int.TryParse(Qty, out var qty)) throw new DomainException("수량은 숫자로 입력하세요.");
        var lot = await _api.ReceiveMaterialAsync(Material!.ItemCode, qty, SupplierLot, DateOnly.FromDateTime(ReceivedOn!.Value));
        (Qty, SupplierLot, ReceivedOn) = ("", "", Today);   // 어제 날짜가 남아 다음 입고에 쓰이지 않게
        await ShowSavedAsync($"입고했습니다: {lot.MaterialLotId} (입고일 {lot.ReceivedOn:yyyy-MM-dd})", () => ReloadAsync(lot.MaterialLotId));
    });

    private Task LabelAsync() => TryAsync(async () =>
    {
        if (await _labels.IssueAsync(Selected!.MaterialLotId, LabelReason) is not { } done) return;
        LabelReason = "";
        Show(done);
    });
}
