using MiniMes.Core.Common;
using MiniMes.Core.Lots;
using MiniMes.Core.Quality;

namespace MiniMes.Core.Tests;

public class QualityTests
{
    private static readonly DateTime Now = new(2026, 12, 22, 9, 0, 0);

    private static Lot RunningLot()
    {
        var lot = new Lot { LotId = "L1", OrderNo = "WO-1", ItemCode = "FG-100", Qty = 50 };
        lot.TrackIn(30, "INSP", null, "kim", Now);
        return lot;
    }

    [Fact]
    public void 불량_수량은_코드별_수량의_합이고_양품만_남는다()
    {
        var lot = RunningLot();
        lot.TrackOut([new("SOLDER", 3), new("FUNC", 2)], "kim", Now, isLastStep: true);

        Assert.Equal(45, lot.Qty);
        Assert.Equal((45, 5), (lot.Histories[0].GoodQty, lot.Histories[0].DefectQty));
        Assert.Equal([("SOLDER", 30, 3), ("FUNC", 30, 2)], lot.Defects.Select(x => (x.DefectCode, x.OpSeq, x.Qty)));
    }

    [Fact]
    public void 불량이_없으면_빈_목록으로_완료한다()
    {
        var lot = RunningLot();
        lot.TrackOut([], "kim", Now, isLastStep: true);
        Assert.Equal((50, 0), (lot.Qty, lot.Histories[0].DefectQty));
        Assert.Empty(lot.Defects);
    }

    [Theory]
    [InlineData("SOLDER", 0, "1 이상")]
    [InlineData("SOLDER", -2, "1 이상")]
    [InlineData("SOLDER", 51, "Lot 수량")]
    public void 잘못된_불량_수량은_거부하고_아무것도_바꾸지_않는다(string code, int qty, string message)
    {
        var lot = RunningLot();
        Assert.Contains(message, Assert.Throws<DomainException>(() => lot.TrackOut([new(code, qty)], "kim", Now, true)).Message);
        Assert.Contains("두 번", Assert.Throws<DomainException>(() =>
            lot.TrackOut([new("SOLDER", 1), new("SOLDER", 1)], "kim", Now, true)).Message);
        Assert.Equal((LotStatus.Running, 50), (lot.Status, lot.Qty));
        Assert.Empty(lot.Defects);
        Assert.Null(lot.Histories[0].TrackOutDt);
    }
}
