using MiniMes.Core.Common;
using MiniMes.Core.Quality;
using MiniMes.Core.Lots;
using MiniMes.Core.Routes;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Core.Tests;

public class WorkOrderTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 9, 0, 0);

    private static WorkOrder NewOrder() => new() { OrderNo = "WO-0001", ItemCode = "FG-100", GoalQty = 100 };

    [Fact]
    public void 정상_흐름은_생성_확정_진행_완료_마감()
    {
        var wo = NewOrder();
        wo.Release();
        wo.Start(Now);
        wo.ReportResult(good: 95, defect: 5);
        wo.Complete(Now.AddHours(8));
        wo.Close();

        Assert.Equal(WorkOrderState.Closed, wo.State);
        Assert.Equal(0.95, wo.AchievementRate, 3);
    }

    [Fact]
    public void 확정_전에는_시작할_수_없다()
    {
        var wo = NewOrder();
        Assert.Throws<DomainException>(() => wo.Start(Now));
    }

    [Fact]
    public void 진행_중이_아니면_실적을_보고할_수_없다()
    {
        var wo = NewOrder();
        wo.Release();
        Assert.Throws<DomainException>(() => wo.ReportResult(10, 0));
    }
}

public class LotTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 9, 0, 0);

    private static readonly RouteStep[] Route =
    [
        new() { RouteCode = "R-FG100", OpSeq = 10, OpCode = "SMT", OpName = "SMT 실장" },
        new() { RouteCode = "R-FG100", OpSeq = 20, OpCode = "ASSY", OpName = "조립" },
        new() { RouteCode = "R-FG100", OpSeq = 30, OpCode = "INSP", OpName = "최종 검사", IsInspection = true },
    ];

    private static Lot NewLot() => new()
    {
        LotId = LotIdGenerator.Create(Now, "a", 1), OrderNo = "WO-0001", ItemCode = "FG-100", Qty = 50,
    };

    [Fact]
    public void Lot_번호는_규칙대로_만들어진다()
    {
        Assert.Equal("L261128-A-0001", LotIdGenerator.Create(Now, "a", 1));
    }

    [Fact]
    public void 전_공정을_통과하면_이력이_쌓이고_양품만_남는다()
    {
        var lot = NewLot();
        RouteStep? step = Route.NextOf(0);
        while (step != null)
        {
            lot.TrackIn(step.OpSeq, step.OpCode, "EQ-01", "worker", Now);
            var defect = step.OpCode == "ASSY" ? 2 : 0;
            var isLast = Route.NextOf(step.OpSeq) == null;
            lot.TrackOut(defect == 0 ? [] : [new("SOLDER", defect)], "worker", Now.AddMinutes(30), isLast);
            step = Route.NextOf(step.OpSeq);
        }

        Assert.Equal(LotStatus.Finished, lot.Status);
        Assert.Equal(3, lot.Histories.Count);
        Assert.Equal(48, lot.Qty);
    }

    [Fact]
    public void 진행_중인_Lot은_다시_투입할_수_없다()
    {
        var lot = NewLot();
        lot.TrackIn(10, "SMT", null, "worker", Now);
        Assert.Throws<DomainException>(() => lot.TrackIn(20, "ASSY", null, "worker", Now));
    }

    [Fact]
    public void 불량_합계가_Lot_수량보다_많으면_완료할_수_없다()
    {
        var lot = NewLot();
        lot.TrackIn(10, "SMT", null, "worker", Now);
        Assert.Throws<DomainException>(() => lot.TrackOut([new("SOLDER", 30), new("FUNC", 21)], "worker", Now, isLastStep: false));
    }
}
