using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Common;
using MiniMes.Core.Items;
using MiniMes.Core.Lots;
using MiniMes.Core.Routes;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Core.Services;

/// <summary>POP 화면에 보여 줄 Lot 정보. Current = 진행 중인 공정, Next = 다음 공정.</summary>
public record LotInfo(Lot Lot, Item Product, RouteStep? Current, RouteStep? Next);

/// <summary>Lot 생성, 공정 투입(Track-in)과 완료(Track-out).</summary>
public class LotService(
    ILotRepository lots, IWorkOrderRepository orders, IItemRepository items,
    IRouteRepository routes, AuditTrail audit, IUnitOfWork unitOfWork, TimeProvider clock)
{
    private DateTime Now => clock.GetLocalNow().DateTime;

    public Task<IReadOnlyList<Lot>> GetLotsAsync() => lots.ListAsync();

    public Task<IReadOnlyList<WorkOrder>> GetOpenOrdersAsync() => orders.ListByStateAsync(WorkOrderState.InProgress);

    public async Task<Lot> CreateAsync(string orderNo, string lineCode, int qty)
    {
        var line = lineCode.Trim();
        if (line.Length is < 1 or > 3 || !line.All(char.IsAsciiLetterOrDigit))
            throw new DomainException("라인 코드는 영문·숫자 1~3자로 입력하세요.");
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

    public async Task<LotInfo> TrackInAsync(string lotId, string? equipment)
    {
        var info = await ScanAsync(lotId);
        var lot = info.Lot;
        if (lot.Status == LotStatus.Running) throw new DomainException("이미 투입된 Lot입니다. 먼저 공정을 완료하세요.");
        if (lot.Status == LotStatus.Finished) throw new DomainException("모든 공정을 마친 Lot입니다.");
        var step = info.Next ?? throw new DomainException("다음 공정이 없습니다. 공정 루트를 확인하세요.");
        await GetRunningOrderAsync(lot.OrderNo);

        var eqp = string.IsNullOrWhiteSpace(equipment) ? step.EquipmentCode : equipment.Trim().ToUpperInvariant();
        if (eqp?.Length > 30) throw new DomainException("설비 코드는 30자 이하로 입력하세요.");
        lot.TrackIn(step.OpSeq, step.OpCode, eqp, audit.UserId, Now);
        await audit.WriteAsync(AuditAction.TrackIn, lot.LotId, $"{step.OpSeq} {step.OpCode}, 설비 {eqp ?? "-"}");
        await unitOfWork.SaveChangesAsync();
        return await GetInfoAsync(lot);
    }

    public async Task<LotInfo> TrackOutAsync(string lotId, int defect)
    {
        var info = await ScanAsync(lotId);
        var lot = info.Lot;
        if (lot.Status != LotStatus.Running) throw new DomainException("투입된 Lot이 아닙니다. 먼저 공정에 투입하세요.");
        if (defect < 0 || defect > lot.Qty) throw new DomainException($"불량 수량은 0~{lot.Qty} 사이로 입력하세요.");

        var good = lot.Qty - defect;
        var isLast = info.Next == null;
        lot.TrackOut(good, defect, audit.UserId, Now, isLast);
        await audit.WriteAsync(AuditAction.TrackOut, lot.LotId, $"{lot.CurrentOpSeq} 공정, 양품 {good}, 불량 {defect}");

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
        return new LotInfo(lot, item,
            lot.Status == LotStatus.Running ? steps.FirstOrDefault(x => x.OpSeq == lot.CurrentOpSeq) : null,
            lot.Status == LotStatus.Finished ? null : steps.NextOf(lot.CurrentOpSeq));
    }

    private async Task<WorkOrder> GetRunningOrderAsync(string orderNo)
    {
        var order = await orders.FindAsync(orderNo) ?? throw new DomainException($"없는 작업지시입니다: {orderNo}");
        return order.CanReport ? order : throw new DomainException($"진행 중인 작업지시가 아닙니다: {orderNo}");
    }
}
