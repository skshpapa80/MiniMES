using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Common;
using MiniMes.Core.Equipments;
using MiniMes.Core.Items;
using MiniMes.Core.Lots;
using MiniMes.Core.Materials;
using MiniMes.Core.Quality;
using MiniMes.Core.Routes;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Core.Services;

/// <summary>POP 화면에 보여 줄 Lot 정보. Current = 진행 중인 공정, Next = 다음 공정, Needs = 다음 공정에 넣을 원자재.</summary>
public record LotInfo(Lot Lot, Item Product, RouteStep? Current, RouteStep? Next, IReadOnlyList<MaterialNeed> Needs);

/// <summary>Lot 생성, 공정 투입(Track-in)과 완료(Track-out).</summary>
public class LotService(
    ILotRepository lots, IWorkOrderRepository orders, IItemRepository items,
    IRouteRepository routes, IBomRepository boms, IMaterialLotRepository materials, IDefectCodeRepository defectCodes,
    ILineRepository lines, IEquipmentRepository equipments,
    AuditTrail audit, IUnitOfWork unitOfWork, TimeProvider clock)
{
    private DateTime Now => clock.GetLocalNow().DateTime;

    /// <summary>
    /// 공정 시각. 사람이 찍으면 지금, 설비가 보냈으면 설비에서 일어난 시각(at)이다.
    /// 앞 기록보다 빠르거나 미래일 수 없다. 설비 시계의 1분 이내 오차는 맞춰 준다.
    /// </summary>
    private DateTime TimeOf(Lot lot, DateTime? at)
    {
        if (at is not { } time) return Now;
        var last = lot.Histories.Count == 0 ? DateTime.MinValue : lot.Histories.Max(x => x.TrackOutDt ?? x.TrackInDt);
        if (time < last && last - time > TimeSpan.FromMinutes(1))
            throw new DomainException($"앞 공정 기록({last:HH:mm:ss})보다 빠른 시각입니다: {time:HH:mm:ss}");
        time = time < last ? last : time;
        return time > Now ? Now : time;
    }

    public Task<IReadOnlyList<Lot>> GetLotsAsync() => lots.ListAsync();

    public Task<IReadOnlyList<WorkOrder>> GetOpenOrdersAsync() => orders.ListByStateAsync(WorkOrderState.InProgress);

    public async Task<Lot> CreateAsync(string orderNo, string lineCode, int qty)
    {
        var line = lineCode.Trim().ToUpperInvariant();
        if (await lines.FindAsync(line) is not { IsActive: true })
            throw new DomainException($"사용할 수 없는 라인 코드입니다: {line}. 등록한 라인을 고르세요.");
        if (qty <= 0) throw new DomainException("Lot 수량은 1 이상이어야 합니다.");

        var order = await GetRunningOrderAsync(orderNo);
        var used = (await lots.ListByOrderAsync(orderNo)).Sum(x => x.Qty);   // 불량을 뺀 수량
        if (qty > order.GoalQty - used)
            throw new DomainException($"목표 수량을 넘습니다. 더 만들 수 있는 수량: {order.GoalQty - used}");

        order.Touch();   // 동시에 다른 Lot 이 만들어졌다면 저장이 거부된다
        var now = Now;
        var lot = new Lot
        {
            LotId = LotIdGenerator.Create(now, line, await lots.NextSequenceAsync(now, line)),
            OrderNo = orderNo,
            ItemCode = order.ItemCode,
            Qty = qty,
        };
        await lots.AddAsync(lot);
        await audit.WriteAsync(AuditAction.LotCreated, lot.LotId, $"{orderNo}, 수량 {qty}");
        await unitOfWork.SaveChangesAsync();
        return lot;
    }

    /// <summary>바코드로 Lot 을 찾는다.</summary>
    public async Task<LotInfo> ScanAsync(string barcode)
    {
        var lotId = barcode.Trim().ToUpperInvariant();
        var lot = await lots.FindAsync(lotId) ?? throw new DomainException($"등록되지 않은 Lot입니다: {lotId}");
        return await GetInfoAsync(lot);
    }

    public async Task<LotInfo> TrackInAsync(string lotId, string? equipment, IReadOnlyList<string>? materialLotIds = null, DateTime? at = null)
    {
        var info = await ScanAsync(lotId);
        var lot = info.Lot;
        if (lot.Status == LotStatus.Running) throw new DomainException("이미 투입된 Lot입니다. 먼저 공정을 완료하세요.");
        if (lot.Status == LotStatus.Finished) throw new DomainException("모든 공정을 마친 Lot입니다.");
        var step = info.Next ?? throw new DomainException("다음 공정이 없습니다. 공정 루트를 확인하세요.");
        await GetRunningOrderAsync(lot.OrderNo);

        // 설비가 정해지면 라인도 정해진다. 설비 없이 하는 공정은 Lot 번호의 라인을 쓴다.
        var machine = await equipments.FindUsableAsync(string.IsNullOrWhiteSpace(equipment) ? step.EquipmentCode : equipment);
        var line = machine?.LineCode ?? LotIdGenerator.LineOf(lot.LotId);
        // BOM 에 이 공정의 원자재가 있으면, 스캔한 원자재 Lot 에서 필요한 만큼 나눠 쓴다.
        var bom = (await boms.ListAsync(lot.ItemCode)).Where(x => x.OpSeq == step.OpSeq).ToList();
        var scanned = new List<MaterialLot>();
        foreach (var id in materialLotIds ?? [])
        {
            var code = id.Trim().ToUpperInvariant();
            scanned.Add(await materials.FindAsync(code) ?? throw new DomainException($"등록되지 않은 원자재 Lot 입니다: {code}"));
        }
        var uses = MaterialAllocator.Allocate(bom, lot.Qty, scanned);

        lot.TrackIn(step.OpSeq, step.OpCode, machine?.Code, audit.UserId, TimeOf(lot, at), uses, line);
        var used = uses.Count == 0 ? "" : ", 원자재 " + string.Join(" ", uses.Select(x => $"{x.Lot.MaterialLotId}×{x.Qty}"));
        await audit.WriteAsync(AuditAction.TrackIn, lot.LotId, $"{step.OpSeq} {step.OpCode}, {line ?? "-"} 라인, 설비 {machine?.Code ?? "-"}{used}");
        await unitOfWork.SaveChangesAsync();   // 이력, 투입 원자재, 원자재 잔량, 기록을 한 번에 저장
        return await GetInfoAsync(lot);
    }

    /// <summary>공정 완료 — 불량은 반드시 불량 코드별로 입력한다. 불량이 없으면 빈 목록.</summary>
    public async Task<LotInfo> TrackOutAsync(string lotId, IReadOnlyList<DefectCount> defects, DateTime? at = null)
    {
        var info = await ScanAsync(lotId);
        var lot = info.Lot;
        if (lot.Status != LotStatus.Running) throw new DomainException("투입된 Lot이 아닙니다. 먼저 공정에 투입하세요.");

        var counts = new List<DefectCount>();
        foreach (var d in defects)
        {
            var code = await defectCodes.FindAsync(d.Code.Trim().ToUpperInvariant());
            if (code is not { IsActive: true }) throw new DomainException($"사용할 수 없는 불량 코드입니다: {d.Code}");
            counts.Add(d with { Code = code.Code });
        }

        var isLast = info.Next == null;
        lot.TrackOut(counts, audit.UserId, TimeOf(lot, at), isLast);
        var good = lot.Qty;
        var defect = counts.Sum(x => x.Qty);
        var detail = counts.Count == 0 ? "" : " (" + string.Join(" ", counts.Select(x => $"{x.Code}×{x.Qty}")) + ")";
        await audit.WriteAsync(AuditAction.TrackOut, lot.LotId, $"{lot.CurrentOpSeq} 공정, 양품 {good}, 불량 {defect}{detail}");

        // 불량은 공정마다, 양품은 마지막 공정에서만 작업지시 실적에 더한다.
        var order = await GetRunningOrderAsync(lot.OrderNo);
        order.ReportResult(isLast ? good : 0, defect);

        await unitOfWork.SaveChangesAsync();   // Lot, 이력, 작업지시를 한 번에 저장
        return await GetInfoAsync(lot);
    }

    private async Task<LotInfo> GetInfoAsync(Lot lot)
    {
        var item = await items.FindAsync(lot.ItemCode)
                   ?? throw new DomainException($"없는 품목입니다: {lot.ItemCode}");
        IReadOnlyList<RouteStep> steps = item.RouteCode == null ? [] : await routes.GetStepsAsync(item.RouteCode);
        var next = lot.Status == LotStatus.Finished ? null : steps.NextOf(lot.CurrentOpSeq);
        IReadOnlyList<MaterialNeed> needs = next == null || lot.Status != LotStatus.Waiting
            ? []
            : (await boms.ListAsync(lot.ItemCode)).Where(x => x.OpSeq == next.OpSeq)
                .Select(x => new MaterialNeed(x.ChildCode, (long)x.QtyPer * lot.Qty)).ToList();
        return new LotInfo(lot, item,
            lot.Status == LotStatus.Running ? steps.FirstOrDefault(x => x.OpSeq == lot.CurrentOpSeq) : null,
            next, needs);
    }

    private async Task<WorkOrder> GetRunningOrderAsync(string orderNo)
    {
        var order = await orders.FindAsync(orderNo) ?? throw new DomainException($"없는 작업지시입니다: {orderNo}");
        return order.CanReport ? order : throw new DomainException($"진행 중인 작업지시가 아닙니다: {orderNo}");
    }
}
