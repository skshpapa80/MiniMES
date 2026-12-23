using Microsoft.EntityFrameworkCore;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Equipments;
using MiniMes.Infrastructure.Persistence;

namespace MiniMes.Infrastructure.Repositories;

public class EfEquipmentRepository(MesDbContext db) : IEquipmentRepository
{
    public async Task<Equipment?> FindAsync(string code, CancellationToken ct = default) =>
        await db.Equipments.FirstOrDefaultAsync(x => x.Code == code, ct);

    public async Task<IReadOnlyList<Equipment>> ListAsync(CancellationToken ct = default) =>
        await db.Equipments.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct);

    public Task<EquipmentEvent?> FindEventAsync(string code, Guid messageId, CancellationToken ct = default) =>
        db.EquipmentEvents.AsNoTracking().FirstOrDefaultAsync(x => x.EquipmentCode == code && x.MessageId == messageId, ct);

    public async Task<IReadOnlyList<EquipmentEvent>> ListEventsAsync(int max, CancellationToken ct = default) =>
        await db.EquipmentEvents.AsNoTracking().OrderByDescending(x => x.ReceivedAt).Take(max).ToListAsync(ct);

    public async Task<IReadOnlyList<EquipmentEvent>> ListFaultEventsAsync(DateTime from, DateTime to, CancellationToken ct = default) =>
        await db.EquipmentEvents.AsNoTracking()
            .Where(x => x.At >= from && x.At < to && x.Error == null
                        && (x.Type == EquipmentEventType.Fault || x.Type == EquipmentEventType.Clear))
            .ToListAsync(ct);

    public async Task AddAsync(Equipment equipment, CancellationToken ct = default) =>
        await db.Equipments.AddAsync(equipment, ct);

    public async Task AddAsync(EquipmentEvent item, CancellationToken ct = default) =>
        await db.EquipmentEvents.AddAsync(item, ct);
}
