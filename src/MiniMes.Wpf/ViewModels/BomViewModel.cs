using System.Collections.ObjectModel;
using MiniMes.ApiClient;
using MiniMes.Core.Common;
using MiniMes.Core.Items;
using MiniMes.Core.Materials;
using MiniMes.Core.Routes;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

/// <summary>제품마다 공정별로 들어가는 원자재를 미리 정한다. (EP19)</summary>
public class BomViewModel : PageViewModel
{
    private readonly MesApiClient _api;
    private Item? _product, _child;
    private RouteStep? _step;
    private BomLine? _selected;
    private string _qtyPer = "", _editQty = "";
    private int _request;

    public BomViewModel(MesApiClient api)
    {
        _api = api;
        AddCommand = new AsyncCommand(AddAsync, () => _api.Session.IsManager && Product != null && Step != null && Child != null && !string.IsNullOrWhiteSpace(QtyPer));
        ChangeCommand = new AsyncCommand(ChangeAsync, () => _api.Session.IsManager && Selected != null && !string.IsNullOrWhiteSpace(EditQty) && EditQty.Trim() != Selected.QtyPer.ToString());
        RemoveCommand = new AsyncCommand(RemoveAsync, () => _api.Session.IsManager && Selected != null);
    }

    public override string Title => "BOM 관리";
    public AsyncCommand AddCommand { get; }
    public AsyncCommand ChangeCommand { get; }
    public AsyncCommand RemoveCommand { get; }
    public ObservableCollection<Item> Products { get; } = [];
    public ObservableCollection<Item> Materials { get; } = [];
    public ObservableCollection<RouteStep> Steps { get; } = [];
    public ObservableCollection<BomLine> Lines { get; } = [];

    /// <summary>제품을 고르면 공정과 BOM 을 바로 조회한다.</summary>
    public Item? Product
    {
        get => _product;
        set
        {
            if (!Set(ref _product, value)) return;
            LinesLoaded = TryAsync(LoadLinesAsync);
            ReportErrors(LinesLoaded);
        }
    }

    /// <summary>가장 최근에 시작한 자동 조회.</summary>
    public Task LinesLoaded { get; private set; } = Task.CompletedTask;

    public RouteStep? Step { get => _step; set => Set(ref _step, value); }
    public Item? Child { get => _child; set => Set(ref _child, value); }
    public string QtyPer { get => _qtyPer; set => Set(ref _qtyPer, value); }
    public string EditQty { get => _editQty; set => Set(ref _editQty, value); }

    public BomLine? Selected
    {
        get => _selected;
        set { if (Set(ref _selected, value)) EditQty = value?.QtyPer.ToString() ?? ""; }
    }

    public override async Task LoadAsync()
    {
        var (product, child) = (Product?.ItemCode, Child?.ItemCode);
        var items = await _api.GetItemsAsync();
        Products.Clear();
        foreach (var item in items.Where(x => x.RouteCode != null)) Products.Add(item);
        Materials.Clear();
        foreach (var item in items.Where(x => x.ItemType == ItemType.Raw)) Materials.Add(item);
        Child = Materials.FirstOrDefault(x => x.ItemCode == child);
        // 자동 조회를 거치지 않고 선택만 바꾼 뒤, 여기서 한 번만 조회한다.
        Set(ref _product, Products.FirstOrDefault(x => x.ItemCode == product) ?? Products.FirstOrDefault(), nameof(Product));
        await LoadLinesAsync();
    }

    private async Task LoadLinesAsync()
    {
        var request = ++_request;
        var (product, step) = (Product, Step?.OpSeq);
        IReadOnlyList<RouteStep> steps = product == null ? [] : await _api.GetStepsAsync(product.RouteCode!);
        IReadOnlyList<BomLine> lines = product == null ? [] : await _api.GetBomAsync(product.ItemCode);

        if (request != _request) return;   // 그사이 새 조회가 시작됐다면 버린다
        Steps.Clear();
        foreach (var x in steps) Steps.Add(x);
        Step = Steps.FirstOrDefault(x => x.OpSeq == step);
        Lines.Clear();
        foreach (var x in lines) Lines.Add(x);
        Selected = null;
    }

    private static async void ReportErrors(Task task) => await task;

    private static int Number(string text) =>
        int.TryParse(text, out var value) ? value : throw new DomainException("수량은 숫자로 입력하세요.");

    private Task AddAsync() => TryAsync(async () =>
    {
        var line = await _api.RegisterBomLineAsync(Product!.ItemCode, Step!.OpSeq, Child!.ItemCode, Number(QtyPer));
        QtyPer = "";
        Child = null;
        await ShowSavedAsync($"추가했습니다: {line.OpSeq} 공정 {line.ChildCode} × {line.QtyPer}", LoadLinesAsync);
    });

    private Task ChangeAsync() => SaveAsync(line => _api.ChangeBomLineAsync(line, Number(EditQty)),
        (line, saved) => $"바꿨습니다: {line.ChildCode} × {line.QtyPer} → {saved.QtyPer}");

    private Task RemoveAsync() => SaveAsync(_api.RemoveBomLineAsync, (line, _) => $"삭제했습니다: {line.OpSeq} 공정 {line.ChildCode}");

    /// <summary>거절되면(다른 단말이 먼저 바꿈) 최신 내용을 다시 읽어 보여 준다.</summary>
    private async Task SaveAsync(Func<BomLine, Task<BomLine>> save, Func<BomLine, BomLine, string> message)
    {
        var line = Selected!;
        BomLine? saved = null;
        if (await TryAsync(async () => saved = await save(line))) await ShowSavedAsync(message(line, saved!), LoadLinesAsync);
        else await TryAsync(LoadLinesAsync);
    }
}
