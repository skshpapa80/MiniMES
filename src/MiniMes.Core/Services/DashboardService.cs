using MiniMes.Core.Abstractions;
using MiniMes.Core.Dashboard;
using MiniMes.Core.Lots;
using MiniMes.Core.Routes;

namespace MiniMes.Core.Services;

public record HourlyOee(int Hour, OeeResult Result);

public record StepYield(string StepCode, string StepName, int Good, int Defect)
{
    public double Yield => Good + Defect == 0 ? 0 : (double)Good / (Good + Defect);
}

public record DashboardData(
    DateTime Date, DateTime UpdatedAt, OeeResult Day, IReadOnlyList<HourlyOee> Hours,
    IReadOnlyList<StepYield> Yields, int FinishedGood, int Defect, int RunningLots);

/// <summary>하루치 공정 이력으로 대시보드 데이터를 만든다.</summary>
public class DashboardService(
    ILotRepository lots, IItemRepository items, IRouteRepository routes, TimeProvider clock)
{
    public const int StartHour = 9, EndHour = 18;   // 계획 가동 시간
    public const double TargetOee = 0.85;
    private const string NoEquipment = "(설비 미지정)";

    public async Task<DashboardData> GetAsync(DateTime date)
    {
        var now = clock.GetLocalNow().DateTime;
        var day = date.Date;
        var dayLots = await lots.ListByPeriodAsync(day, day.AddDays(1));
        var steps = await GetStepsAsync();

        var runs = new List<ProcessRun>();
        var done = new List<(LotHistory History, RouteStep? Step)>();
        foreach (var lot in dayLots)
        foreach (var h in lot.Histories.Where(x => x.TrackInDt < day.AddDays(1) && (x.TrackOutDt ?? now) >= day))
        {
            steps.TryGetValue((lot.ItemCode, h.OpSeq), out var step);
            runs.Add(new ProcessRun(h.EquipmentCode ?? NoEquipment, h.TrackInDt, h.TrackOutDt,
                h.GoodQty, h.DefectQty, step?.StdSeconds ?? 0));
            if (IsOn(day, h.TrackOutDt)) done.Add((h, step));
        }

        var equipments = runs.Select(x => x.Equipment).ToHashSet();
        OeeResult Oee(int from, int to) =>
            OeeCalculator.Calculate(runs, equipments, day.AddHours(from), day.AddHours(to), now);

        return new DashboardData(
            day, now, Oee(StartHour, EndHour),
            Enumerable.Range(StartHour, EndHour - StartHour).Select(h => new HourlyOee(h, Oee(h, h + 1))).ToList(),
            done.GroupBy(x => x.History.StepCode)
                .Select(g => new StepYield(g.Key, g.Select(x => x.Step?.OpName).FirstOrDefault(x => x != null) ?? g.Key,
                    g.Sum(x => x.History.GoodQty), g.Sum(x => x.History.DefectQty)))
                .OrderBy(y => done.Where(x => x.History.StepCode == y.StepCode).Min(x => x.History.OpSeq))
                .ToList(),
            dayLots.Where(x => x.Status == LotStatus.Finished && IsOn(day, x.Histories[^1].TrackOutDt))
                .Sum(x => x.Histories[^1].GoodQty),
            done.Sum(x => x.History.DefectQty),
            dayLots.Count(x => x.Status == LotStatus.Running));
    }

    private static bool IsOn(DateTime day, DateTime? time) => time >= day && time < day.AddDays(1);

    private async Task<Dictionary<(string ItemCode, int OpSeq), RouteStep>> GetStepsAsync()
    {
        var map = new Dictionary<(string, int), RouteStep>();
        foreach (var item in await items.ListAsync())
            if (item.RouteCode != null)
                foreach (var step in await routes.GetStepsAsync(item.RouteCode))
                    map[(item.ItemCode, step.OpSeq)] = step;
        return map;
    }
}
