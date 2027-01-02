using System.Collections.ObjectModel;
using MiniMes.ApiClient;
using MiniMes.Core.Equipments;
using MiniMes.Core.Services;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

/// <summary>왼쪽 목록의 한 줄. Code 가 null 이면 아직 라인을 정하지 않은 설비들이다.</summary>
public record LineRow(string? Code, string Name, bool IsActive, int Count);

/// <summary>왼쪽에서 라인을 고르고, 오른쪽에서 그 라인의 설비를 관리한다. (EP22)</summary>
public class FacilitiesViewModel : PageViewModel
{
    private readonly MesApiClient _api;
    private FacilityData _data = new([], []);
    private LineRow? _line;
    private EquipmentItem? _selected;
    private string _lineCode = "", _lineName = "", _editLineName = "", _code = "", _name = "", _editName = "";
    private string? _editLine;

    public FacilitiesViewModel(MesApiClient api)
    {
        _api = api;
        AddLineCommand = new AsyncCommand(AddLineAsync, () => CanManage && LineCode != "" && LineName != "");
        RenameLineCommand = new AsyncCommand(RenameLineAsync, () => CanManage && SelectedLine?.Code != null && EditLineName != SelectedLine.Name);
        ToggleLineCommand = new AsyncCommand(ToggleLineAsync, () => CanManage && SelectedLine?.Code != null);
        AddCommand = new AsyncCommand(AddAsync, () => CanManage && SelectedLine is { Code: not null, IsActive: true } && Code != "" && Name != "");
        ChangeCommand = new AsyncCommand(ChangeAsync, () => CanManage && Selected != null && EditLine != null
                                                            && (EditName != Selected.Name || EditLine != Selected.LineCode));
        ToggleCommand = new AsyncCommand(ToggleAsync, () => CanManage && Selected != null);
    }

    private bool CanManage => _api.Session.IsManager;
    public override string Title => "라인 · 설비";
    public AsyncCommand AddLineCommand { get; }
    public AsyncCommand RenameLineCommand { get; }
    public AsyncCommand ToggleLineCommand { get; }
    public AsyncCommand AddCommand { get; }
    public AsyncCommand ChangeCommand { get; }
    public AsyncCommand ToggleCommand { get; }

    public ObservableCollection<LineRow> Lines { get; } = [];
    public ObservableCollection<EquipmentItem> Equipments { get; } = [];      // 고른 라인의 설비
    public ObservableCollection<Line> UsableLines { get; } = [];              // 옮길 수 있는 라인

    public LineRow? SelectedLine
    {
        get => _line;
        set { if (Set(ref _line, value)) ShowLine(null); }
    }

    public EquipmentItem? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            (EditName, EditLine) = (value?.Name ?? "", value?.LineCode);
            OnPropertyChanged(nameof(ToggleText));
        }
    }

    public string LineCode { get => _lineCode; set => Set(ref _lineCode, value); }
    public string LineName { get => _lineName; set => Set(ref _lineName, value); }
    public string EditLineName { get => _editLineName; set => Set(ref _editLineName, value); }
    public string Code { get => _code; set => Set(ref _code, value); }
    public string Name { get => _name; set => Set(ref _name, value); }
    public string EditName { get => _editName; set => Set(ref _editName, value); }
    public string? EditLine { get => _editLine; set => Set(ref _editLine, value); }
    public string LineToggleText => SelectedLine?.IsActive == false ? "다시 사용" : "사용 중지";
    public string ToggleText => Selected?.IsActive == false ? "다시 사용" : "사용 중지";
    public string LineTitle => SelectedLine == null ? "설비" : $"{SelectedLine.Name} 설비";

    public override Task LoadAsync() => ReloadAsync(SelectedLine?.Code, Selected?.Code);

    private async Task ReloadAsync(string? line, string? equipment)
    {
        _data = await _api.GetFacilitiesAsync();
        Lines.Clear();
        foreach (var x in _data.Lines) Lines.Add(new LineRow(x.Code, x.Name, x.IsActive, CountOf(x.Code)));
        if (CountOf(null) is > 0 and var count) Lines.Add(new LineRow(null, "라인 미지정", true, count));
        UsableLines.Clear();
        foreach (var x in _data.Lines.Where(x => x.IsActive)) UsableLines.Add(x);

        Set(ref _line, Lines.FirstOrDefault(x => x.Code == line) ?? Lines.FirstOrDefault(), nameof(SelectedLine));
        ShowLine(equipment);
    }

    private int CountOf(string? line) => _data.Equipments.Count(x => x.LineCode == line && x.IsActive);

    private void ShowLine(string? select)
    {
        Equipments.Clear();
        foreach (var x in _data.Equipments.Where(x => SelectedLine != null && x.LineCode == SelectedLine.Code)) Equipments.Add(x);
        Selected = Equipments.FirstOrDefault(x => x.Code == select);
        EditLineName = SelectedLine?.Code == null ? "" : SelectedLine.Name;
        OnPropertyChanged(nameof(LineToggleText));
        OnPropertyChanged(nameof(LineTitle));
    }

    private Task AddLineAsync() => TryAsync(async () =>
    {
        var line = await _api.AddLineAsync(LineCode, LineName);
        LineCode = LineName = "";
        await ShowSavedAsync($"등록했습니다: {line.Code} 라인", () => ReloadAsync(line.Code, null));
    });

    private Task RenameLineAsync() =>
        SaveLineAsync(code => _api.RenameLineAsync(code, EditLineName), line => $"바꿨습니다: {line.Code} {line.Name}");

    private Task ToggleLineAsync()
    {
        var active = !SelectedLine!.IsActive;
        return SaveLineAsync(code => _api.SetLineActiveAsync(code, active), line => $"{line.Code} 라인 {(line.IsActive ? "다시 사용" : "사용 중지")}");
    }

    private async Task SaveLineAsync(Func<string, Task<Line>> save, Func<Line, string> done)
    {
        var code = SelectedLine!.Code!;
        Line? saved = null;
        if (await TryAsync(async () => saved = await save(code))) await ShowSavedAsync(done(saved!), LoadAsync);
    }

    private Task AddAsync() => TryAsync(async () =>
    {
        var added = await _api.AddEquipmentAsync(Code, Name, SelectedLine!.Code!);
        Code = Name = "";
        await ShowSavedAsync($"등록했습니다: {added.LineCode} 라인 {added.Code}", () => ReloadAsync(added.LineCode, added.Code));
    });

    private Task ChangeAsync() => SaveAsync(item => _api.ChangeEquipmentAsync(item, EditName, EditLine!),
        (old, now) => old.LineCode == now.LineCode ? $"바꿨습니다: {now.Code} {now.Name}" : $"옮겼습니다: {now.Code} {old.LineCode ?? "-"} → {now.LineCode} 라인");

    private Task ToggleAsync() => SaveAsync(item => _api.SetEquipmentActiveAsync(item.Code, !item.IsActive),
        (_, now) => $"{now.Code} {(now.IsActive ? "다시 사용" : "사용 중지")}");

    /// <summary>저장한 설비가 있는 라인으로 따라간다. 거절되면 이유를 보여 주고 최신 내용을 다시 읽는다.</summary>
    private async Task SaveAsync(Func<EquipmentItem, Task<EquipmentItem>> save, Func<EquipmentItem, EquipmentItem, string> done)
    {
        var old = Selected!;
        EquipmentItem? now = null;
        if (await TryAsync(async () => now = await save(old))) await ShowSavedAsync(done(old, now!), () => ReloadAsync(now!.LineCode, now.Code));
        else await TryAsync(LoadAsync);
    }
}

/// <summary>화면에서 고를 설비 목록을 만든다.</summary>
public static class EquipmentChoices
{
    /// <summary>사용 중인 설비를 라인 순서로 넣는다. 맨 위는 설비 없이 하는 공정.</summary>
    public static void Fill(this ObservableCollection<EquipmentItem> list, FacilityData data)
    {
        list.Clear();
        list.Add(new EquipmentItem("", "(설비 없음)", null, true, false));
        foreach (var x in data.Equipments.Where(x => x.IsActive).OrderBy(x => x.LineCode).ThenBy(x => x.Code)) list.Add(x);
    }

    /// <summary>공정 루트에 정해 둔 설비가 목록에 없으면(등록 안 함, 사용 중지), 그 사실이 보이게 넣는다.</summary>
    public static void Ensure(this ObservableCollection<EquipmentItem> list, string code)
    {
        if (list.All(x => x.Code != code)) list.Add(new EquipmentItem(code, "(쓸 수 없는 설비)", null, false, false));
    }
}
