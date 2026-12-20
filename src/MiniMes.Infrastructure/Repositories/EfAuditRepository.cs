using Microsoft.EntityFrameworkCore;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Infrastructure.Persistence;

namespace MiniMes.Infrastructure.Repositories;

// 감사 로그는 추가와 조회만 있다. 고치거나 지우는 메서드는 만들지 않는다.
public class EfAuditRepository(MesDbContext db) : IAuditRepository
{
    public async Task AddAsync(AuditLog log, CancellationToken ct = default) => await db.AuditLogs.AddAsync(log, ct);

    public async Task<IReadOnlyList<AuditLog>> ListAsync(
        DateTime from, DateTime to, string? userId, int max, CancellationToken ct = default) =>
        await db.AuditLogs.AsNoTracking()
            .Where(x => x.At >= from && x.At < to && (userId == null || x.UserId == userId))
            .OrderByDescending(x => x.Id)
            .Take(max)
            .ToListAsync(ct);
}
