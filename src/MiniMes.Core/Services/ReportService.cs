using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Calendar;
using MiniMes.Core.Common;
using MiniMes.Core.Equipments;
using MiniMes.Core.Lots;

namespace MiniMes.Core.Services;

/// <summary>작업지시 한 줄 — 그날 만든 수량과, 그날까지의 누계</summary>
public record ReportOrder(string OrderNo, string ItemCode, string ItemName, int GoalQty,
    int Good, int Defect, int TotalGood, int TotalDefect)
{
    public double Progress => GoalQty == 0 ? 0 : (double)TotalGood / GoalQty;
}

/// <summary>그날 투입한 원자재</summary>
public record ReportMaterial(string ItemCode, string ItemName, int Qty, int LotCount);

/// <summary>그날 투입했거나 완료한 공정 하나</summary>
public record ReportRun(string LotId, string OrderNo, string ItemName, int OpSeq, string StepCode, string? Equipment,
    DateTime In, DateTime? Out, int Good, int Defect, string? InUser, string? OutUser);

/// <summary>설비 고장. To 가 비어 있으면 아직 해제되지 않았다. Minutes 는 그날 안의 시간만.</summary>
public record FaultPeriod(string Equipment, string? Detail, DateTime From, DateTime? To, int Minutes);

/// <summary>Lot 없이 손으로 등록한 실적. 시각과 설비를 알 수 없어 합계에 넣지 않고 따로 보여 준다.</summary>
public record ManualResult(string OrderNo, string? Detail, string UserId, DateTime At);

/// <summary>비교할 바로 앞 근무일</summary>
public record PreviousDay(DateOnly Date, int Good, int Defect, double? Oee);

/// <summary>일일 생산 보고서. IsClosed 가 false 면 아직 끝나지 않은 날이라 숫자가 더 바뀐다.</summary>
public record DailyReport(
    DateOnly Date, DateTime CreatedAt, bool IsClosed, DashboardData Day, PreviousDay? Previous, int RunningLots,
    IReadOnlyList<ReportOrder> Orders, IReadOnlyList<DefectParetoRow> Defects, IReadOnlyList<FaultPeriod> Faults,
    IReadOnlyList<ReportMaterial> Materials, IReadOnlyList<ManualResult> Manuals, IReadOnlyList<ReportRun> Runs)
{
    public double? DefectRate => Day.FinishedGood + Day.Defect == 0
        ? null : (double)Day.Defect / (Day.FinishedGood + Day.Defect);
}

/// <summary>
/// 하루를 문서 한 장으로 모은다. (EP18)
/// OEE 와 불량은 대시보드와 품질 분석의 계산을 그대로 쓴다. 따로 계산하면 언젠가 숫자가 달라진다.
/// </summary>
public class ReportService(
    DashboardService dashboard, QualityService quality, ILotRepository lots, IWorkOrderRepository orders,
    IItemRepository items, ICalendarRepository calendars, IEquipmentRepository equipments, IAuditRepository audits,
    TimeProvider clock)
{
    private const int LookBackDays = 14;       // 앞 근무일을 찾는 범위
    private const int FaultLookBackDays = 30;  // 며칠 전에 시작한 고장도 찾는다

    public async Task<DailyReport> GetAsync(DateOnly date)
    {
        var now = clock.GetLocalNow().DateTime;
        if (date > DateOnly.FromDateTime(now)) throw new DomainException("아직 오지 않은 날짜입니다.");
        if (date.Year < 2000) throw new DomainException("날짜를 확인하세요.");
        var from = date.ToDateTime(TimeOnly.MinValue);
        var to = from.AddDays(1);

        var names = (await items.ListAsync()).ToDictionary(x => x.ItemCode, x => x.ItemName);
        string Name(string code) => names.GetValueOrDefault(code, code);
        var dayLots = await lots.ListByPeriodAsync(from, to);

        var runs = dayLots.SelectMany(lot => lot.Histories
                .Where(h => IsOn(h.TrackInDt) || IsOn(h.TrackOutDt))
                .Select(h => h.TrackOutDt < to
                    ? Run(lot, h) with { Out = h.TrackOutDt, Good = h.GoodQty, Defect = h.DefectQty, OutUser = h.TrackOutUser }
                    : Run(lot, h)))   // 다음 날 끝난 공정은 이날 보고서에서는 아직 진행 중이다
            .OrderBy(x => x.In).ThenBy(x => x.LotId).ToList();

        var materials = dayLots.SelectMany(lot => lot.Materials
                .Where(m => lot.Histories.Any(h => h.OpSeq == m.OpSeq && IsOn(h.TrackInDt))))
            .GroupBy(m => m.ItemCode)
            .Select(g => new ReportMaterial(g.Key, Name(g.Key), g.Sum(x => x.Qty), g.Select(x => x.MaterialLotId).Distinct().Count()))
            .OrderBy(x => x.ItemCode).ToList();

        var manuals = (await audits.ListAsync(from, to, null, int.MaxValue, AuditAction.ResultReported))
            .Select(x => new ManualResult(x.Target, x.Detail, x.UserId, x.At)).OrderBy(x => x.At).ToList();

        return new DailyReport(date, now, now >= to, await dashboard.GetAsync(from), await PreviousAsync(date),
            dayLots.Count(x => x.Histories.Any(h => h.TrackInDt < to && !(h.TrackOutDt < to))),
            await OrdersAsync(runs.Select(x => x.OrderNo).Distinct().Order(), from, to, Name),
            (await quality.GetReportAsync(from, to)).Pareto,
            FaultsOf(await equipments.ListFaultEventsAsync(from.AddDays(-FaultLookBackDays), to), from, now < to ? now : to),
            materials, manuals, runs);

        bool IsOn(DateTime? time) => time >= from && time < to;
        ReportRun Run(Lot lot, LotHistory h) => new(lot.LotId, lot.OrderNo, Name(lot.ItemCode), h.OpSeq, h.StepCode,
            h.EquipmentCode, h.TrackInDt, null, 0, 0, h.TrackInUser, null);
    }

    /// <summary>
    /// 누계는 작업지시에 적힌 지금 숫자가 아니라 그날까지의 이력으로 센다.
    /// 그래야 지난 보고서를 나중에 다시 뽑아도 같은 숫자가 나온다.
    /// </summary>
    private async Task<IReadOnlyList<ReportOrder>> OrdersAsync(
        IEnumerable<string> orderNos, DateTime from, DateTime to, Func<string, string> name)
    {
        var rows = new List<ReportOrder>();
        foreach (var no in orderNos)
        {
            var order = await orders.FindAsync(no) ?? throw new DomainException($"없는 작업지시입니다: {no}");
            var all = await lots.ListByOrderAsync(no);
            var (good, defect) = Count(all, from, to);
            var (totalGood, totalDefect) = Count(all, DateTime.MinValue, to);
            rows.Add(new ReportOrder(no, order.ItemCode, name(order.ItemCode), order.GoalQty, good, defect, totalGood, totalDefect));
        }
        return rows;
    }

    /// <summary>양품은 모든 공정을 마친 Lot 만, 불량은 공정마다 센다. (작업지시 실적과 같은 규칙)</summary>
    private static (int Good, int Defect) Count(IReadOnlyList<Lot> lots, DateTime from, DateTime to) => (
        lots.Where(x => x.Status == LotStatus.Finished && x.Histories[^1].TrackOutDt >= from && x.Histories[^1].TrackOutDt < to)
            .Sum(x => x.Histories[^1].GoodQty),
        lots.SelectMany(x => x.Histories).Where(h => h.TrackOutDt >= from && h.TrackOutDt < to).Sum(h => h.DefectQty));

    /// <summary>어제가 휴일이면 0 과 비교하게 된다. 근무한 날을 찾아 거슬러 올라간다.</summary>
    private async Task<PreviousDay?> PreviousAsync(DateOnly date)
    {
        var calendar = await calendars.GetAsync();
        for (var i = 1; i <= LookBackDays; i++)
        {
            var day = date.AddDays(-i);
            if (!calendar.PlanOf(day).IsWorking) continue;
            var data = await dashboard.GetAsync(day.ToDateTime(TimeOnly.MinValue));
            return new PreviousDay(day, data.FinishedGood, data.Defect, data.Day.Oee);
        }
        return null;
    }

    /// <summary>고장과 해제 신호를 짝지어 기간으로 만들고, from ~ to 와 겹치는 것만 남긴다.</summary>
    public static IReadOnlyList<FaultPeriod> FaultsOf(IReadOnlyList<EquipmentEvent> events, DateTime from, DateTime to)
    {
        var periods = new List<FaultPeriod>();
        foreach (var machine in events.GroupBy(x => x.EquipmentCode))
        {
            EquipmentEvent? open = null;
            foreach (var e in machine.OrderBy(x => x.At).ThenBy(x => x.ReceivedAt))
            {
                if (e.Type == EquipmentEventType.Fault) open ??= e;   // 고장 중에 또 온 고장은 같은 고장으로 본다
                else if (e.Type == EquipmentEventType.Clear && open != null)
                {
                    Add(open, e.At);
                    open = null;
                }
            }
            if (open != null) Add(open, null);
        }
        return periods.OrderBy(x => x.From).ThenBy(x => x.Equipment).ToList();

        void Add(EquipmentEvent fault, DateTime? end)
        {
            if (fault.At >= to || end <= from) return;
            var seconds = new TimeRange(fault.At, end ?? to).Overlap(from, to);
            periods.Add(new FaultPeriod(fault.EquipmentCode, fault.Detail, fault.At, end, (int)Math.Round(seconds / 60)));
        }
    }
}
