using MiniMes.Core.Calendar;
using MiniMes.Core.Dashboard;

namespace MiniMes.Core.Tests;

public class CalendarTests
{
    private static readonly DateOnly Tue = new(2026, 12, 22), Fri = new(2026, 12, 25), Sat = new(2026, 12, 26);

    private static WorkCalendar Calendar(SpecialDay[]? days = null, params PlannedStop[] stops) => new(
        Enum.GetValues<DayOfWeek>().Select(d => new WorkPattern
        {
            Day = d, IsWorking = d is not (DayOfWeek.Saturday or DayOfWeek.Sunday), Start = new(9, 0), End = new(18, 0),
        }).ToList(),
        [new WorkBreak { Name = "점심", Start = new(12, 0), End = new(13, 0) }], days ?? [], stops);

    private static DateTime At(int hour, int minute = 0, DateOnly? date = null) => (date ?? Tue).ToDateTime(new TimeOnly(hour, minute));

    private static PlannedStop Stop(DateTime from, DateTime to, string? eq = null) =>
        new() { From = from, To = to, Equipment = eq, Reason = "점검" };

    [Fact]
    public void 근무_시간에서_휴식을_빼면_앞과_뒤가_남는다()
    {
        Assert.Equal([new(At(9), At(12)), new(At(13), At(18))], Calendar().PlannedRanges(Tue));
        Assert.Equal(480, Calendar().PlanOf(Tue).PlannedMinutes);
        Assert.Empty(Calendar().PlannedRanges(Sat));
    }

    [Fact]
    public void 겹치는_휴식과_정지는_한_번만_뺀다()
    {
        var c = Calendar(null, Stop(At(11, 30), At(12, 30)), Stop(At(17), At(9, 0, Tue.AddDays(1))));
        Assert.Equal([new(At(9), At(11, 30)), new(At(13), At(17))], c.PlannedRanges(Tue));
        Assert.Equal(480, c.PlanOf(Tue.AddDays(1)).PlannedMinutes);   // 다음 날 9시에 끝난 정지
    }

    [Fact]
    public void 설비_정지는_그_설비만_뺀다()
    {
        var c = Calendar(null, Stop(At(14), At(15), "SMT-01"));
        Assert.Equal(3, c.PlannedRanges(Tue, "SMT-01").Count);
        Assert.Equal(2, c.PlannedRanges(Tue, "ASSY-01").Count);
        Assert.Equal(480, c.PlanOf(Tue).PlannedMinutes);
    }

    [Fact]
    public void 특별한_날은_요일_규칙보다_먼저다()
    {
        var c = Calendar([new SpecialDay { Date = Fri, Name = "성탄절" },
                          new SpecialDay { Date = Sat, Name = "토요 특근", Start = new(9, 0), End = new(13, 0) }]);
        Assert.False(c.PlanOf(Fri).IsWorking);
        Assert.Contains("성탄절", c.PlanOf(Fri).Summary);
        Assert.Equal(180, c.PlanOf(Sat).PlannedMinutes);   // 4시간 - 점심
    }

    // ---- 달력과 OEE

    private static OeeResult Oee(WorkCalendar c, DateTime from, DateTime to, params ProcessRun[] runs) =>
        OeeCalculator.Calculate(runs, runs.Select(x => x.Equipment).Distinct().ToDictionary(x => x, x =>
            (IReadOnlyList<TimeRange>)new[] { Tue.AddDays(-1), Tue, Fri }.SelectMany(d => c.PlannedRanges(d, x)).ToList()),
            from, to, At(23, 0, Sat));

    [Fact]
    public void 점심시간은_가동률과_성능에서_빠진다()
    {
        // 9~18시 내내 투입된 Lot: 표준 60초 × 480개 = 480분 분량
        var r = Oee(Calendar(), At(0), At(23), new ProcessRun("E", At(9), At(18), 480, 0, 60));
        Assert.Equal((1.0, 1.0), (r.Availability!.Value, r.Performance!.Value));
        Assert.Null(Oee(Calendar(), At(12), At(13), new ProcessRun("E", At(9), At(18), 480, 0, 60)).Oee);
    }

    [Fact]
    public void 쉬는_시간에_한_일로_가동률이_100퍼센트를_넘지_않는다()
    {
        var r = Oee(Calendar(), At(0), At(23), new ProcessRun("E", At(7), At(20), 480, 0, 60));
        Assert.Equal(1.0, r.Availability!.Value, 6);
    }

    [Fact]
    public void 계획_정지한_설비는_놀았다고_보지_않는다()
    {
        var c = Calendar(null, Stop(At(13), At(18), "E"));
        ProcessRun[] runs = [new("E", At(9), At(12), 100, 0, 60), new("F", At(9), At(10), 60, 0, 60)];
        Assert.Equal(240.0 / 660, Oee(c, At(0), At(23), runs).Availability!.Value, 6);   // E 180분 + F 480분
        Assert.Equal(240.0 / 960, Oee(Calendar(), At(0), At(23), runs).Availability!.Value, 6);
    }

    [Fact]
    public void 밤을_넘긴_작업은_근무한_시간의_비율로_나눈다()
    {
        // 전날 17시 ~ 오늘 10시: 근무 시간으로는 1시간 + 1시간
        var run = new ProcessRun("E", At(17, 0, Tue.AddDays(-1)), At(10), 120, 0, 60);
        var r = Oee(Calendar(), At(9), At(10), run);
        Assert.Equal((1.0, 1.0), (r.Availability!.Value, r.Performance!.Value));   // 60개 × 1분 / 60분
    }

    [Fact]
    public void 휴일에는_OEE가_없다()
    {
        var c = Calendar([new SpecialDay { Date = Fri, Name = "성탄절" }]);
        Assert.Null(Oee(c, At(0, 0, Fri), At(23, 0, Fri), new ProcessRun("E", At(9, 0, Fri), At(10, 0, Fri), 10, 0, 60)).Oee);
    }
}
