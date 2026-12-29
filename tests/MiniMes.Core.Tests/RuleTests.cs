using MiniMes.Core.Common;
using MiniMes.Core.Lots;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Core.Tests;

public class RuleTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 9, 0, 0);

    [Theory]
    //                                  확정   시작   실적   완료   마감
    [InlineData(WorkOrderState.Created, true, false, false, false, false)]
    [InlineData(WorkOrderState.Released, false, true, false, false, false)]
    [InlineData(WorkOrderState.InProgress, false, false, true, true, false)]
    [InlineData(WorkOrderState.Completed, false, false, false, false, true)]
    [InlineData(WorkOrderState.Closed, false, false, false, false, false)]
    public void 상태마다_할_수_있는_일(WorkOrderState state, params bool[] expected)
    {
        (Func<WorkOrder, bool> Can, Action<WorkOrder> Do)[] actions =
        [
            (x => x.CanRelease, x => x.Release()),
            (x => x.CanStart, x => x.Start(Now)),
            (x => x.CanReport, x => x.ReportResult(1, 0)),
            (x => x.CanComplete, x => x.Complete(Now)),
            (x => x.CanClose, x => x.Close()),
        ];
        for (var i = 0; i < actions.Length; i++)
        {
            var order = OrderIn(state);
            Assert.Equal(expected[i], actions[i].Can(order));      // 버튼
            var error = Record.Exception(() => actions[i].Do(order));  // 규칙
            if (expected[i]) Assert.Null(error);
            else Assert.IsType<DomainException>(error);
        }
    }

    // State 를 직접 넣을 수 없으므로 정해진 길을 따라간다.
    private static WorkOrder OrderIn(WorkOrderState state)
    {
        var order = new WorkOrder { OrderNo = "WO-0001", ItemCode = "FG-100", GoalQty = 100 };
        if (state >= WorkOrderState.Released) order.Release();
        if (state >= WorkOrderState.InProgress) order.Start(Now);
        if (state >= WorkOrderState.Completed) order.Complete(Now);
        if (state >= WorkOrderState.Closed) order.Close();
        return order;
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    public void 음수_실적은_거부하고_수량을_바꾸지_않는다(int good, int defect)
    {
        var order = OrderIn(WorkOrderState.InProgress);
        Assert.Throws<DomainException>(() => order.ReportResult(good, defect));
        Assert.Equal((0, 0), (order.GoodQty, order.DefectQty));
    }

    [Theory]
    [InlineData(10)]   // 같은 공정
    [InlineData(5)]    // 앞 공정
    public void 지난_공정에는_투입할_수_없다(int opSeq)
    {
        var lot = NewLot();
        lot.TrackIn(10, "SMT", null, "worker", Now);
        lot.TrackOut([], "worker", Now, isLastStep: false);
        Assert.Throws<DomainException>(() => lot.TrackIn(opSeq, "SMT", null, "worker", Now));
    }

    [Fact]
    public void 전량_불량이면_남은_공정이_있어도_끝난다()
    {
        var lot = NewLot();
        lot.TrackIn(10, "SMT", null, "worker", Now);
        lot.TrackOut([new("SOLDER", 50)], "worker", Now, isLastStep: false);
        Assert.Equal(LotStatus.Finished, lot.Status);
    }

    private static Lot NewLot() =>
        new() { LotId = "L261128-A-0001", OrderNo = "WO-0001", ItemCode = "FG-100", Qty = 50 };
}
