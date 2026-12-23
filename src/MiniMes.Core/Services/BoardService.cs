using MiniMes.Core.Abstractions;
using MiniMes.Core.Calendar;
using MiniMes.Core.Lots;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Core.Services;

public enum EquipmentState
{
    Running,  // 가동
    Idle,     // 대기 — 일할 시간인데 Lot 이 없음
    Stopped,  // 계획 정지
    Off,      // 휴식 또는 근무 시간 밖
}

/// <summary>설비 한 대의 지금. Since 는 가동이면 투입 시각, 대기면 마지막 완료 시각.</summary>
public record EquipmentStatus(string Code, EquipmentState State, string? Detail, string? LotId, int Qty, DateTime? Since);

public record BoardOrder(string OrderNo, string ItemName, int GoalQty, int GoodQty, int DefectQty)
{
    public double Progress => GoalQty == 0 ? 0 : Math.Min(1, (double)GoodQty / GoalQty);
}

/// <summary>현황판 한 장에 필요한 모든 것</summary>
public record BoardData(DashboardData Today, IReadOnlyList<EquipmentStatus> Equipments, IReadOnlyList<BoardOrder> Orders);

/// <summary>현장 TV 에 띄울 지금 상태 (EP15)</summary>
public class BoardService(DashboardService dashboard, ILotRepository lots, IWorkOrderRepository orders,
    IItemRepository items, ICalendarRepository calendars, TimeProvider clock)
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
            StatusOf(recent, await calendars.GetAsync(), names, now),
            open.Select(x => new BoardOrder(x.OrderNo, names.GetValueOrDefault(x.ItemCode, x.ItemCode),
                x.GoalQty, x.GoodQty, x.DefectQty)).ToList());
    }

    public static IReadOnlyList<EquipmentStatus> StatusOf(IReadOnlyList<Lot> recent, WorkCalendar calendar,
        IReadOnlyDictionary<string, string> itemNames, DateTime now)
    {
        var runs = recent.SelectMany(lot => lot.Histories.Select(h => (Lot: lot, History: h)))
            .Where(x => x.History.EquipmentCode != null).ToList();
        return runs.GroupBy(x => x.History.EquipmentCode!).OrderBy(g => g.Min(x => x.History.OpSeq)).ThenBy(g => g.Key)
            .Select(g =>
            {
                // 돌고 있는 Lot 이 있으면 점심이든 정지든 가동이다
                var running = g.Where(x => x.History.TrackOutDt == null).OrderBy(x => x.History.TrackInDt).ToList();
                if (running is [var run, ..])
                    return new EquipmentStatus(g.Key, EquipmentState.Running, itemNames.GetValueOrDefault(run.Lot.ItemCode),
                        run.Lot.LotId, run.Lot.Qty, run.History.TrackInDt);

                if (calendar.Stops.FirstOrDefault(s => (s.Equipment == null || s.Equipment == g.Key)
                                                       && s.From <= now && now < s.To) is { } stop)
                    return new EquipmentStatus(g.Key, EquipmentState.Stopped, stop.Reason, null, 0, stop.From);

                var working = calendar.PlannedRanges(DateOnly.FromDateTime(now), g.Key).Any(r => r.From <= now && now < r.To);
                return new EquipmentStatus(g.Key, working ? EquipmentState.Idle : EquipmentState.Off,
                    null, null, 0, g.Max(x => x.History.TrackOutDt));
            }).ToList();
    }
}
