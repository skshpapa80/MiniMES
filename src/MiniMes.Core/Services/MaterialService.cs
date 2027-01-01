using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Common;
using MiniMes.Core.Items;
using MiniMes.Core.Materials;

namespace MiniMes.Core.Services;

/// <summary>원자재 Lot 이 들어간 제품 Lot 한 건</summary>
public record MaterialUsage(string LotId, string OrderNo, string ItemCode, int OpSeq, int Qty, DateTime UsedAt, string? UsedBy);

/// <summary>BOM 관리, 예상 수량, 원자재 입고, 추적.</summary>
public class MaterialService(
    IBomRepository boms, IMaterialLotRepository materials, IItemRepository items, IRouteRepository routes,
    ILotRepository lots, AuditTrail audit, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public Task<IReadOnlyList<BomLine>> GetBomAsync(string parentCode) => boms.ListAsync(parentCode.Trim().ToUpperInvariant());

    public async Task<BomLine> RegisterBomLineAsync(string parentCode, int opSeq, string childCode, int qtyPer)
    {
        var parent = await items.FindAsync(parentCode.Trim().ToUpperInvariant())
                     ?? throw new DomainException($"없는 품목입니다: {parentCode}");
        if (parent.RouteCode == null) throw new DomainException($"공정 루트가 없는 품목입니다: {parent.ItemCode}");
        if ((await routes.GetStepsAsync(parent.RouteCode)).All(x => x.OpSeq != opSeq))
            throw new DomainException($"{parent.RouteCode} 루트에 {opSeq}번 공정이 없습니다.");
        var child = await items.FindAsync(childCode.Trim().ToUpperInvariant())
                    ?? throw new DomainException($"없는 품목입니다: {childCode}");
        if (child.ItemType != ItemType.Raw) throw new DomainException($"원자재만 BOM 에 넣을 수 있습니다: {child.ItemCode}");
        CheckQtyPer(qtyPer);

        var bom = await boms.ListAsync(parent.ItemCode);
        if (bom.Any(x => x.OpSeq == opSeq && x.ChildCode == child.ItemCode))
            throw new DomainException($"이미 등록한 BOM 입니다: {parent.ItemCode} {opSeq}번 공정 {child.ItemCode}");

        var line = new BomLine { ParentCode = parent.ItemCode, OpSeq = opSeq, ChildCode = child.ItemCode, QtyPer = qtyPer };
        await boms.AddAsync(line);
        await audit.WriteAsync(AuditAction.BomRegistered, parent.ItemCode, $"{opSeq} 공정, {child.ItemCode} × {qtyPer}");
        await unitOfWork.SaveChangesAsync();
        return line;
    }

    /// <summary>1개당 수량을 바꾼다. 이미 투입한 기록은 그대로 두고, 아직 투입하지 않은 공정부터 적용된다. (EP19)</summary>
    public async Task<BomLine> ChangeBomLineAsync(string parentCode, int opSeq, string childCode, int seenQtyPer, int qtyPer)
    {
        CheckQtyPer(qtyPer);
        var line = await FindSeenLineAsync(parentCode, opSeq, childCode, seenQtyPer);
        if (qtyPer == line.QtyPer) return line;
        line.QtyPer = qtyPer;
        await audit.WriteAsync(AuditAction.BomChanged, line.ParentCode, $"{opSeq} 공정, {line.ChildCode} × {seenQtyPer} → {qtyPer}");
        await unitOfWork.SaveChangesAsync();
        return line;
    }

    public async Task<BomLine> RemoveBomLineAsync(string parentCode, int opSeq, string childCode, int seenQtyPer)
    {
        var line = await FindSeenLineAsync(parentCode, opSeq, childCode, seenQtyPer);
        boms.Remove(line);
        await audit.WriteAsync(AuditAction.BomRemoved, line.ParentCode, $"{opSeq} 공정, {line.ChildCode} × {line.QtyPer}");
        await unitOfWork.SaveChangesAsync();
        return line;
    }

    /// <summary>제품 qty 개를 만들 때 필요한 원자재와 부족한 수량. BOM 이 없으면 빈 목록. (EP19)</summary>
    public async Task<IReadOnlyList<MaterialForecast>> ForecastAsync(string itemCode, int qty)
    {
        if (qty is < 1 or > WorkOrderService.MaxQty) throw new DomainException($"수량은 1~{WorkOrderService.MaxQty} 사이로 입력하세요.");
        var bom = await GetBomAsync(itemCode);
        if (bom.Count == 0) return [];

        var waiting = await lots.ListUnfinishedAsync();
        var used = new Dictionary<string, IReadOnlyList<BomLine>>();
        foreach (var code in waiting.Select(x => x.ItemCode).Distinct()) used[code] = await boms.ListAsync(code);
        var names = (await items.ListAsync()).ToDictionary(x => x.ItemCode, x => x.ItemName);
        return MaterialPlanner.Forecast(bom, qty, names, await materials.GetStockAsync(), MaterialPlanner.Reserve(waiting, used));
    }

    private async Task<BomLine> FindSeenLineAsync(string parentCode, int opSeq, string childCode, int seenQtyPer)
    {
        var (parent, child) = (parentCode.Trim().ToUpperInvariant(), childCode.Trim().ToUpperInvariant());
        var line = await boms.FindAsync(parent, opSeq, child);
        return line?.QtyPer == seenQtyPer ? line
            : throw new DomainException("다른 단말에서 먼저 BOM 을 바꿨습니다. 최신 내용을 확인하세요.");
    }

    private static void CheckQtyPer(int qtyPer)
    {
        if (qtyPer is < 1 or > 1000) throw new DomainException("제품 1개당 수량은 1~1000 사이로 입력하세요.");
    }

    public Task<IReadOnlyList<MaterialLot>> GetMaterialLotsAsync(string? itemCode) =>
        materials.ListAsync(string.IsNullOrWhiteSpace(itemCode) ? null : itemCode.Trim().ToUpperInvariant());

    /// <summary>원자재 입고 — 새 원자재 Lot 번호를 붙인다.</summary>
    public async Task<MaterialLot> ReceiveAsync(string itemCode, int qty, string? supplierLot, DateOnly? receivedOn = null)
    {
        var item = await items.FindAsync(itemCode.Trim().ToUpperInvariant())
                   ?? throw new DomainException($"없는 품목입니다: {itemCode}");
        if (item.ItemType != ItemType.Raw) throw new DomainException($"원자재만 입고할 수 있습니다: {item.ItemCode}");
        if (qty is < 1 or > 1_000_000) throw new DomainException("입고 수량은 1~1,000,000 사이로 입력하세요.");
        var supplier = string.IsNullOrWhiteSpace(supplierLot) ? null : supplierLot.Trim();
        if (supplier?.Length > 50) throw new DomainException("공급사 Lot 번호는 50자 이하로 입력하세요.");

        var now = clock.GetLocalNow().DateTime;
        var lot = MaterialLot.Receive(
            $"M{now:yyMMdd}-{await materials.NextSequenceAsync(now):D4}", item.ItemCode, qty, supplier, now, receivedOn);
        await materials.AddAsync(lot);
        await audit.WriteAsync(AuditAction.MaterialReceived, lot.MaterialLotId,
            $"{item.ItemCode} × {qty}, 입고일 {lot.ReceivedOn:yyyy-MM-dd}, 공급사 Lot {supplier ?? "-"}");
        await unitOfWork.SaveChangesAsync();
        return lot;
    }

    /// <summary>정방향 추적 — 이 원자재 Lot 이 어느 제품 Lot 에 들어갔나.</summary>
    public async Task<(MaterialLot Lot, IReadOnlyList<MaterialUsage> Usages)> TraceAsync(string materialLotId)
    {
        var id = materialLotId.Trim().ToUpperInvariant();
        var lot = await materials.FindAsync(id) ?? throw new DomainException($"등록되지 않은 원자재 Lot 입니다: {id}");
        var usages = (await lots.ListByMaterialAsync(id))
            .SelectMany(p => p.Materials.Where(m => m.MaterialLotId == id).Select(m =>
            {
                var step = p.Histories.First(h => h.OpSeq == m.OpSeq);
                return new MaterialUsage(p.LotId, p.OrderNo, p.ItemCode, m.OpSeq, m.Qty, step.TrackInDt, step.TrackInUser);
            }))
            .OrderBy(x => x.UsedAt)
            .ToList();
        return (lot, usages);
    }
}
