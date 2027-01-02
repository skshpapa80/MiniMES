using MiniMes.Core.Abstractions;
using MiniMes.Core.Calendar;
using MiniMes.Core.Equipments;
using MiniMes.Core.Lots;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Core.Services;

public enum EquipmentState
{
    Down,     // 고장 — 설비가 알려 줌 (EP16)
    Running,  // 가동
    Idle,     // 대기 — 일할 시간인데 Lot 이 없음
    Stopped,  // 계획 정지
    Off,      // 휴식 또는 근무 시간 밖
}

/// <summary>
/// 설비 한 대의 지금. Since 는 고장이면 고장 난 시각, 가동이면 투입 시각, 대기면 마지막 완료 시각.
/// Online 은 MES 에 직접 연결하는 설비만 값이 있다. LineCode 는 지금 속한 라인. (EP22)
/// </summary>
public record EquipmentStatus(string Code, EquipmentState State, string? Detail, string? LotId, int Qty, DateTime? Since,
    bool? Online = null, string? LineCode = null);

public record BoardOrder(string OrderNo, string ItemName, int GoalQty, int GoodQty, int DefectQty)
{
    public double Progress => GoalQty == 0 ? 0 : Math.Min(1, (double)GoodQty / GoalQty);
}

/// <summary>현황판 한 장에 필요한 모든 것</summary>
public record BoardData(DashboardData Today, IReadOnlyList<EquipmentStatus> Equipments, IReadOnlyList<BoardOrder> Orders, IReadOnlyList<Line> Lines);

/// <summary>현장 TV 에 띄울 지금 상태 (EP15)</summary>
public class BoardService(DashboardService dashboard, ILotRepository lots, IWorkOrderRepository orders,
    IItemRepository items, ICalendarRepository calendars, ILineRepository lines, IEquipmentRepository equipments, IEquipmentConnections connections,
    TimeProvider clock)
{
    private const int RecentDays = 7;   // 이 기간에 쓴 설비를 보여 준다

    public async Task<BoardData> GetAsync()
    {
        var now = clock.GetLocalNow().DateTime;
        var names = (await items.ListAsync()).ToDictionary(x => x.ItemCode, x => x.ItemName);
        var recent = await lots.ListByPeriodAsync(now.Date.AddDays(-RecentDays), now.Date.AddDays(1));
        var open = await orders.ListByStateAsync(WorkOrderState.InProgress);

        return new BoardData(
            await dashboard.GetAsync(now),
            StatusOf(recent, await calendars.GetAsync(), names, now, (await equipments.ListAsync()).Where(x => x.IsActive).ToList())
                .Select(x => x.Online == null ? x : x with { Online = connections.IsOnline(x.Code) }).ToList(),
            open.Select(x => new BoardOrder(x.OrderNo, names.GetValueOrDefault(x.ItemCode, x.ItemCode),
                x.GoalQty, x.GoodQty, x.DefectQty)).ToList(),
            await lines.ListAsync());
    }

    public static IReadOnlyList<EquipmentStatus> StatusOf(IReadOnlyList<Lot> recent, WorkCalendar calendar,
        IReadOnlyDictionary<string, string> itemNames, DateTime now, IReadOnlyList<Equipment>? registered = null)
    {
        var machines = (registered ?? []).ToDictionary(x => x.Code);
        var runs = recent.SelectMany(lot => lot.Histories.Select(h => (Lot: lot, History: h)))
            .Where(x => x.History.EquipmentCode != null).ToLookup(x => x.History.EquipmentCode!);
        return runs.Select(g => g.Key).Union(machines.Keys)   // 최근에 쓴 설비 + 등록된 설비
            .OrderBy(code => runs[code].Select(x => x.History.OpSeq).DefaultIfEmpty(int.MaxValue).Min()).ThenBy(code => code)
            .Select(code => Status(code) with
            {
                Online = machines.GetValueOrDefault(code) is { HasKey: true } ? false : null,
                // 등록하지 않은 설비(EP22 이전 기록)는 마지막으로 일한 라인에 보여 준다
                LineCode = machines.GetValueOrDefault(code)?.LineCode ?? runs[code].Select(x => x.History).MaxBy(x => x.TrackInDt)?.LineCode,
            }).ToList();

        EquipmentStatus Status(string code)
        {
            var running = runs[code].Where(x => x.History.TrackOutDt == null).OrderBy(x => x.History.TrackInDt).ToList();
            if (machines.GetValueOrDefault(code) is { Fault: { } fault } down)
                return new EquipmentStatus(code, EquipmentState.Down, fault,
                    running.FirstOrDefault().Lot?.LotId, running.FirstOrDefault().Lot?.Qty ?? 0, down.FaultSince);

            // 돌고 있는 Lot 이 있으면 점심이든 정지든 가동이다
            if (running is [var run, ..])
                return new EquipmentStatus(code, EquipmentState.Running, itemNames.GetValueOrDefault(run.Lot.ItemCode),
                    run.Lot.LotId, run.Lot.Qty, run.History.TrackInDt);

            if (calendar.Stops.FirstOrDefault(s => (s.Equipment == null || s.Equipment == code)
                                                   && s.From <= now && now < s.To) is { } stop)
                return new EquipmentStatus(code, EquipmentState.Stopped, stop.Reason, null, 0, stop.From);

            var working = calendar.PlannedRanges(DateOnly.FromDateTime(now), code).Any(r => r.From <= now && now < r.To);
            return new EquipmentStatus(code, working ? EquipmentState.Idle : EquipmentState.Off,
                null, null, 0, runs[code].Max(x => x.History.TrackOutDt));
        }
    }
}
