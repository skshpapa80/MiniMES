namespace MiniMes.Core.Users;

public enum UserRole
{
    Operator, // 작업자: 조회, 공정 투입·완료
    Manager,  // 관리자: 기준정보, 작업지시, Lot 생성까지
}

/// <summary>사용자 (TB_USER). 비밀번호는 해시만 저장한다.</summary>
public class User
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan LockTime = TimeSpan.FromMinutes(5);

    public required string UserId { get; init; }   // PK, 소문자
    public required string UserName { get; set; }
    public required UserRole Role { get; set; }
    public string PasswordHash { get; private set; } = "";
    public string Stamp { get; private set; } = "";  // 바뀌면 이미 발급한 로그인이 모두 무효
    public bool IsActive { get; private set; } = true;
    public int FailedCount { get; private set; }
    public DateTime? LockedUntil { get; private set; }

    public bool IsLocked(DateTime now) => LockedUntil > now;

    public void ChangePassword(string hash)
    {
        PasswordHash = hash;
        Stamp = Guid.NewGuid().ToString("N");
        FailedCount = 0;
        LockedUntil = null;
    }

    public void Disable()
    {
        IsActive = false;
        Stamp = Guid.NewGuid().ToString("N");
    }

    public void RecordFailure(DateTime now)
    {
        FailedCount++;
        if (FailedCount < MaxFailures) return;
        LockedUntil = now + LockTime;
        FailedCount = 0;
    }

    public void RecordSuccess()
    {
        FailedCount = 0;
        LockedUntil = null;
    }
}
