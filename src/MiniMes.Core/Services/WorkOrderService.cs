using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Common;
using MiniMes.Core.Items;
using MiniMes.Core.Lots;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Core.Services;

/// <summary>작업지시 생성과 상태 변경.</summary>
public class WorkOrderService(
    IWorkOrderRepository orders, IItemRepository items, ILotRepository lots,
    AuditTrail audit, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public const int MaxQty = 9_999_999;

    private DateTime Now => clock.GetLocalNow().DateTime;

    public Task<IReadOnlyList<WorkOrder>> GetOrdersAsync() => orders.ListAsync();

    /// <summary>생산할 수 있는 품목 = 사용 중이고 공정 루트가 있는 품목.</summary>
    public async Task<IReadOnlyList<Item>> GetProducibleItemsAsync() =>
        (await items.ListAsync()).Where(CanProduce).ToList();

    public async Task<WorkOrder> CreateAsync(string itemCode, int goalQty)
    {
        if (goalQty <= 0) throw new DomainException("목표 수량은 1 이상이어야 합니다.");
        if (goalQty > MaxQty) throw new DomainException($"수량은 {MaxQty} 이하여야 합니다.");
        var item = await items.FindAsync(itemCode)
                   ?? throw new DomainException($"없는 품목입니다: {itemCode}");
        if (!CanProduce(item))
            throw new DomainException($"공정 루트가 없거나 사용하지 않는 품목입니다: {itemCode}");

        var now = Now;
        var order = new WorkOrder
        {
            OrderNo = WorkOrderNo.Create(now, await orders.NextSequenceAsync(now)),
            ItemCode = itemCode,
            GoalQty = goalQty,
        };
        await orders.AddAsync(order);
        await audit.WriteAsync(AuditAction.OrderCreated, order.OrderNo, $"{itemCode}, 목표 {goalQty}");
        await unitOfWork.SaveChangesAsync();
        return order;
    }

    // seen = 사용자가 화면에서 보고 있던 작업지시
    public Task<WorkOrder> ReleaseAsync(OrderSnapshot seen) => ChangeAsync(seen, AuditAction.OrderReleased, x => x.Release());
    public Task<WorkOrder> StartAsync(OrderSnapshot seen) => ChangeAsync(seen, AuditAction.OrderStarted, x => x.Start(Now));
    public Task<WorkOrder> CloseAsync(OrderSnapshot seen) => ChangeAsync(seen, AuditAction.OrderClosed, x => x.Close());

    public Task<WorkOrder> CompleteAsync(OrderSnapshot seen) =>
        ChangeAsync(seen, AuditAction.OrderCompleted, x => x.Complete(Now), check: async () =>
        {
            var open = (await lots.ListByOrderAsync(seen.OrderNo)).FirstOrDefault(x => x.Status != LotStatus.Finished);
            if (open != null) throw new DomainException($"아직 끝나지 않은 Lot이 있습니다: {open.LotId}");
        });

    public async Task<WorkOrder> ReportAsync(OrderSnapshot seen, int good, int defect)
    {
        if (good > MaxQty || defect > MaxQty) throw new DomainException($"수량은 {MaxQty} 이하여야 합니다.");
        if (good == 0 && defect == 0) throw new DomainException("양품이나 불량 수량을 입력하세요.");
        return await ChangeAsync(seen, AuditAction.ResultReported, x => x.ReportResult(good, defect),
            $"양품 {good}, 불량 {defect}", check: async () =>
            {
                if ((await lots.ListByOrderAsync(seen.OrderNo)).Count > 0)
                    throw new DomainException("Lot이 있는 작업지시는 POP에서 실적이 등록됩니다.");
            });
    }

    /// <summary>최신 상태를 읽고 → 규칙에 따라 바꾸고 → 기록과 함께 저장한다.</summary>
    private async Task<WorkOrder> ChangeAsync(
        OrderSnapshot seen, AuditAction action, Action<WorkOrder> change, string? detail = null, Func<Task>? check = null)
    {
        var order = await orders.FindAsync(seen.OrderNo)
                    ?? throw new DomainException($"없는 작업지시입니다: {seen.OrderNo}");
        if (order.State != seen.State)
            throw new DomainException("다른 단말에서 먼저 변경했습니다. 최신 내용을 확인하세요.");
        if (check != null) await check();   // 작업지시보다 나중에 읽는다. 그 뒤의 변경은 저장이 막는다
        change(order);
        await audit.WriteAsync(action, order.OrderNo, detail ?? $"{seen.State} → {order.State}");
        await unitOfWork.SaveChangesAsync();
        return order;
    }

    private static bool CanProduce(Item item) => item.IsActive && item.RouteCode != null;
}
