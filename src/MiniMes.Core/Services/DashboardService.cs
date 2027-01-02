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

/// <summary>라인 하나의 하루. 공정 이력에 남은 라인으로 나눈다. (EP22)</summary>
public record LineOee(string Code, string Name, int PlannedMinutes, int RunMinutes, OeeResult Result, int FinishedGood, int Defect);

public record DashboardData(
    DateTime Date, DateTime UpdatedAt, OeeResult Day, IReadOnlyList<HourlyOee> Hours,
    IReadOnlyList<StepYield> Yields, int FinishedGood, int Defect, int RunningLots,
    DayPlan Plan, IReadOnlyList<PlannedStop> Stops, IReadOnlyList<EquipmentOee> Equipments,
    IReadOnlyList<LineOee> Lines);

/// <summary>하루치 공정 이력으로 대시보드 데이터를 만든다.</summary>
public class DashboardService(
    ILotRepository lots, IItemRepository items, IRouteRepository routes, ICalendarRepository calendars,
    ILineRepository lines, TimeProvider clock)
{
    public const double TargetOee = 0.85;
    private const string NoEquipment = "(설비 미지정)", NoLine = "(라인 미지정)";

    public async Task<DashboardData> GetAsync(DateTime date)
    {
        var now = clock.GetLocalNow().DateTime;
        var day = date.Date;
        var dayLots = await lots.ListByPeriodAsync(day, day.AddDays(1));
        var steps = await GetStepsAsync();

        var runs = new List<ProcessRun>();
        var lineRuns = new List<(string Line, ProcessRun Run)>();
        var done = new List<(LotHistory History, RouteStep? Step)>();
        foreach (var lot in dayLots)
        foreach (var h in lot.Histories.Where(x => x.TrackInDt < day.AddDays(1) && (x.TrackOutDt ?? now) >= day))
        {
            steps.TryGetValue((lot.ItemCode, h.OpSeq), out var step);
            runs.Add(new ProcessRun(h.EquipmentCode ?? NoEquipment, h.TrackInDt, h.TrackOutDt,
                h.GoodQty, h.DefectQty, step?.StdSeconds ?? 0));
            lineRuns.Add((h.LineCode ?? NoLine, runs[^1]));
            if (IsOn(day, h.TrackOutDt)) done.Add((h, step));
        }

        var calendar = await calendars.GetAsync();
        var today = calendar.PlanOf(DateOnly.FromDateTime(day));
        var ranges = calendar.PlannedRanges(today.Date);
        var plan = PlanByEquipment(calendar, runs, day);
        var lineNames = (await lines.ListAsync()).ToDictionary(x => x.Code, x => x.Name);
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
                .Select(g => ByEquipment(g.Key)).ToList(),
            lineRuns.Select(x => x.Line).Distinct().Order().Select(ByLine).ToList());

        // 공장 전체와 같은 계산을 설비 한 대의 기록과 계획만 넣고 한다
        EquipmentOee ByEquipment(string code)
        {
            var planned = Planned(plan[code]);
            var result = OeeCalculator.Calculate(runs.Where(x => x.Equipment == code).ToList(),
                new Dictionary<string, IReadOnlyList<TimeRange>> { [code] = plan[code] }, day, day.AddDays(1), now);
            var finished = done.Where(x => (x.History.EquipmentCode ?? NoEquipment) == code).ToList();
            return new EquipmentOee(code, (int)Math.Round(planned), (int)Math.Round(planned * (result.Availability ?? 0)), result,
                finished.Sum(x => x.History.GoodQty), finished.Sum(x => x.History.DefectQty));
        }

        // 라인 하나의 기록과, 그 라인에 있던 시간의 계획만 넣는다
        LineOee ByLine(string code)
        {
            var own = lineRuns.Where(x => x.Line == code).Select(x => x.Run).ToList();
            var ownPlan = own.Select(x => x.Equipment).Distinct().ToDictionary(eq => eq,
                eq => eq == NoEquipment ? plan[eq] : PartOfLine(plan[eq], lineRuns.Where(x => x.Run.Equipment == eq), code));
            var planned = ownPlan.Values.Sum(Planned);
            var result = OeeCalculator.Calculate(own, ownPlan, day, day.AddDays(1), now);
            return new LineOee(code, lineNames.GetValueOrDefault(code, ""), (int)Math.Round(planned),
                (int)Math.Round(planned * (result.Availability ?? 0)), result,
                dayLots.Where(x => x.Status == LotStatus.Finished && IsOn(day, x.Histories[^1].TrackOutDt)
                                   && (x.Histories[^1].LineCode ?? NoLine) == code).Sum(x => x.Histories[^1].GoodQty),
                done.Where(x => (x.History.LineCode ?? NoLine) == code).Sum(x => x.History.DefectQty));
        }

        double Planned(IReadOnlyList<TimeRange> planned) =>
            planned.Sum(r => r.Overlap(day, now < day.AddDays(1) ? now : day.AddDays(1))) / 60;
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

    /// <summary>하루 중에 라인을 옮긴 설비는, 새 라인에서 처음 투입한 시각부터 새 라인의 계획 시간으로 센다.</summary>
    private static IReadOnlyList<TimeRange> PartOfLine(
        IReadOnlyList<TimeRange> planned, IEnumerable<(string Line, ProcessRun Run)> runs, string line)
    {
        var parts = new List<TimeRange>();
        var (from, current) = (DateTime.MinValue, (string?)null);
        foreach (var x in runs.OrderBy(x => x.Run.In))
        {
            if (current != null && current != x.Line)
            {
                if (current == line) parts.Add(new TimeRange(from, x.Run.In));
                from = x.Run.In;
            }
            current = x.Line;
        }
        if (current == line) parts.Add(new TimeRange(from, DateTime.MaxValue));
        return (from p in parts from r in planned
                where r.From < p.To && p.From < r.To
                select new TimeRange(r.From > p.From ? r.From : p.From, r.To < p.To ? r.To : p.To)).ToList();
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
