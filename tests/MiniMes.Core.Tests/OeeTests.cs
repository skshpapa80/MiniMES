using MiniMes.Core.Calendar;
using MiniMes.Core.Dashboard;

namespace MiniMes.Core.Tests;

public class OeeTests
{
    private static readonly DateTime T9 = new(2026, 11, 30, 9, 0, 0);
    private static readonly DateTime Evening = T9.AddHours(12);

    private static ProcessRun Run(int startMin, int? endMin, int good = 10, int defect = 0, double std = 60, string eq = "EQ1") =>
        new(eq, T9.AddMinutes(startMin), endMin == null ? null : T9.AddMinutes(endMin.Value), good, defect, std);

    private static OeeResult Hour(DateTime now, string[] equipments, params ProcessRun[] runs) =>
        OeeCalculator.Calculate(runs, Plan(equipments), T9, T9.AddHours(1), now);

    // 9~18시를 쉬지 않고 일하는 계획
    private static Dictionary<string, IReadOnlyList<TimeRange>> Plan(params string[] equipments) =>
        equipments.ToDictionary(x => x, _ => (IReadOnlyList<TimeRange>)[new TimeRange(T9, T9.AddHours(9))]);

    [Fact]
    public void 가동률_성능_품질을_곱한다()
    {
        // 60분 중 30분 가동, 표준 1분 × 20개 = 20분 분량, 20개 중 양품 18개
        var r = Hour(Evening, ["EQ1"], Run(0, 30, good: 18, defect: 2));
        Assert.Equal(0.5, r.Availability!.Value, 6);
        Assert.Equal(20.0 / 30, r.Performance!.Value, 6);
        Assert.Equal(0.9, r.Quality!.Value, 6);
        Assert.Equal(0.5 * 20 / 30 * 0.9, r.Oee!.Value, 6);
    }

    [Fact]
    public void 쉬고_있는_설비도_계획_시간에_들어간다()
    {
        Assert.Equal(0.5, Hour(Evening, ["EQ1", "EQ2"], Run(0, 60)).Availability!.Value, 6);
    }

    [Fact]
    public void 같은_설비에서_겹친_시간은_한_번만_센다()
    {
        Assert.Equal(40.0 / 60, Hour(Evening, ["EQ1"], Run(0, 30), Run(10, 40), Run(5, 15)).Availability!.Value, 6);
    }

    [Fact]
    public void 두_시간에_걸친_작업은_시간만큼_나눈다()
    {
        ProcessRun[] runs = [Run(30, 90, good: 60)];   // 9:30~10:30
        var h9 = OeeCalculator.Calculate(runs, Plan("EQ1"), T9, T9.AddHours(1), Evening);
        var h10 = OeeCalculator.Calculate(runs, Plan("EQ1"), T9.AddHours(1), T9.AddHours(2), Evening);
        Assert.Equal(0.5, h9.Availability!.Value, 6);
        Assert.Equal(0.5, h10.Availability!.Value, 6);
        Assert.Equal(1, h9.Performance!.Value, 6);
    }

    [Fact]
    public void 진행_중인_작업은_가동률에만_들어간다()
    {
        var r = Hour(T9.AddMinutes(30), ["EQ1"], Run(15, null, good: 0));
        Assert.Equal(0.5, r.Availability!.Value, 6);   // 지금까지 30분 중 15분
        Assert.Null(r.Performance);
        Assert.Null(r.Oee);
    }

    [Fact]
    public void 가동하지_않은_시간은_0이고_아직_오지_않은_시간은_값이_없다()
    {
        Assert.Equal(0, Hour(Evening, ["EQ1"]).Oee);
        Assert.Null(Hour(T9, ["EQ1"]).Oee);
        Assert.Null(Hour(Evening, []).Oee);
    }

    [Fact]
    public void 표준보다_빨라도_성능은_100퍼센트를_넘지_않는다()
    {
        Assert.Equal(1, Hour(Evening, ["EQ1"], Run(0, 10, good: 100)).Performance);
    }

    [Fact]
    public void 표준_시간이_없는_공정은_성능에서_제외한다()
    {
        var r = Hour(Evening, ["EQ1"], Run(0, 30, good: 30), Run(30, 60, std: 0));
        Assert.Equal(1, r.Availability!.Value, 6);
        Assert.Equal(1, r.Performance!.Value, 6);
        Assert.Null(Hour(Evening, ["EQ1"], Run(0, 30, std: 0)).Oee);
    }
}
