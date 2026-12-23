using MiniMes.Core.Abstractions;

namespace MiniMes.Core.Audit;

/// <summary>
/// 변경과 같은 저장(SaveChanges)에 기록을 넣는다.
/// 변경이 실패하면 기록도 남지 않고, 기록 없이 변경만 저장되는 일도 없다.
/// </summary>
public class AuditTrail(IAuditRepository logs, ICurrentUser currentUser, TimeProvider clock)
{
    /// <summary>로그인 없이 서버 PC 에서 직접 실행한 작업 (관리 명령)</summary>
    public const string Server = "(server)";

    /// <summary>지금 요청한 사람</summary>
    public string UserId => currentUser.UserId ?? Server;

    public Task WriteAsync(AuditAction action, string target, string? detail = null, string? userId = null) =>
        logs.AddAsync(new AuditLog
        {
            At = clock.GetLocalNow().DateTime,
            UserId = userId ?? UserId,
            Action = action,
            Target = target,
            Detail = AuditLog.Shorten(detail),
        });
}
