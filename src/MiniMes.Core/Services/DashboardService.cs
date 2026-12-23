using MiniMes.Core.Abstractions;
using MiniMes.Core.Calendar;
using MiniMes.Core.Dashboard;
using MiniMes.Core.Lots;
using MiniMes.Core.Routes;

namespace MiniMes.Core.Services;

/// <summary>PlannedMinutes 는 휴식과 공장 전체 정지를 뺀 시간. 0 이면 일하지 않기로 한 시간.</summary>
public record HourlyOee(int Hour, OeeResult Result, int PlannedMinutes = 60);

public record StepYield(string StepCode, string StepName, int Good, int Defect)
{
    public double Yield => Good + Defect == 0 ? 0 : (double)Good / (Good + Defect);
}

/// <summary>설비 한 대의 하루. RunMinutes 는 계획 시간 안에서 일한 시간. (EP18)</summary>
public record EquipmentOee(string Code, int PlannedMinutes, int RunMinutes, OeeResult Result, int Good, int Defect);

public record DashboardData(
    DateTime Date, DateTime UpdatedAt, OeeResult Day, IReadOnlyList<HourlyOee> Hours,
    IReadOnlyList<StepYield> Yields, int FinishedGood, int Defect, int RunningLots,
    DayPlan Plan, IReadOnlyList<PlannedStop> Stops, IReadOnlyList<EquipmentOee> Equipments);

/// <summary>하루치 공정 이력으로 대시보드 데이터를 만든다.</summary>
public class DashboardService(
    ILotRepository lots, IItemRepository items, IRouteRepository routes, ICalendarRepository calendars, TimeProvider clock)
{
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

        var calendar = await calendars.GetAsync();
        var today = calendar.PlanOf(DateOnly.FromDateTime(day));
        var ranges = calendar.PlannedRanges(today.Date);
        var plan = PlanByEquipment(calendar, runs, day);
        OeeResult Oee(int from, int to) =>
            OeeCalculator.Calculate(runs, plan, day.AddHours(from), day.AddHours(to), now);
        int Minutes(int hour) => (int)Math.Round(ranges.Sum(r => r.Overlap(day.AddHours(hour), day.AddHours(hour + 1))) / 60);

        return new DashboardData(
            day, now, Oee(0, 24),
            HoursOf(today).Select(h => new HourlyOee(h, Oee(h, h + 1), Minutes(h))).ToList(),
            done.GroupBy(x => x.History.StepCode)
                .Select(g => new StepYield(g.Key, g.Select(x => x.Step?.OpName).FirstOrDefault(x => x != null) ?? g.Key,
                    g.Sum(x => x.History.GoodQty), g.Sum(x => x.History.DefectQty)))
                .OrderBy(y => done.Where(x => x.History.StepCode == y.StepCode).Min(x => x.History.OpSeq))
                .ToList(),
            dayLots.Where(x => x.Status == LotStatus.Finished && IsOn(day, x.Histories[^1].TrackOutDt))
                .Sum(x => x.Histories[^1].GoodQty),
            done.Sum(x => x.History.DefectQty),
            dayLots.Count(x => x.Status == LotStatus.Running),
            today, calendar.Stops.Where(x => x.From < day.AddDays(1) && x.To > day).OrderBy(x => x.From).ToList(),
            dayLots.SelectMany(x => x.Histories).GroupBy(x => x.EquipmentCode ?? NoEquipment)
                .Where(g => plan.ContainsKey(g.Key)).OrderBy(g => g.Min(x => x.OpSeq)).ThenBy(g => g.Key)
                .Select(g => ByEquipment(g.Key)).ToList());

        // 공장 전체와 같은 계산을 설비 한 대의 기록과 계획만 넣고 한다
        EquipmentOee ByEquipment(string code)
        {
            var end = now < day.AddDays(1) ? now : day.AddDays(1);
            var planned = plan[code].Sum(r => r.Overlap(day, end)) / 60;
            var result = OeeCalculator.Calculate(runs.Where(x => x.Equipment == code).ToList(),
                new Dictionary<string, IReadOnlyList<TimeRange>> { [code] = plan[code] }, day, day.AddDays(1), now);
            var finished = done.Where(x => (x.History.EquipmentCode ?? NoEquipment) == code).ToList();
            return new EquipmentOee(code, (int)Math.Round(planned), (int)Math.Round(planned * (result.Availability ?? 0)), result,
                finished.Sum(x => x.History.GoodQty), finished.Sum(x => x.History.DefectQty));
        }
    }

    /// <summary>설비마다 계획 구간을 만든다. 전날 시작한 작업도 비율을 맞게 나누도록 작업이 걸친 날을 모두 넣는다.</summary>
    private static Dictionary<string, IReadOnlyList<TimeRange>> PlanByEquipment(
        WorkCalendar calendar, IReadOnlyList<ProcessRun> runs, DateTime day)
    {
        var first = runs.Select(x => x.In.Date).Append(day).Min();
        var last = runs.Select(x => (x.Out ?? day).Date).Append(day).Max();
        var dates = Enumerable.Range(0, (last - first).Days + 1).Select(i => DateOnly.FromDateTime(first.AddDays(i))).ToList();
        return runs.Select(x => x.Equipment).Distinct().ToDictionary(eq => eq,
            eq => (IReadOnlyList<TimeRange>)dates.SelectMany(d => calendar.PlannedRanges(d, eq)).ToList());
    }

    /// <summary>근무 시작부터 끝까지, 한 시간씩. 휴무일이면 비어 있다.</summary>
    private static IEnumerable<int> HoursOf(DayPlan plan)
    {
        if (plan is not { Start: { } start, End: { } end }) return [];
        return Enumerable.Range(start.Hour, (int)Math.Ceiling(end.ToTimeSpan().TotalHours) - start.Hour);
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
