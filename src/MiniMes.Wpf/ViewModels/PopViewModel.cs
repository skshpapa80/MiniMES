using MiniMes.Contracts;
using MiniMes.ApiClient;
using System.Windows.Input;
using MiniMes.Core.Common;
using MiniMes.Core.Lots;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

/// <summary>현장 작업자용 POP: 바코드 → 투입 → 완료</summary>
public class PopViewModel : PageViewModel
{
    private readonly MesApiClient _api;
    private LotInfoDto? _info;
    private string _barcode = "", _equipment = "", _defectQty = "", _materials = "";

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
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public string Barcode
    {
        get => _barcode;
        set { if (Set(ref _barcode, value)) CommandManager.InvalidateRequerySuggested(); }
    }

    public string Equipment { get => _equipment; set => Set(ref _equipment, value); }
    public string DefectQty { get => _defectQty; set => Set(ref _defectQty, value); }
    public string Materials { get => _materials; set => Set(ref _materials, value); }   // 스캔한 원자재 Lot (띄어 쓰기로 여러 개)

    /// <summary>다음 공정에 넣을 원자재 안내 — 없으면 빈 문자열</summary>
    public string Needs => Info is { Lot.Status: LotStatus.Waiting, Needs.Count: > 0 } info
        ? "필요 원자재: " + string.Join(", ", info.Needs.Select(x => $"{x.ItemCode} {x.Qty}개"))
        : "";

    /// <summary>화면을 다시 열면 보고 있던 Lot 의 최신 상태를 읽는다.</summary>
    public override Task LoadAsync() => RefreshAsync();

    private Task ScanAsync() => TryAsync(async () =>
    {
        var barcode = Barcode;
        Barcode = "";   // 다음 스캔을 바로 받을 수 있게 비운다
        Info = null;
        Info = await _api.ScanAsync(barcode);
        Equipment = Info.Next?.EquipmentCode ?? "";
        DefectQty = "";
        Materials = "";
        Show($"스캔: {Info.Lot.LotId}");
    });

    private Task TrackInAsync() => TrackAsync("투입", lotId => _api.TrackInAsync(lotId, Equipment,
        Materials.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));

    private Task TrackOutAsync() => TrackAsync("완료", lotId =>
    {
        var defect = 0;
        if (!string.IsNullOrWhiteSpace(DefectQty) && !int.TryParse(DefectQty, out defect))
            throw new DomainException("불량 수량은 숫자로 입력하세요.");
        return _api.TrackOutAsync(lotId, defect);
    });

    private async Task TrackAsync(string action, Func<string, Task<LotInfoDto>> track)
    {
        var lotId = Info!.Lot.LotId;
        var step = (Info.Current ?? Info.Next)?.OpName;
        await TryAsync(async () =>
        {
            var info = await track(lotId);
            Equipment = info.Next?.EquipmentCode ?? "";   // 앞 공정의 설비가 남지 않게
            DefectQty = "";
            Materials = "";
            Show($"{step} {action}: {lotId}");
        });
        await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (Info is not { } info) return;
        await TryAsync(async () => Info = await _api.ScanAsync(info.Lot.LotId));
    }
}