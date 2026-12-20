using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;

namespace MiniMes.Core.Services;

/// <summary>감사 로그 조회. 쓰기는 각 서비스가 AuditTrail 로 한다.</summary>
public class AuditService(IAuditRepository logs)
{
    public const int MaxRows = 500;

    /// <summary>하루 동안의 기록, 최근 것부터. userId 를 주면 그 사람 것만.</summary>
    public Task<IReadOnlyList<AuditLog>> GetAsync(DateTime date, string? userId)
    {
        var user = string.IsNullOrWhiteSpace(userId) ? null : userId.Trim().ToLowerInvariant();
        return logs.ListAsync(date.Date, date.Date.AddDays(1), user, MaxRows);
    }
}
