using MiniMes.Core.Calendar;

namespace MiniMes.Core.Dashboard;

/// <summary>설비에서 공정 하나를 처리한 기록. Out 이 null 이면 진행 중.</summary>
public record ProcessRun(string Equipment, DateTime In, DateTime? Out, int Good, int Defect, double StdSeconds);

/// <summary>설비 종합 효율 = 가동률 × 성능 × 품질. 계산할 수 없는 값은 null.</summary>
public record OeeResult(double? Availability, double? Performance, double? Quality)
{
    // 한 번도 가동하지 않았다면 성능과 품질을 몰라도 0%
    public double? Oee => Availability == 0 ? 0 : Availability * Performance * Quality;
}

/// <summary>모든 시간은 근무 달력의 계획 구간 안에서만 센다. (EP14)</summary>
public static class OeeCalculator
{
    /// <param name="plan">설비마다 일하기로 한 구간. 쉬고 있는 설비도 들어 있어야 한다.</param>
    public static OeeResult Calculate(
        IReadOnlyList<ProcessRun> runs, IReadOnlyDictionary<string, IReadOnlyList<TimeRange>> plan,
        DateTime from, DateTime to, DateTime now)
    {
        if (to > now) to = now;   // 아직 오지 않은 시간은 계산하지 않는다

        // 가동률 = 설비가 일한 시간 / 계획 시간 (휴식 · 휴일 · 계획 정지는 양쪽 모두에서 빠진다)
        var planned = plan.Values.Sum(ranges => Seconds(ranges, from, to));
        if (planned <= 0) return new OeeResult(null, null, null);
        var availability = BusySeconds(runs, plan, from, to, now) / planned;

        // 성능 = 표준 시간으로 환산한 작업량 / 실제로 걸린 시간 (완료한 작업만)
        var done = runs.Where(x => x.Out != null).Select(x => (Run: x, Share: Share(x, plan[x.Equipment], from, to))).ToList();
        var timed = done.Where(x => x.Run.StdSeconds > 0).ToList();
        var ideal = timed.Sum(x => x.Run.StdSeconds * (x.Run.Good + x.Run.Defect) * x.Share);
        var actual = BusySeconds(timed.Select(x => x.Run), plan, from, to, now);
        double? performance = actual > 0 ? Math.Min(1, ideal / actual) : null;

        // 품질 = 양품 / 전체
        var good = done.Sum(x => x.Run.Good * x.Share);
        var total = done.Sum(x => (x.Run.Good + x.Run.Defect) * x.Share);
        double? quality = total > 0 ? good / total : null;

        return new OeeResult(availability, performance, quality);
    }

    /// <summary>작업의 계획 시간 중 이 구간에 속한 비율 (두 시간에 걸친 작업을 나눠 담는다).</summary>
    private static double Share(ProcessRun run, IReadOnlyList<TimeRange> ranges, DateTime from, DateTime to)
    {
        var length = Seconds(ranges, run.In, run.Out!.Value);
        if (length > 0) return Seconds(ranges, Max(run.In, from), Min(run.Out.Value, to)) / length;
        // 시작과 동시에 끝난 작업은 그 시각이 계획 구간이면 센다
        return run.In == run.Out && run.In >= from && run.In < to && ranges.Any(r => run.In >= r.From && run.In < r.To) ? 1 : 0;
    }

    /// <summary>설비별 작업 시간의 합. 같은 설비에서 겹친 시간은 한 번만 센다.</summary>
    private static double BusySeconds(IEnumerable<ProcessRun> runs,
        IReadOnlyDictionary<string, IReadOnlyList<TimeRange>> plan, DateTime from, DateTime to, DateTime now)
    {
        var busy = 0.0;
        foreach (var equipment in runs.GroupBy(x => x.Equipment))
        {
            var covered = from;
            foreach (var run in equipment.OrderBy(x => x.In))
            {
                var start = Max(run.In, covered);
                var end = Min(run.Out ?? now, to);
                if (end <= start) continue;
                busy += Seconds(plan[equipment.Key], start, end);
                covered = end;
            }
        }
        return busy;
    }

    /// <summary>from ~ to 중 계획 구간에 들어가는 시간</summary>
    private static double Seconds(IReadOnlyList<TimeRange> ranges, DateTime from, DateTime to) =>
        ranges.Sum(r => r.Overlap(from, to));

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
}
