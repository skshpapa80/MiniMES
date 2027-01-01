using Microsoft.EntityFrameworkCore;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Calendar;
using MiniMes.Core.Items;
using MiniMes.Core.Labels;
using MiniMes.Core.Lots;
using MiniMes.Core.Materials;
using MiniMes.Core.Quality;
using MiniMes.Core.Routes;
using MiniMes.Core.WorkOrders;
using MiniMes.Infrastructure.Persistence;

namespace MiniMes.Infrastructure.Repositories;

// AddAsync 는 DbContext 에 등록만 한다. 실제 저장은 IUnitOfWork.SaveChangesAsync 에서 한 번에.

public class EfItemRepository(MesDbContext db) : IItemRepository
{
    public Task<Item?> FindAsync(string itemCode, CancellationToken ct = default) =>
        db.Items.FirstOrDefaultAsync(x => x.ItemCode == itemCode, ct);

    public async Task<IReadOnlyList<Item>> ListAsync(CancellationToken ct = default) =>
        await db.Items.AsNoTracking().OrderBy(x => x.ItemCode).ToListAsync(ct);

    public async Task AddAsync(Item item, CancellationToken ct = default) => await db.Items.AddAsync(item, ct);
}

public class EfRouteRepository(MesDbContext db) : IRouteRepository
{
    public async Task<IReadOnlyList<string>> ListCodesAsync(CancellationToken ct = default) =>
        await db.RouteSteps.Select(x => x.RouteCode).Distinct().OrderBy(x => x).ToListAsync(ct);

    public async Task AddAsync(RouteStep step, CancellationToken ct = default) =>
        await db.RouteSteps.AddAsync(step, ct);

    public async Task<IReadOnlyList<RouteStep>> GetStepsAsync(string routeCode, CancellationToken ct = default) =>
        await db.RouteSteps.AsNoTracking()
            .Where(x => x.RouteCode == routeCode)
            .OrderBy(x => x.OpSeq)
            .ToListAsync(ct);
}

public class EfWorkOrderRepository(MesDbContext db) : IWorkOrderRepository
{
    public Task<WorkOrder?> FindAsync(string orderNo, CancellationToken ct = default) =>
        db.WorkOrders.FirstOrDefaultAsync(x => x.OrderNo == orderNo, ct);

    public async Task<IReadOnlyList<WorkOrder>> ListAsync(CancellationToken ct = default) =>
        await db.WorkOrders.AsNoTracking().OrderByDescending(x => x.OrderNo).ToListAsync(ct);

    public async Task<int> NextSequenceAsync(DateTime date, CancellationToken ct = default)
    {
        var prefix = WorkOrderNo.Prefix(date);
        var last = await db.WorkOrders
            .Where(x => x.OrderNo.StartsWith(prefix))
            .MaxAsync(x => (string?)x.OrderNo, ct);
        return last == null ? 1 : int.Parse(last[prefix.Length..]) + 1;
    }

    public async Task<IReadOnlyList<WorkOrder>> ListByStateAsync(WorkOrderState state, CancellationToken ct = default) =>
        await db.WorkOrders.AsNoTracking().Where(x => x.State == state).OrderBy(x => x.OrderNo).ToListAsync(ct);

    public async Task AddAsync(WorkOrder order, CancellationToken ct = default) =>
        await db.WorkOrders.AddAsync(order, ct);
}

public class EfLotRepository(MesDbContext db) : ILotRepository
{
    public Task<Lot?> FindAsync(string lotId, CancellationToken ct = default) =>
        db.Lots
            .Include(x => x.Histories.OrderBy(h => h.OpSeq))
            .Include(x => x.Materials.OrderBy(m => m.Id))
            .Include(x => x.Defects.OrderBy(d => d.Id))
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.LotId == lotId, ct);

    public async Task<IReadOnlyList<Lot>> ListAsync(CancellationToken ct = default) =>
        await WithHistories().OrderByDescending(x => x.LotId).ToListAsync(ct);

    public async Task<IReadOnlyList<Lot>> ListByOrderAsync(string orderNo, CancellationToken ct = default) =>
        await WithHistories().Where(x => x.OrderNo == orderNo).OrderBy(x => x.LotId).ToListAsync(ct);

    public async Task<IReadOnlyList<Lot>> ListUnfinishedAsync(CancellationToken ct = default) =>
        await db.Lots.AsNoTracking().Where(x => x.Status != LotStatus.Finished).ToListAsync(ct);

    public async Task<IReadOnlyList<Lot>> ListByPeriodAsync(DateTime from, DateTime to, CancellationToken ct = default) =>
        await WithHistories()
            .Where(x => x.Histories.Any(h => h.TrackInDt < to && (h.TrackOutDt == null || h.TrackOutDt >= from)))
            .OrderBy(x => x.LotId)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Lot>> ListByMaterialAsync(string materialLotId, CancellationToken ct = default) =>
        await WithHistories().Where(x => x.Materials.Any(m => m.MaterialLotId == materialLotId))
            .OrderBy(x => x.LotId).ToListAsync(ct);

    private IQueryable<Lot> WithHistories() =>
        db.Lots.AsNoTracking()
            .Include(x => x.Histories.OrderBy(h => h.OpSeq))
            .Include(x => x.Materials.OrderBy(m => m.Id))
            .Include(x => x.Defects.OrderBy(d => d.Id))
            .AsSplitQuery();

    public async Task<int> NextSequenceAsync(DateTime date, string lineCode, CancellationToken ct = default)
    {
        var prefix = $"L{date:yyMMdd}-{lineCode.ToUpperInvariant()}-";
        var last = await db.Lots
            .Where(x => x.LotId.StartsWith(prefix))
            .MaxAsync(x => (string?)x.LotId, ct);
        return last == null ? 1 : int.Parse(last[prefix.Length..]) + 1;
    }

    public async Task AddAsync(Lot lot, CancellationToken ct = default) => await db.Lots.AddAsync(lot, ct);
}

public class EfBomRepository(MesDbContext db) : IBomRepository
{
    public async Task<IReadOnlyList<BomLine>> ListAsync(string parentCode, CancellationToken ct = default) =>
        await db.BomLines.AsNoTracking().Where(x => x.ParentCode == parentCode)
            .OrderBy(x => x.OpSeq).ThenBy(x => x.ChildCode).ToListAsync(ct);

    public Task<BomLine?> FindAsync(string parentCode, int opSeq, string childCode, CancellationToken ct = default) =>
        db.BomLines.FirstOrDefaultAsync(x => x.ParentCode == parentCode && x.OpSeq == opSeq && x.ChildCode == childCode, ct);

    public async Task AddAsync(BomLine line, CancellationToken ct = default) => await db.BomLines.AddAsync(line, ct);
    public void Remove(BomLine line) => db.BomLines.Remove(line);
}

public class EfMaterialLotRepository(MesDbContext db) : IMaterialLotRepository
{
    public Task<MaterialLot?> FindAsync(string materialLotId, CancellationToken ct = default) =>
        db.MaterialLots.FirstOrDefaultAsync(x => x.MaterialLotId == materialLotId, ct);

    public async Task<IReadOnlyList<MaterialLot>> ListAsync(string? itemCode, CancellationToken ct = default) =>
        await db.MaterialLots.AsNoTracking().Where(x => itemCode == null || x.ItemCode == itemCode)
            .OrderByDescending(x => x.MaterialLotId).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<string, long>> GetStockAsync(CancellationToken ct = default) =>
        await db.MaterialLots.Where(x => x.RemainingQty > 0).GroupBy(x => x.ItemCode)
            .Select(x => new { x.Key, Qty = x.Sum(m => (long)m.RemainingQty) })
            .ToDictionaryAsync(x => x.Key, x => x.Qty, ct);

    public async Task<int> NextSequenceAsync(DateTime date, CancellationToken ct = default)
    {
        var prefix = $"M{date:yyMMdd}-";
        var last = await db.MaterialLots.Where(x => x.MaterialLotId.StartsWith(prefix))
            .MaxAsync(x => (string?)x.MaterialLotId, ct);
        return last == null ? 1 : int.Parse(last[prefix.Length..]) + 1;
    }

    public async Task AddAsync(MaterialLot lot, CancellationToken ct = default) => await db.MaterialLots.AddAsync(lot, ct);
}

public class EfLabelRepository(MesDbContext db) : ILabelRepository
{
    public Task<int> CountAsync(string code, CancellationToken ct = default) =>
        db.LabelIssues.CountAsync(x => x.Code == code, ct);

    public async Task AddAsync(LabelIssue issue, CancellationToken ct = default) => await db.LabelIssues.AddAsync(issue, ct);
}

public class EfDefectCodeRepository(MesDbContext db) : IDefectCodeRepository
{
    public Task<DefectCode?> FindAsync(string code, CancellationToken ct = default) =>
        db.DefectCodes.FirstOrDefaultAsync(x => x.Code == code, ct);

    public async Task<IReadOnlyList<DefectCode>> ListAsync(CancellationToken ct = default) =>
        await db.DefectCodes.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct);

    public async Task AddAsync(DefectCode code, CancellationToken ct = default) => await db.DefectCodes.AddAsync(code, ct);
}

public class EfCalendarRepository(MesDbContext db) : ICalendarRepository
{
    public async Task<WorkCalendar> GetAsync(CancellationToken ct = default) => new(
        await db.WorkPatterns.AsNoTracking().OrderBy(x => x.Day).ToListAsync(ct),
        await db.WorkBreaks.AsNoTracking().OrderBy(x => x.Start).ToListAsync(ct),
        await db.SpecialDays.AsNoTracking().OrderBy(x => x.Date).ToListAsync(ct),
        await db.PlannedStops.AsNoTracking().OrderBy(x => x.From).ToListAsync(ct));

    public Task<WorkPattern?> FindPatternAsync(DayOfWeek day, CancellationToken ct = default) =>
        db.WorkPatterns.FirstOrDefaultAsync(x => x.Day == day, ct);
    public Task<WorkBreak?> FindBreakAsync(int id, CancellationToken ct = default) =>
        db.WorkBreaks.FirstOrDefaultAsync(x => x.Id == id, ct);
    public Task<SpecialDay?> FindSpecialDayAsync(DateOnly date, CancellationToken ct = default) =>
        db.SpecialDays.FirstOrDefaultAsync(x => x.Date == date, ct);
    public Task<PlannedStop?> FindStopAsync(int id, CancellationToken ct = default) =>
        db.PlannedStops.FirstOrDefaultAsync(x => x.Id == id, ct);

    public async Task AddAsync(WorkBreak item, CancellationToken ct = default) => await db.WorkBreaks.AddAsync(item, ct);
    public async Task AddAsync(SpecialDay day, CancellationToken ct = default) => await db.SpecialDays.AddAsync(day, ct);
    public async Task AddAsync(PlannedStop stop, CancellationToken ct = default) => await db.PlannedStops.AddAsync(stop, ct);

    public void Remove(WorkBreak item) => db.WorkBreaks.Remove(item);
    public void Remove(SpecialDay day) => db.SpecialDays.Remove(day);
    public void Remove(PlannedStop stop) => db.PlannedStops.Remove(stop);
}

public class EfUnitOfWork(MesDbContext db) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
