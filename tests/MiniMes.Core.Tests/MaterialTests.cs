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

    // ------------------------------------------------------------ 입고일 (EP20)

    [Fact]
    public void 입고일은_비우면_오늘이고_지난_날짜는_되지만_내일은_안_된다()
    {
        MaterialLot On(DateOnly? date) => MaterialLot.Receive("M1", "RM-PCB", 1, null, Now, date);
        var today = new DateOnly(2026, 12, 21);

        Assert.Equal(today, On(null).ReceivedOn);
        Assert.Equal(today, On(today).ReceivedOn);
        var late = On(today.AddDays(-3));
        Assert.Equal((today.AddDays(-3), Now), (late.ReceivedOn, late.ReceivedAt));   // 등록 시각은 따로 남는다
        Assert.Contains("늦을 수 없습니다", Assert.Throws<DomainException>(() => On(today.AddDays(1))).Message);
        Assert.Contains("연도", Assert.Throws<DomainException>(() => On(new DateOnly(26, 12, 21))).Message);
    }

    // ------------------------------------------------------------ 예상 수량 (EP19)

    private static readonly Dictionary<string, string> Names = new() { ["RM-PCB"] = "PCB 기판", ["RM-CHIP"] = "센서 칩" };

    private static Lot NewLot(string id, int qty) => new() { LotId = id, OrderNo = "WO-1", ItemCode = "FG-100", Qty = qty };

    private static IReadOnlyDictionary<string, long> Reserve(IReadOnlyList<BomLine> bom, params Lot[] lots) =>
        MaterialPlanner.Reserve(lots, new Dictionary<string, IReadOnlyList<BomLine>> { ["FG-100"] = bom });

    [Fact]
    public void 먼저_만든_Lot이_쓸_수량을_빼고_부족을_계산한다()
    {
        // 재고 PCB 500. 먼저 만든 Lot 이 200 을 쓸 예정이면 300 만 쓸 수 있다
        var reserved = Reserve(Bom, NewLot("L1", 200));
        var stock = new Dictionary<string, long> { ["RM-PCB"] = 500 };

        var rows = MaterialPlanner.Forecast(Bom, 400, Names, stock, reserved).ToDictionary(x => x.ItemCode);

        var pcb = rows["RM-PCB"];
        Assert.Equal((400L, 500L, 200L, 300L, 100L), (pcb.Need, pcb.Stock, pcb.Reserved, pcb.Available, pcb.Short));
        var chip = rows["RM-CHIP"];   // 입고한 적이 없다
        Assert.Equal((800L, 0L, 0L, 800L), (chip.Need, chip.Stock, chip.Available, chip.Short));
        Assert.Equal("센서 칩", chip.ItemName);
    }

    [Fact]
    public void 이미_투입한_공정과_끝난_Lot은_예약하지_않는다()
    {
        BomLine[] bom = [.. Bom, new() { ParentCode = "FG-100", OpSeq = 20, ChildCode = "RM-CASE", QtyPer = 1 }];
        var running = NewLot("L1", 100);
        running.TrackIn(10, "SMT", null, "kim", Now);
        Assert.Equal(new Dictionary<string, long> { ["RM-CASE"] = 100 }, Reserve(bom, running));   // 10 공정은 재고에서 이미 빠졌다

        running.TrackOut([new("SOLDER", 5)], "kim", Now, isLastStep: false);
        Assert.Equal(95, Reserve(bom, running)["RM-CASE"]);   // 불량을 뺀 수량만 다음 공정에 간다

        running.TrackIn(20, "ASSY", null, "kim", Now);
        running.TrackOut([], "kim", Now, isLastStep: true);
        Assert.Empty(Reserve(bom, running));
    }

    [Fact]
    public void 모두_불량이라_끝난_Lot도_예약하지_않는다()
    {
        BomLine[] bom = [new() { ParentCode = "FG-100", OpSeq = 20, ChildCode = "RM-CASE", QtyPer = 1 }];
        var lot = NewLot("L1", 10);
        lot.TrackIn(10, "SMT", null, "kim", Now);
        lot.TrackOut([new("SOLDER", 10)], "kim", Now, isLastStep: false);
        Assert.Empty(Reserve(bom, lot));
    }

    [Fact]
    public void 같은_원자재가_여러_공정에_들어가면_합쳐서_비교한다()
    {
        BomLine[] bom =
        [
            new() { ParentCode = "FG-100", OpSeq = 20, ChildCode = "RM-SCREW", QtyPer = 2 },
            new() { ParentCode = "FG-100", OpSeq = 10, ChildCode = "RM-SCREW", QtyPer = 1 },
        ];
        var row = Assert.Single(MaterialPlanner.Forecast(bom, 100, Names,
            new Dictionary<string, long> { ["RM-SCREW"] = 250 }, new Dictionary<string, long>()));
        Assert.Equal([10, 20], row.OpSeqs);
        Assert.Equal((300L, 50L), (row.Need, row.Short));   // 공정마다 따로 보면 둘 다 충분해 보인다
    }

    [Fact]
    public void 아주_큰_수량도_넘치지_않는다()
    {
        BomLine[] bom = [new() { ParentCode = "FG-100", OpSeq = 10, ChildCode = "RM-PCB", QtyPer = 1000 }];
        Assert.Equal(9_999_999_000, MaterialPlanner.Forecast(bom, 9_999_999, Names,
            new Dictionary<string, long>(), new Dictionary<string, long>()).Single().Need);
        Assert.Contains("부족", Assert.Throws<DomainException>(() =>
            MaterialAllocator.Allocate(bom, 3_000_000, [Received("M1", "RM-PCB", 1)])).Message);
    }
}
