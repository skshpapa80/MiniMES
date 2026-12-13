using Microsoft.EntityFrameworkCore;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Items;
using MiniMes.Core.Lots;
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
            .FirstOrDefaultAsync(x => x.LotId == lotId, ct);

    public async Task<IReadOnlyList<Lot>> ListAsync(CancellationToken ct = default) =>
        await WithHistories().OrderByDescending(x => x.LotId).ToListAsync(ct);

    public async Task<IReadOnlyList<Lot>> ListByOrderAsync(string orderNo, CancellationToken ct = default) =>
        await WithHistories().Where(x => x.OrderNo == orderNo).OrderBy(x => x.LotId).ToListAsync(ct);

    public async Task<IReadOnlyList<Lot>> ListByPeriodAsync(DateTime from, DateTime to, CancellationToken ct = default) =>
        await WithHistories()
            .Where(x => x.Histories.Any(h => h.TrackInDt < to && (h.TrackOutDt == null || h.TrackOutDt >= from)))
            .OrderBy(x => x.LotId)
            .ToListAsync(ct);

    private IQueryable<Lot> WithHistories() =>
        db.Lots.AsNoTracking().Include(x => x.Histories.OrderBy(h => h.OpSeq));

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

public class EfUnitOfWork(MesDbContext db) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
