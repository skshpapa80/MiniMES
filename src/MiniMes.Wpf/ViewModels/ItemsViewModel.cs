using MiniMes.ApiClient;
using System.Collections.ObjectModel;
using MiniMes.Core.Items;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

public class ItemsViewModel : PageViewModel
{
    private readonly MesApiClient _api;
    private IReadOnlyList<Item> _all = [];
    private Item? _selected;
    private string _search = "", _code = "", _name = "", _spec = "", _unit = "EA", _routeCode = "";
    private ItemType _type = ItemType.Raw;

    public ItemsViewModel(MesApiClient api)
    {
        _api = api;
        SaveCommand = new AsyncCommand(SaveAsync,
            () => _api.Session.IsManager && !string.IsNullOrWhiteSpace(Code) && !string.IsNullOrWhiteSpace(Name));
    }

    public override string Title => "품목 관리";
    public AsyncCommand SaveCommand { get; }
    public ObservableCollection<Item> Items { get; } = [];
    public ObservableCollection<string> RouteCodes { get; } = [];
    public IReadOnlyList<ItemType> ItemTypes { get; } = Enum.GetValues<ItemType>();

    public Item? Selected { get => _selected; set => Set(ref _selected, value); }
    public string Search { get => _search; set { if (Set(ref _search, value)) ApplyFilter(); } }
    public string Code { get => _code; set => Set(ref _code, value); }
    public string Name { get => _name; set => Set(ref _name, value); }
    public ItemType Type { get => _type; set => Set(ref _type, value); }
    public string Spec { get => _spec; set => Set(ref _spec, value); }
    public string Unit { get => _unit; set => Set(ref _unit, value); }
    public string RouteCode { get => _routeCode; set => Set(ref _routeCode, value ?? ""); }

    public override async Task LoadAsync()
    {
        var routeCode = RouteCode;
        _all = await _api.GetItemsAsync();
        var codes = await _api.GetRouteCodesAsync();

        RouteCodes.Clear();
        RouteCodes.Add("");   // 루트 없음
        foreach (var code in codes) RouteCodes.Add(code);
        RouteCode = routeCode;
        ApplyFilter();
    }

    private Task SaveAsync() => TryAsync(async () =>
    {
        var item = await _api.RegisterItemAsync(Code, Name, Type, Spec, Unit, RouteCode);

        Search = Code = Name = Spec = RouteCode = "";
        await ShowSavedAsync($"저장했습니다: {item.ItemCode}", async () =>
        {
            await LoadAsync();
            Selected = Items.FirstOrDefault(x => x.ItemCode == item.ItemCode);
        });
    });

    private void ApplyFilter()
    {
        var word = Search.Trim();
        Items.Clear();
        foreach (var item in _all.Where(x =>
                     x.ItemCode.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                     x.ItemName.Contains(word, StringComparison.OrdinalIgnoreCase)))
            Items.Add(item);
    }
}
