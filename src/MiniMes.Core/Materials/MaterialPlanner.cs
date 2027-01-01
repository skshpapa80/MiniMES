using MiniMes.Core.Lots;

namespace MiniMes.Core.Materials;

/// <summary>원자재 하나의 예상 수량. Stock = 남은 재고, Reserved = 먼저 만든 Lot 이 앞으로 쓸 수량.</summary>
public record MaterialForecast(string ItemCode, string ItemName, IReadOnlyList<int> OpSeqs, long Need, long Stock, long Reserved)
{
    public long Available => Math.Max(0, Stock - Reserved);
    public long Short => Math.Max(0, Need - Available);
}

/// <summary>원자재가 모자랄지 미리 계산한다. 막지는 않는다 — 막는 것은 투입할 때 MaterialAllocator 가 한다. (EP19)</summary>
public static class MaterialPlanner
{
    /// <summary>끝나지 않은 Lot 이 남은 공정에서 쓸 원자재. 이미 투입한 공정은 재고에서 빠졌으므로 세지 않는다.</summary>
    public static IReadOnlyDictionary<string, long> Reserve(
        IEnumerable<Lot> lots, IReadOnlyDictionary<string, IReadOnlyList<BomLine>> boms) =>
        lots.Where(lot => lot.Status != LotStatus.Finished)
            .SelectMany(lot => boms[lot.ItemCode]
                .Where(line => line.OpSeq > lot.CurrentOpSeq)
                .Select(line => (line.ChildCode, Qty: (long)line.QtyPer * lot.Qty)))
            .GroupBy(x => x.ChildCode)
            .ToDictionary(x => x.Key, x => x.Sum(y => y.Qty));

    /// <summary>제품 qty 개에 필요한 원자재. 여러 공정에 들어가는 원자재는 합쳐서 재고와 비교한다.</summary>
    public static IReadOnlyList<MaterialForecast> Forecast(IReadOnlyList<BomLine> bom, int qty,
        IReadOnlyDictionary<string, string> names, IReadOnlyDictionary<string, long> stock,
        IReadOnlyDictionary<string, long> reserved) =>
        bom.GroupBy(x => x.ChildCode)
            .Select(x => new MaterialForecast(x.Key, names.GetValueOrDefault(x.Key, x.Key),
                x.Select(line => line.OpSeq).Order().ToList(),
                x.Sum(line => (long)line.QtyPer * qty),
                stock.GetValueOrDefault(x.Key), reserved.GetValueOrDefault(x.Key)))
            .OrderBy(x => x.OpSeqs[0]).ThenBy(x => x.ItemCode)
            .ToList();
}
