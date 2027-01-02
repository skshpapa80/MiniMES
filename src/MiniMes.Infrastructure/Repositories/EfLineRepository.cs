using Microsoft.EntityFrameworkCore;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Equipments;
using MiniMes.Infrastructure.Persistence;

namespace MiniMes.Infrastructure.Repositories;

public class EfLineRepository(MesDbContext db) : ILineRepository
{
    public async Task<Line?> FindAsync(string code, CancellationToken ct = default) =>
        await db.Lines.FirstOrDefaultAsync(x => x.Code == code, ct);

    public async Task<IReadOnlyList<Line>> ListAsync(CancellationToken ct = default) =>
        await db.Lines.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct);

    public async Task AddAsync(Line line, CancellationToken ct = default) => await db.Lines.AddAsync(line, ct);
}
