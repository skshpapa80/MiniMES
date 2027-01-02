using MiniMes.Core.Calendar;
using MiniMes.Core.Equipments;
using MiniMes.Core.Lots;
using MiniMes.Core.Services;

namespace MiniMes.Core.Tests;

public class BoardTests
{
    private static readonly DateOnly Day = new(2026, 12, 22);
    private static readonly Dictionary<string, string> Names = new() { ["FG"] = "센서 모듈" };

    private static DateTime At(int hour, int minute = 0) => Day.ToDateTime(new TimeOnly(hour, minute));

    private static Lot Run(string eq, DateTime from, DateTime? to, string id = "L1")
    {
        var lot = new Lot { LotId = id, OrderNo = "WO", ItemCode = "FG", Qty = 50 };
        lot.TrackIn(10, "SMT", eq, "lee", from);
        if (to != null) lot.TrackOut([], "lee", to.Value, isLastStep: false);
        return lot;
    }

    private static EquipmentStatus Status(DateTime now, string? stopEquipment, params Lot[] lots) => BoardService.StatusOf(lots,
        new WorkCalendar([new WorkPattern { Day = Day.DayOfWeek, IsWorking = true, Start = new(9, 0), End = new(18, 0) }],
            [new WorkBreak { Name = "점심", Start = new(12, 0), End = new(13, 0) }], [],
            [new PlannedStop { From = At(14), To = At(15), Equipment = stopEquipment, Reason = "점검" }]), Names, now).First();

    [Theory]
    [InlineData(11, "E", EquipmentState.Idle)]
    [InlineData(12, "E", EquipmentState.Off)]       // 점심
    [InlineData(14, "E", EquipmentState.Stopped)]
    [InlineData(14, null, EquipmentState.Stopped)]  // 공장 전체 정지
    [InlineData(14, "F", EquipmentState.Idle)]      // 다른 설비의 정지
    [InlineData(15, "E", EquipmentState.Idle)]      // 정지가 끝난 시각부터는 근무
    [InlineData(20, "E", EquipmentState.Off)]       // 퇴근 뒤
    public void 쉬는_설비는_이유에_따라_구분한다(int hour, string? stop, EquipmentState expected) =>
        Assert.Equal(expected, Status(At(hour), stop, Run("E", At(9), At(10))).State);

    [Fact]
    public void 돌고_있으면_점심이나_정지_중에도_가동이다()
    {
        var s = Status(At(14, 30), "E", Run("E", At(9), At(10)), Run("E", At(11), null, "L2"));
        Assert.Equal((EquipmentState.Running, "L2", 50, At(11)), (s.State, s.LotId, s.Qty, s.Since));
        Assert.Equal("센서 모듈", s.Detail);
    }

    [Fact]
    public void 고장은_가동보다_먼저_보여_주고_등록한_설비는_쓴_적이_없어도_나온다()
    {
        var machine = new Equipment { Code = "E", Name = "설비" };
        machine.ReportFault("노즐 막힘", At(11, 5));
        var unused = new Equipment { Code = "A", Name = "새 설비" };
        var all = BoardService.StatusOf([Run("E", At(11), null)], new WorkCalendar([], [], [], []), Names, At(11, 30), [machine, unused]);
        Assert.Equal(["E", "A"], all.Select(x => x.Code));
        Assert.Equal((EquipmentState.Down, "노즐 막힘", "L1", At(11, 5)), (all[0].State, all[0].Detail, all[0].LotId, all[0].Since));

        machine.ClearFault();
        Assert.Equal(EquipmentState.Running,
            BoardService.StatusOf([Run("E", At(11), null)], new WorkCalendar([], [], [], []), Names, At(11, 30), [machine])[0].State);
    }

    [Fact]
    public void 등록한_설비는_지금_라인에_등록하지_않은_설비는_마지막으로_일한_라인에_나온다()
    {
        var lot = new Lot { LotId = "L261222-A-0001", OrderNo = "WO", ItemCode = "FG", Qty = 50 };
        lot.TrackIn(10, "SMT", "E", "lee", At(9), line: "A");
        lot.TrackOut([], "lee", At(10), isLastStep: false);
        lot.TrackIn(20, "ASSY", "OLD", "lee", At(10), line: "A");
        var keyed = new Equipment { Code = "K", Name = "연결 설비", LineCode = "C" };
        keyed.ChangeKey("hash");
        var all = BoardService.StatusOf([lot], new WorkCalendar([], [], [], []), Names, At(11),
            [new Equipment { Code = "E", Name = "옮긴 설비", LineCode = "B" }, keyed]);
        Assert.Equal([("E", "B", null), ("OLD", "A", null), ("K", "C", false)], all.Select(x => (x.Code, x.LineCode!, x.Online)));
    }

    [Theory]
    [InlineData("L261222-A-0001", "A")]
    [InlineData("L261222-B12-0001", "B12")]
    [InlineData("L1", null)]
    public void Lot_번호에서_라인을_읽는다(string lotId, string? line) => Assert.Equal(line, LotIdGenerator.LineOf(lotId));

    [Fact]
    public void 대기는_마지막_완료_시각을_보여_준다() =>
        Assert.Equal(At(10, 30), Status(At(11), null, Run("E", At(9), At(10)), Run("E", At(10), At(10, 30), "L2")).Since);
}
