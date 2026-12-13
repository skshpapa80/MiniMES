namespace MiniMes.Core.Dashboard;

/// <summary>설비에서 공정 하나를 처리한 기록. Out 이 null 이면 진행 중.</summary>
public record ProcessRun(string Equipment, DateTime In, DateTime? Out, int Good, int Defect, double StdSeconds);

/// <summary>설비 종합 효율 = 가동률 × 성능 × 품질. 계산할 수 없는 값은 null.</summary>
public record OeeResult(double? Availability, double? Performance, double? Quality)
{
    // 한 번도 가동하지 않았다면 성능과 품질을 몰라도 0%
    public double? Oee => Availability == 0 ? 0 : Availability * Performance * Quality;
}

public static class OeeCalculator
{
    public static OeeResult Calculate(
        IReadOnlyList<ProcessRun> runs, IReadOnlyCollection<string> equipments,
        DateTime from, DateTime to, DateTime now)
    {
        if (to > now) to = now;   // 아직 오지 않은 시간은 계산하지 않는다
        if (to <= from || equipments.Count == 0) return new OeeResult(null, null, null);

        // 가동률 = 설비가 일한 시간 / 계획 시간
        var planned = (to - from).TotalSeconds * equipments.Count;
        var availability = BusySeconds(runs, from, to, now) / planned;

        // 성능 = 표준 시간으로 환산한 작업량 / 실제로 걸린 시간 (완료한 작업만)
        var done = runs.Where(x => x.Out != null).ToList();
        var timed = done.Where(x => x.StdSeconds > 0).ToList();
        var ideal = timed.Sum(x => x.StdSeconds * (x.Good + x.Defect) * Share(x, from, to));
        var actual = BusySeconds(timed, from, to, now);
        double? performance = actual > 0 ? Math.Min(1, ideal / actual) : null;

        // 품질 = 양품 / 전체
        var good = done.Sum(x => x.Good * Share(x, from, to));
        var total = done.Sum(x => (x.Good + x.Defect) * Share(x, from, to));
        double? quality = total > 0 ? good / total : null;

        return new OeeResult(availability, performance, quality);
    }

    /// <summary>작업 시간 중 이 구간에 속한 비율 (두 시간에 걸친 작업을 나눠 담는다).</summary>
    private static double Share(ProcessRun run, DateTime from, DateTime to)
    {
        var length = (run.Out!.Value - run.In).TotalSeconds;
        if (length <= 0) return run.In >= from && run.In < to ? 1 : 0;
        return Math.Max(0, (Min(run.Out.Value, to) - Max(run.In, from)).TotalSeconds) / length;
    }

    /// <summary>설비별 작업 시간의 합. 같은 설비에서 겹친 시간은 한 번만 센다.</summary>
    private static double BusySeconds(IEnumerable<ProcessRun> runs, DateTime from, DateTime to, DateTime now)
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
                busy += (end - start).TotalSeconds;
                covered = end;
            }
        }
        return busy;
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
}
