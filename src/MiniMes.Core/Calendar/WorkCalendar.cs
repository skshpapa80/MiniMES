namespace MiniMes.Core.Calendar;

/// <summary>요일별 근무 시간 (TB_WORK_PATTERN)</summary>
public class WorkPattern
{
    public required DayOfWeek Day { get; init; }   // PK
    public bool IsWorking { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
}

/// <summary>매일 쉬는 시간 (TB_WORK_BREAK)</summary>
public class WorkBreak
{
    public int Id { get; init; }
    public required string Name { get; init; }
    public required TimeOnly Start { get; init; }
    public required TimeOnly End { get; init; }
}

/// <summary>요일 규칙과 다른 하루 (TB_SPECIAL_DAY) — 공휴일이나 특근</summary>
public class SpecialDay
{
    public required DateOnly Date { get; init; }   // PK
    public required string Name { get; set; }
    public TimeOnly? Start { get; set; }           // 둘 다 비어 있으면 휴일
    public TimeOnly? End { get; set; }
}

/// <summary>계획 정지 (TB_PLANNED_STOP) — 점검, 금형 교체. 설비가 비어 있으면 공장 전체.</summary>
public class PlannedStop
{
    public int Id { get; init; }
    public required DateTime From { get; init; }
    public required DateTime To { get; init; }
    public string? Equipment { get; init; }
    public required string Reason { get; init; }
}

public record TimeRange(DateTime From, DateTime To)
{
    /// <summary>주어진 구간과 겹치는 시간(초)</summary>
    public double Overlap(DateTime from, DateTime to) =>
        Math.Max(0, ((To < to ? To : to) - (From > from ? From : from)).TotalSeconds);
}

/// <summary>하루의 근무 계획. PlannedMinutes 는 휴식과 공장 전체 정지를 뺀 시간.</summary>
public record DayPlan(DateOnly Date, string? Name, TimeOnly? Start, TimeOnly? End, int PlannedMinutes)
{
    public bool IsWorking => Start != null;

    public string Summary => Start is { } s && End is { } e
        ? $"{(Name == null ? "근무" : Name)} {s:HH:mm}~{e:HH:mm} · 계획 {PlannedMinutes}분 (휴식 · 정지 {(int)(e - s).TotalMinutes - PlannedMinutes}분 제외)"
        : $"휴무 — {Name ?? "근무가 없는 요일"}";
}

/// <summary>요일 규칙, 휴식, 특별한 날, 계획 정지를 합쳐 "일하기로 한 시간" 을 만든다.</summary>
public class WorkCalendar(
    IReadOnlyList<WorkPattern> patterns, IReadOnlyList<WorkBreak> breaks,
    IReadOnlyList<SpecialDay> specialDays, IReadOnlyList<PlannedStop> stops)
{
    public IReadOnlyList<WorkPattern> Patterns => patterns;
    public IReadOnlyList<WorkBreak> Breaks => breaks;
    public IReadOnlyList<SpecialDay> SpecialDays => specialDays;
    public IReadOnlyList<PlannedStop> Stops => stops;

    /// <summary>이 날 이 설비가 일하기로 한 구간들. 설비가 null 이면 공장 전체 정지만 뺀다.</summary>
    public IReadOnlyList<TimeRange> PlannedRanges(DateOnly date, string? equipment = null)
    {
        var (_, start, end) = HoursOf(date);
        if (start == null || end == null) return [];

        var off = breaks.Select(b => new TimeRange(date.ToDateTime(b.Start), date.ToDateTime(b.End)))
            .Concat(stops.Where(s => s.Equipment == null || s.Equipment == equipment)
                .Select(s => new TimeRange(s.From, s.To)));
        IEnumerable<TimeRange> ranges = [new(date.ToDateTime(start.Value), date.ToDateTime(end.Value))];
        return off.Aggregate(ranges, (rest, o) => rest.SelectMany(r => Cut(r, o))).ToList();
    }

    public DayPlan PlanOf(DateOnly date)
    {
        var (name, start, end) = HoursOf(date);
        var seconds = PlannedRanges(date).Sum(r => (r.To - r.From).TotalSeconds);
        return new DayPlan(date, name, start, end, (int)Math.Round(seconds / 60));
    }

    /// <summary>특별한 날이 요일 규칙보다 먼저다.</summary>
    private (string? Name, TimeOnly? Start, TimeOnly? End) HoursOf(DateOnly date)
    {
        if (specialDays.FirstOrDefault(x => x.Date == date) is { } special)
            return (special.Name, special.Start, special.End);
        return patterns.FirstOrDefault(x => x.Day == date.DayOfWeek) is { IsWorking: true } p
            ? (null, p.Start, p.End) : (null, null, null);
    }

    /// <summary>구간에서 쉬는 시간을 잘라 내면 앞과 뒤가 남는다.</summary>
    private static IEnumerable<TimeRange> Cut(TimeRange range, TimeRange off)
    {
        var before = range with { To = off.From < range.To ? off.From : range.To };
        var after = range with { From = off.To > range.From ? off.To : range.From };
        if (before.To > before.From) yield return before;
        if (after.To > after.From) yield return after;
    }
}
