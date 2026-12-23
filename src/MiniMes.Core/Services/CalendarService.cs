using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Calendar;
using MiniMes.Core.Common;

namespace MiniMes.Core.Services;

/// <summary>근무 달력 화면 데이터. SpecialDays 와 Stops 는 조회 기간에 걸친 것만.</summary>
public record CalendarData(
    IReadOnlyList<WorkPattern> Patterns, IReadOnlyList<WorkBreak> Breaks,
    IReadOnlyList<SpecialDay> SpecialDays, IReadOnlyList<PlannedStop> Stops, IReadOnlyList<DayPlan> Days);

/// <summary>근무 달력 관리. OEE 가 달라지는 설정이라 모든 변경을 감사 로그에 남긴다.</summary>
public class CalendarService(ICalendarRepository calendar, AuditTrail audit, IUnitOfWork unitOfWork)
{
    public const int MaxDays = 62;

    public async Task<CalendarData> GetAsync(DateOnly from, DateOnly to)
    {
        var days = to.DayNumber - from.DayNumber + 1;
        if (days is < 1 or > MaxDays) throw new DomainException($"조회 기간은 1~{MaxDays}일로 입력하세요.");

        var c = await calendar.GetAsync();
        var (start, end) = (from.ToDateTime(TimeOnly.MinValue), to.AddDays(1).ToDateTime(TimeOnly.MinValue));
        return new CalendarData(c.Patterns, c.Breaks,
            c.SpecialDays.Where(x => x.Date >= from && x.Date <= to).ToList(),
            c.Stops.Where(x => x.From < end && x.To > start).ToList(),
            Enumerable.Range(0, days).Select(i => c.PlanOf(from.AddDays(i))).ToList());
    }

    public async Task<WorkPattern> SetPatternAsync(DayOfWeek day, bool isWorking, TimeOnly start, TimeOnly end)
    {
        CheckOrder(start, end);
        var pattern = await calendar.FindPatternAsync(day) ?? throw new DomainException($"없는 요일입니다: {day}");
        (pattern.IsWorking, pattern.Start, pattern.End) = (isWorking, start, end);
        await SaveAsync(day.ToString(), isWorking ? $"근무 {start:HH:mm}~{end:HH:mm}" : "휴무");
        return pattern;
    }

    public async Task<WorkBreak> AddBreakAsync(string name, TimeOnly start, TimeOnly end)
    {
        CheckOrder(start, end);
        var item = new WorkBreak { Name = Text(name, "휴식 이름"), Start = start, End = end };
        var overlap = (await calendar.GetAsync()).Breaks.FirstOrDefault(x => x.Start < end && start < x.End);
        if (overlap != null) throw new DomainException($"이미 있는 휴식 시간과 겹칩니다: {overlap.Name} {overlap.Start:HH:mm}~{overlap.End:HH:mm}");
        await calendar.AddAsync(item);
        await SaveAsync("휴식", $"추가 {item.Name} {start:HH:mm}~{end:HH:mm}");
        return item;
    }

    public async Task<WorkBreak> RemoveBreakAsync(int id)
    {
        var item = await calendar.FindBreakAsync(id) ?? throw new DomainException("이미 삭제된 휴식 시간입니다.");
        calendar.Remove(item);
        await SaveAsync("휴식", $"삭제 {item.Name} {item.Start:HH:mm}~{item.End:HH:mm}");
        return item;
    }

    /// <summary>휴일이나 특근 등록. 같은 날짜가 있으면 바꾼다. 시각이 둘 다 없으면 휴일.</summary>
    public async Task<SpecialDay> SetSpecialDayAsync(DateOnly date, string name, TimeOnly? start, TimeOnly? end)
    {
        if (start == null != (end == null)) throw new DomainException("시작과 끝 시각을 모두 넣거나 모두 비우세요.");
        if (start != null) CheckOrder(start.Value, end!.Value);
        var text = Text(name, "이름");

        var day = await calendar.FindSpecialDayAsync(date);
        if (day == null) await calendar.AddAsync(day = new SpecialDay { Date = date, Name = text });
        (day.Name, day.Start, day.End) = (text, start, end);
        await SaveAsync($"{date:yyyy-MM-dd}", start == null ? $"휴일 {text}" : $"근무 {text} {start:HH:mm}~{end:HH:mm}");
        return day;
    }

    public async Task<SpecialDay> RemoveSpecialDayAsync(DateOnly date)
    {
        var day = await calendar.FindSpecialDayAsync(date) ?? throw new DomainException("이미 삭제된 날짜입니다.");
        calendar.Remove(day);
        await SaveAsync($"{date:yyyy-MM-dd}", $"삭제 {day.Name}");
        return day;
    }

    /// <summary>계획 정지 등록. 설비를 비우면 공장 전체.</summary>
    public async Task<PlannedStop> AddStopAsync(DateTime from, DateTime to, string? equipment, string reason)
    {
        if (to <= from) throw new DomainException("끝 시각은 시작 시각보다 늦어야 합니다.");
        if ((to - from).TotalDays > MaxDays) throw new DomainException($"계획 정지는 {MaxDays}일 이하로 나누어 등록하세요.");
        var code = string.IsNullOrWhiteSpace(equipment) ? null : equipment.Trim().ToUpperInvariant();
        if (code?.Length > 30) throw new DomainException("설비 코드는 30자 이하로 입력하세요.");

        var stop = new PlannedStop { From = from, To = to, Equipment = code, Reason = Text(reason, "사유") };
        await calendar.AddAsync(stop);
        await SaveAsync("계획 정지", "추가 " + Describe(stop));
        return stop;
    }

    public async Task<PlannedStop> RemoveStopAsync(int id)
    {
        var stop = await calendar.FindStopAsync(id) ?? throw new DomainException("이미 삭제된 계획 정지입니다.");
        calendar.Remove(stop);
        await SaveAsync("계획 정지", "삭제 " + Describe(stop));
        return stop;
    }

    private async Task SaveAsync(string target, string detail)
    {
        await audit.WriteAsync(AuditAction.CalendarChanged, target, detail);
        await unitOfWork.SaveChangesAsync();
    }

    private static string Describe(PlannedStop x) =>
        $"{x.From:MM-dd HH:mm}~{x.To:MM-dd HH:mm} {x.Equipment ?? "전체"} {x.Reason}";

    private static void CheckOrder(TimeOnly start, TimeOnly end)
    {
        if (end <= start) throw new DomainException("끝 시각은 시작 시각보다 늦어야 합니다.");
    }

    private static string Text(string? value, string label)
    {
        var text = value?.Trim() ?? "";
        return text.Length is >= 1 and <= 50 ? text : throw new DomainException($"{label}은(는) 1~50자로 입력하세요.");
    }
}
