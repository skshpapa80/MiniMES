using MiniMes.Core.Common;
using MiniMes.Core.Materials;
using MiniMes.Core.Quality;

namespace MiniMes.Core.Lots;

public enum LotStatus
{
    Waiting,   // 공정 대기
    Running,   // 공정 진행 (Track-in 됨)
    Finished,  // 전 공정 완료
}

/// <summary>Lot 이력 (TB_LOT_HISTORY) — 공정 1회 투입/완료 기록</summary>
public class LotHistory
{
    public long Id { get; init; }
    public required string LotId { get; init; }
    public required int OpSeq { get; init; }
    public required string StepCode { get; init; }
    public string? EquipmentCode { get; init; }
    public string? LineCode { get; init; }       // 투입할 때의 라인. 설비를 나중에 옮겨도 바뀌지 않는다 (EP22)
    public required DateTime TrackInDt { get; init; }
    public DateTime? TrackOutDt { get; set; }
    public int GoodQty { get; set; }
    public int DefectQty { get; set; }
    public string? TrackInUser { get; init; }    // 투입한 사람 (EP11 이전 이력은 비어 있음)
    public string? TrackOutUser { get; set; }    // 완료한 사람
}

/// <summary>생산 Lot — 작업지시에 따라 현장에 투입되는 단위</summary>
public class Lot
{
    private readonly List<LotHistory> _histories = [];
    private readonly List<LotMaterial> _materials = [];
    private readonly List<LotDefect> _defects = [];

    public required string LotId { get; init; }      // PK (규칙 기반 코드)
    public required string OrderNo { get; init; }
    public required string ItemCode { get; init; }
    public required int Qty { get; set; }
    public LotStatus Status { get; private set; } = LotStatus.Waiting;
    public int CurrentOpSeq { get; private set; }
    public IReadOnlyList<LotHistory> Histories => _histories;
    public IReadOnlyList<LotMaterial> Materials => _materials;   // 공정마다 들어간 원자재 Lot (EP12)
    public IReadOnlyList<LotDefect> Defects => _defects;         // 공정마다 불량 코드별 수량 (EP13)

    /// <summary>공정 투입 — 원자재가 들어가는 공정이면 쓴 원자재 Lot 도 함께 남긴다.</summary>
    public LotHistory TrackIn(int opSeq, string stepCode, string? equipment, string userId, DateTime now,
        IReadOnlyList<MaterialUse>? materials = null, string? line = null)
    {
        if (Status != LotStatus.Waiting)
            throw new DomainException($"Lot {LotId} 는 대기 상태가 아닙니다. (현재: {Status})");
        if (opSeq <= CurrentOpSeq)
            throw new DomainException($"이미 지난 공정입니다. (현재 {CurrentOpSeq}, 요청 {opSeq})");

        var history = new LotHistory
        {
            LotId = LotId, OpSeq = opSeq, StepCode = stepCode,
            EquipmentCode = equipment, LineCode = line, TrackInDt = now, TrackInUser = userId,
        };
        _histories.Add(history);
        foreach (var use in materials ?? [])
        {
            use.Lot.Consume(use.Qty);
            _materials.Add(new LotMaterial
            {
                LotId = LotId, OpSeq = opSeq, MaterialLotId = use.Lot.MaterialLotId,
                ItemCode = use.Lot.ItemCode, Qty = use.Qty,
            });
        }
        CurrentOpSeq = opSeq;
        Status = LotStatus.Running;
        return history;
    }

    /// <summary>공정 완료 — 불량은 코드별로 남기고, 양품만 다음 공정으로 넘어간다.</summary>
    public void TrackOut(IReadOnlyList<DefectCount> defects, string userId, DateTime now, bool isLastStep)
    {
        if (Status != LotStatus.Running)
            throw new DomainException($"Lot {LotId} 는 진행 중이 아닙니다.");
        var defect = DefectRules.Total(defects, Qty);   // 불량 수량 = 코드별 수량의 합
        var good = Qty - defect;

        var current = _histories[^1];
        foreach (var d in defects)
            _defects.Add(new LotDefect { LotId = LotId, OpSeq = current.OpSeq, DefectCode = d.Code, Qty = d.Qty });
        current.TrackOutDt = now;
        current.GoodQty = good;
        current.DefectQty = defect;
        current.TrackOutUser = userId;

        Qty = good;
        Status = isLastStep || good == 0 ? LotStatus.Finished : LotStatus.Waiting;
    }
}
