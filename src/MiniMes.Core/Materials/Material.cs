using MiniMes.Core.Common;

namespace MiniMes.Core.Materials;

/// <summary>
/// BOM (TB_BOM) — 제품 1개를 만들 때 어느 공정에서 어떤 원자재가 몇 개 들어가는지.
/// PK: ParentCode + OpSeq + ChildCode
/// </summary>
public class BomLine
{
    public required string ParentCode { get; init; }   // 만드는 품목 (완제품)
    public required int OpSeq { get; init; }           // 원자재를 넣는 공정
    public required string ChildCode { get; init; }    // 들어가는 원자재
    public required int QtyPer { get; set; }           // 제품 1개당 수량
}

/// <summary>원자재 Lot (TB_MATERIAL_LOT) — 한 번에 입고된 원자재 묶음</summary>
public class MaterialLot
{
    public required string MaterialLotId { get; init; }   // PK: M261221-0001
    public required string ItemCode { get; init; }
    public string? SupplierLot { get; init; }             // 공급사가 붙인 Lot 번호
    public required int ReceivedQty { get; init; }
    public required DateOnly ReceivedOn { get; init; }    // 입고일: 실제로 받은 날 (EP20)
    public required DateTime ReceivedAt { get; init; }    // 등록 시각: 화면에서 입력한 때
    public int RemainingQty { get; private set; }

    /// <summary>receivedOn 을 비우면 오늘. 지난 날짜는 되고, 아직 오지 않은 날짜는 안 된다.</summary>
    public static MaterialLot Receive(string id, string itemCode, int qty, string? supplierLot, DateTime now, DateOnly? receivedOn = null)
    {
        var today = DateOnly.FromDateTime(now);
        var date = receivedOn ?? today;
        if (date > today) throw new DomainException($"입고일은 오늘({today:yyyy-MM-dd})보다 늦을 수 없습니다: {date:yyyy-MM-dd}");
        if (date.Year < 2000) throw new DomainException($"입고일의 연도를 확인하세요: {date:yyyy-MM-dd}");   // 26 을 치면 0026년이 된다
        return new()
        {
            MaterialLotId = id, ItemCode = itemCode, ReceivedQty = qty, SupplierLot = supplierLot,
            ReceivedOn = date, ReceivedAt = now, RemainingQty = qty,
        };
    }

    /// <summary>공정에 투입한 만큼 잔량을 줄인다.</summary>
    public void Consume(int qty)
    {
        if (qty <= 0) throw new DomainException("사용 수량은 1 이상이어야 합니다.");
        if (qty > RemainingQty)
            throw new DomainException($"원자재 Lot {MaterialLotId} 의 잔량이 부족합니다. (잔량 {RemainingQty}, 필요 {qty})");
        RemainingQty -= qty;
    }
}

/// <summary>제품 Lot 에 들어간 원자재 Lot (TB_LOT_MATERIAL) — 추적을 잇는 한 줄</summary>
public class LotMaterial
{
    public long Id { get; init; }
    public required string LotId { get; init; }          // 제품 Lot
    public required int OpSeq { get; init; }             // 투입한 공정
    public required string MaterialLotId { get; init; }  // 원자재 Lot
    public required string ItemCode { get; init; }       // 원자재 품목
    public required int Qty { get; init; }
}

/// <summary>이번 공정에 필요한 원자재</summary>
public record MaterialNeed(string ItemCode, long Qty);

/// <summary>원자재 Lot 하나에서 쓸 수량</summary>
public record MaterialUse(MaterialLot Lot, int Qty);

public static class MaterialAllocator
{
    /// <summary>
    /// 스캔한 원자재 Lot 에서 BOM 이 요구하는 수량을 스캔한 순서대로 나눠 쓴다.
    /// 모자라거나, BOM 에 없거나, 쓰지 않는 Lot 을 스캔했으면 거부한다.
    /// </summary>
    public static IReadOnlyList<MaterialUse> Allocate(
        IReadOnlyList<BomLine> bom, int lotQty, IReadOnlyList<MaterialLot> scanned)
    {
        if (scanned.Select(x => x.MaterialLotId).Distinct().Count() != scanned.Count)
            throw new DomainException("같은 원자재 Lot 을 두 번 스캔했습니다.");
        var stray = scanned.FirstOrDefault(x => bom.All(b => b.ChildCode != x.ItemCode));
        if (stray != null)
            throw new DomainException($"이 공정의 BOM 에 없는 원자재입니다: {stray.MaterialLotId} ({stray.ItemCode})");

        var uses = new List<MaterialUse>();
        foreach (var line in bom)
        {
            var need = (long)line.QtyPer * lotQty;   // 큰 Lot 에서 int 범위를 넘을 수 있다
            foreach (var m in scanned.Where(x => x.ItemCode == line.ChildCode))
            {
                if (need == 0) break;
                var take = (int)Math.Min(need, m.RemainingQty);
                if (take == 0) continue;
                uses.Add(new MaterialUse(m, take));
                need -= take;
            }
            if (need > 0)
                throw new DomainException($"원자재가 부족합니다: {line.ChildCode} {need}개 더 필요합니다.");
        }

        var unused = scanned.FirstOrDefault(x => uses.All(u => u.Lot != x));
        if (unused != null) throw new DomainException($"필요 없는 원자재 Lot 입니다: {unused.MaterialLotId}");
        return uses;
    }
}
