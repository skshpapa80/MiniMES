using MiniMes.Contracts;
using MiniMes.ApiClient;
using System.Collections.ObjectModel;
using System.Windows.Input;
using MiniMes.Core.Common;
using MiniMes.Core.Items;
using MiniMes.Core.WorkOrders;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

/// <summary>상태 필터 항목. State 가 null 이면 전체.</summary>
public record StateFilter(string Text, WorkOrderState? State);

public class WorkOrdersViewModel : PageViewModel
{
    private readonly MesApiClient _api;
    private IReadOnlyList<WorkOrderDto> _all = [];
    private WorkOrderDto? _selected;
    private StateFilter _filter;
    private Item? _item;
    private string _goalQty = "", _goodQty = "", _defectQty = "";

    public WorkOrdersViewModel(MesApiClient api)
    {
        _api = api;
        _filter = Filters[0];

        CreateCommand = new AsyncCommand(CreateAsync, () => _api.Session.IsManager && TargetItem != null && !string.IsNullOrWhiteSpace(GoalQty));
        ReleaseCommand = new AsyncCommand(() => ChangeAsync("확정", _api.ReleaseAsync),
            () => _api.Session.IsManager && Selected?.CanRelease == true);
        StartCommand = new AsyncCommand(() => ChangeAsync("작업 시작", _api.StartAsync),
            () => _api.Session.IsManager && Selected?.CanStart == true);
        ReportCommand = new AsyncCommand(ReportAsync, () => _api.Session.IsManager && Selected?.CanReport == true);
        CompleteCommand = new AsyncCommand(() => ChangeAsync("완료", _api.CompleteAsync),
            () => _api.Session.IsManager && Selected?.CanComplete == true);
        CloseCommand = new AsyncCommand(() => ChangeAsync("마감", _api.CloseAsync),
            () => _api.Session.IsManager && Selected?.CanClose == true);
    }

    public override string Title => "작업지시";
    public AsyncCommand CreateCommand { get; }
    public AsyncCommand ReleaseCommand { get; }
    public AsyncCommand StartCommand { get; }
    public AsyncCommand ReportCommand { get; }
    public AsyncCommand CompleteCommand { get; }
    public AsyncCommand CloseCommand { get; }

    public ObservableCollection<WorkOrderDto> Orders { get; } = [];
    public ObservableCollection<Item> Items { get; } = [];

    public IReadOnlyList<StateFilter> Filters { get; } =
    [
        new("전체", null), new("생성", WorkOrderState.Created), new("확정", WorkOrderState.Released),
        new("진행", WorkOrderState.InProgress), new("완료", WorkOrderState.Completed),
        new("마감", WorkOrderState.Closed),
    ];

    public WorkOrderDto? Selected
    {
        get => _selected;
        set { if (Set(ref _selected, value)) CommandManager.InvalidateRequerySuggested(); }
    }

    public StateFilter Filter
    {
        get => _filter;
        set { if (Set(ref _filter, value)) ApplyFilter(Selected?.OrderNo); }
    }

    // 이름을 Item 으로 지으면 WPF 바인딩이 인덱서로 오해해 오류가 난다.
    public Item? TargetItem { get => _item; set => Set(ref _item, value); }
    public string GoalQty { get => _goalQty; set => Set(ref _goalQty, value); }
    public string GoodQty { get => _goodQty; set => Set(ref _goodQty, value); }
    public string DefectQty { get => _defectQty; set => Set(ref _defectQty, value); }

    public override Task LoadAsync() => ReloadAsync(Selected?.OrderNo);

    private async Task ReloadAsync(string? selectOrderNo)
    {
        var itemCode = TargetItem?.ItemCode;
        _all = await _api.GetOrdersAsync();
        var items = await _api.GetProducibleItemsAsync();

        Items.Clear();
        foreach (var item in items) Items.Add(item);
        TargetItem = Items.FirstOrDefault(x => x.ItemCode == itemCode);
        ApplyFilter(selectOrderNo);
    }

    private void ApplyFilter(string? selectOrderNo)
    {
        Orders.Clear();
        foreach (var order in _all.Where(x => Filter.State == null || x.State == Filter.State)) Orders.Add(order);
        Selected = Orders.FirstOrDefault(x => x.OrderNo == selectOrderNo);
    }

    private Task CreateAsync() => TryAsync(async () =>
    {
        var goal = Number(GoalQty, "목표 수량");
        var order = await _api.CreateOrderAsync(TargetItem!.ItemCode, goal);
        GoalQty = "";
        Filter = Filters[0];
        await ReloadAsync(order.OrderNo);
        Show($"작업지시를 만들었습니다: {order.OrderNo}");
    });

    private async Task ReportAsync()
    {
        var saved = await ChangeAsync("실적 등록", seen =>
            _api.ReportAsync(seen, Number(GoodQty, "양품 수량"), Number(DefectQty, "불량 수량")));
        if (saved) GoodQty = DefectQty = "";
    }

    /// <summary>상태를 바꾸고 목록을 다시 읽는다. 실패해도 다시 읽어 최신 상태를 보여 준다.</summary>
    private async Task<bool> ChangeAsync(string action, Func<WorkOrderDto, Task<WorkOrderDto>> change)
    {
        var seen = Selected!;
        var saved = false;
        await TryAsync(async () =>
        {
            await change(seen);
            saved = true;
            Show($"{action}: {seen.OrderNo}");
        });
        await TryAsync(() => ReloadAsync(seen.OrderNo));
        return saved;
    }

    private static int Number(string text, string label) =>
        string.IsNullOrWhiteSpace(text) ? 0
        : int.TryParse(text, out var value) ? value
        : throw new DomainException($"{label}은(는) 숫자로 입력하세요.");
}
