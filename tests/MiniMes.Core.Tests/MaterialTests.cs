using MiniMes.Core.Common;
using MiniMes.Core.Lots;
using MiniMes.Core.Materials;

namespace MiniMes.Core.Tests;

public class MaterialTests
{
    private static readonly DateTime Now = new(2026, 12, 21, 9, 0, 0);

    private static readonly BomLine[] Bom =
    [
        new() { ParentCode = "FG-100", OpSeq = 10, ChildCode = "RM-PCB", QtyPer = 1 },
        new() { ParentCode = "FG-100", OpSeq = 10, ChildCode = "RM-CHIP", QtyPer = 2 },
    ];

    private static MaterialLot Received(string id, string item, int qty) => MaterialLot.Receive(id, item, qty, null, Now);

    [Fact]
    public void 필요한_수량을_스캔한_순서대로_나눠_쓴다()
    {
        var pcb = Received("M1", "RM-PCB", 100);
        var chip1 = Received("M2", "RM-CHIP", 30);
        var chip2 = Received("M3", "RM-CHIP", 500);

        // Lot 50개 → PCB 50, 칩 100 (첫 Lot 30 다 쓰고 둘째 Lot 에서 70)
        var uses = MaterialAllocator.Allocate(Bom, 50, [chip1, pcb, chip2]);

        Assert.Equal([("M1", 50), ("M2", 30), ("M3", 70)], uses.Select(x => (x.Lot.MaterialLotId, x.Qty)));
    }

    [Fact]
    public void 모자라거나_BOM에_없거나_쓰지_않는_Lot은_거부한다()
    {
        var pcb = Received("M1", "RM-PCB", 100);
        var chip = Received("M2", "RM-CHIP", 99);

        Assert.Contains("RM-CHIP 1개 더", Assert.Throws<DomainException>(() => MaterialAllocator.Allocate(Bom, 50, [pcb, chip])).Message);
        Assert.Contains("RM-CHIP", Assert.Throws<DomainException>(() => MaterialAllocator.Allocate(Bom, 50, [pcb])).Message);
        Assert.Contains("BOM 에 없는", Assert.Throws<DomainException>(() =>
            MaterialAllocator.Allocate(Bom, 1, [pcb, Received("M3", "RM-CHIP", 9), Received("M4", "RM-CASE", 9)])).Message);
        Assert.Contains("필요 없는", Assert.Throws<DomainException>(() =>
            MaterialAllocator.Allocate(Bom, 1, [pcb, Received("M3", "RM-CHIP", 9), Received("M5", "RM-CHIP", 9)])).Message);
        Assert.Contains("두 번", Assert.Throws<DomainException>(() => MaterialAllocator.Allocate(Bom, 1, [pcb, pcb])).Message);
    }

    [Fact]
    public void BOM이_없는_공정은_원자재가_필요_없다()
    {
        Assert.Empty(MaterialAllocator.Allocate([], 50, []));
        Assert.Throws<DomainException>(() => MaterialAllocator.Allocate([], 50, [Received("M1", "RM-PCB", 9)]));
    }

    [Fact]
    public void 투입하면_잔량이_줄고_제품_Lot에_원자재_Lot이_남는다()
    {
        var pcb = Received("M1", "RM-PCB", 100);
        var lot = new Lot { LotId = "L1", OrderNo = "WO-1", ItemCode = "FG-100", Qty = 40 };

        lot.TrackIn(10, "SMT", null, "kim", Now, [new MaterialUse(pcb, 40)]);

        Assert.Equal(60, pcb.RemainingQty);
        var used = Assert.Single(lot.Materials);
        Assert.Equal(("L1", 10, "M1", "RM-PCB", 40), (used.LotId, used.OpSeq, used.MaterialLotId, used.ItemCode, used.Qty));
        Assert.Throws<DomainException>(() => pcb.Consume(61));
        Assert.Equal(60, pcb.RemainingQty);
    }
}
