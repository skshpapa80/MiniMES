using MiniMes.Contracts;
using MiniMes.ApiClient;
using System.Collections.ObjectModel;
using System.Windows.Input;
using MiniMes.Core.Common;
using MiniMes.Core.Lots;
using MiniMes.Core.Quality;
using MiniMes.Core.Services;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

/// <summary>현장 작업자용 POP: 바코드 → 투입 → 완료</summary>
public class PopViewModel : PageViewModel
{
    private readonly MesApiClient _api;
    private LotInfoDto? _info;
    private string _barcode = "", _equipment = "", _materials = "";
    private IReadOnlyList<DefectEntry> _defects = [];

    public PopViewModel(MesApiClient api)
    {
        _api = api;
        ScanCommand = new AsyncCommand(ScanAsync, () => !string.IsNullOrWhiteSpace(Barcode));
        TrackInCommand = new AsyncCommand(TrackInAsync, () => Info is { Lot.Status: LotStatus.Waiting, Next: not null });
        TrackOutCommand = new AsyncCommand(TrackOutAsync, () => Info?.Lot.Status == LotStatus.Running);
    }

    public override string Title => "POP";
    public AsyncCommand ScanCommand { get; }
    public AsyncCommand TrackInCommand { get; }
    public AsyncCommand TrackOutCommand { get; }

    public LotInfoDto? Info
    {
        get => _info;
        private set
        {
            if (!Set(ref _info, value)) return;
            OnPropertyChanged(nameof(Needs));
            OnPropertyChanged(nameof(DefectLabel));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public string Barcode
    {
        get => _barcode;
        set { if (Set(ref _barcode, value)) CommandManager.InvalidateRequerySuggested(); }
    }

    public string Equipment { get => _equipment; set => Set(ref _equipment, value ?? ""); }
    public ObservableCollection<EquipmentItem> Equipments { get; } = [];   // 등록한 설비에서 고른다 (EP22)
    /// <summary>사용 중인 불량 코드마다 입력칸 하나 (EP13)</summary>
    public IReadOnlyList<DefectEntry> Defects { get => _defects; private set => Set(ref _defects, value); }
    public string DefectLabel => Info?.Current?.IsInspection == true ? "검사 불량" : "불량";
    public string Materials { get => _materials; set => Set(ref _materials, value); }   // 스캔한 원자재 Lot (띄어 쓰기로 여러 개)

    /// <summary>다음 공정에 넣을 원자재 안내 — 없으면 빈 문자열</summary>
    public string Needs => Info is { Lot.Status: LotStatus.Waiting, Needs.Count: > 0 } info
        ? "필요 원자재: " + string.Join(", ", info.Needs.Select(x => $"{x.ItemCode} {x.Qty}개"))
        : "";

    /// <summary>화면을 다시 열면 보고 있던 Lot 의 최신 상태를 읽는다.</summary>
    public override async Task LoadAsync()
    {
        await TryAsync(LoadCodesAsync);
        await RefreshAsync();
    }

    private async Task LoadCodesAsync()
    {
        Defects = (await _api.GetDefectCodesAsync()).Where(x => x.IsActive).Select(x => new DefectEntry(x.Code, x.Name)).ToList();
        var facilities = await _api.GetFacilitiesAsync();
        var equipment = Equipment;   // 목록을 비우면 고른 값도 지워진다
        Equipments.Fill(facilities);
        Select(equipment);
    }

    private void Select(string? equipment)
    {
        Equipments.Ensure(equipment ?? "");
        Equipment = equipment ?? "";
    }

    private Task ScanAsync() => TryAsync(async () =>
    {
        var barcode = Barcode;
        Barcode = "";   // 다음 스캔을 바로 받을 수 있게 비운다
        Info = null;
        if (Defects.Count == 0) await LoadCodesAsync();
        Info = await _api.ScanAsync(barcode);
        Select(Info.Next?.EquipmentCode);
        ClearDefects();
        Materials = "";
        Show($"스캔: {Info.Lot.LotId}");
    });

    private Task TrackInAsync() => TrackAsync("투입", lotId => _api.TrackInAsync(lotId, Equipment,
        Materials.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));

    private Task TrackOutAsync() => TrackAsync("완료", lotId =>
    {
        var counts = new List<DefectCount>();
        foreach (var d in Defects.Where(x => !string.IsNullOrWhiteSpace(x.Qty)))
        {
            if (!int.TryParse(d.Qty, out var qty)) throw new DomainException("불량 수량은 숫자로 입력하세요.");
            if (qty != 0) counts.Add(new DefectCount(d.Code, qty));
        }
        return _api.TrackOutAsync(lotId, [.. counts]);
    });

    private void ClearDefects()
    {
        foreach (var d in Defects) d.Qty = "";
    }

    private async Task TrackAsync(string action, Func<string, Task<LotInfoDto>> track)
    {
        var lotId = Info!.Lot.LotId;
        var step = (Info.Current ?? Info.Next)?.OpName;
        var saved = await TryAsync(async () =>
        {
            Info = await track(lotId);
            Select(Info.Next?.EquipmentCode);   // 앞 공정의 설비가 남지 않게
            ClearDefects();
            Materials = "";
            Show($"{step} {action}: {lotId}");
        });
        if (!saved) await RefreshAsync();   // 거절되면 최신 상태를 다시 읽는다
    }

    private async Task RefreshAsync()
    {
        if (Info is not { } info) return;
        await TryAsync(async () => Info = await _api.ScanAsync(info.Lot.LotId));
    }
}
/// <summary>불량 코드 하나의 입력칸</summary>
public class DefectEntry(string code, string name) : ObservableObject
{
    private string _qty = "";
    public string Code { get; } = code;
    public string Name { get; } = name;
    public string Qty { get => _qty; set => Set(ref _qty, value); }
}
