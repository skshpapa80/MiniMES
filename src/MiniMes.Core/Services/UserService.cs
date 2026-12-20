using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Common;
using MiniMes.Core.Users;

namespace MiniMes.Core.Services;

/// <summary>로그인과 사용자 관리.</summary>
public class UserService(
    IUserRepository users, IPasswordHasher hasher, AuditTrail audit, IUnitOfWork unitOfWork, TimeProvider clock)
{
    // 없는 아이디도 같은 시간이 걸리도록 검사에 쓰는 가짜 해시
    private static string? _dummyHash;

    private DateTime Now => clock.GetLocalNow().DateTime;

    public async Task<User> LoginAsync(string userId, string password)
    {
        var user = await users.FindAsync(Normalize(userId));
        var hash = user?.PasswordHash ?? (_dummyHash ??= hasher.Hash("dummy-password"));
        var correct = password.Length <= 128 && hasher.Verify(hash, password);

        // 없는 아이디 · 잠김 · 차단은 기록하지 않는다.
        // 여기서만 DB 에 쓰면 응답 시간이 달라져 아이디가 있는지 알려 주게 된다.
        if (user is not { IsActive: true } || user.IsLocked(Now)) throw new LoginFailedException();
        if (!correct)
        {
            user.RecordFailure(Now);
            await audit.WriteAsync(AuditAction.LoginFailed, user.UserId,
                user.IsLocked(Now) ? "비밀번호 오류, 5분 잠금" : $"비밀번호 오류 {user.FailedCount}회", user.UserId);
            await unitOfWork.SaveChangesAsync();
            throw new LoginFailedException();
        }

        user.RecordSuccess();
        await audit.WriteAsync(AuditAction.LoginSucceeded, user.UserId, userId: user.UserId);
        await unitOfWork.SaveChangesAsync();
        return user;
    }

    /// <summary>발급한 로그인이 아직 유효한지 확인한다.</summary>
    public async Task<bool> IsValidAsync(string? userId, string? stamp, string? role) =>
        userId != null && await users.FindAsync(userId) is { IsActive: true } user
        && user.Stamp == stamp && user.Role.ToString() == role;

    public async Task<User> AddAsync(string userId, string userName, UserRole role, string password)
    {
        var id = Normalize(userId);
        if (id.Length is < 3 or > 30 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
            throw new DomainException("아이디는 영문·숫자·.-_ 로 3~30자여야 합니다.");
        if (string.IsNullOrWhiteSpace(userName) || userName.Trim().Length > 50)
            throw new DomainException("이름은 1~50자로 입력하세요.");
        if (await users.FindAsync(id) != null) throw new DomainException($"이미 있는 아이디입니다: {id}");

        var user = new User { UserId = id, UserName = userName.Trim(), Role = role };
        user.ChangePassword(hasher.Hash(CheckPassword(password)));
        await users.AddAsync(user);
        await audit.WriteAsync(AuditAction.UserAdded, id, role.ToString());
        await unitOfWork.SaveChangesAsync();
        return user;
    }

    public async Task ChangePasswordAsync(string userId, string password)
    {
        var user = await GetAsync(userId);
        user.ChangePassword(hasher.Hash(CheckPassword(password)));
        await audit.WriteAsync(AuditAction.PasswordChanged, user.UserId);   // 비밀번호는 기록하지 않는다
        await unitOfWork.SaveChangesAsync();
    }

    public async Task DisableAsync(string userId)
    {
        var user = await GetAsync(userId);
        user.Disable();
        await audit.WriteAsync(AuditAction.UserDisabled, user.UserId);
        await unitOfWork.SaveChangesAsync();
    }

    private async Task<User> GetAsync(string userId) =>
        await users.FindAsync(Normalize(userId)) ?? throw new DomainException($"없는 아이디입니다: {userId}");

    private static string Normalize(string userId) => userId.Trim().ToLowerInvariant();

    private static string CheckPassword(string password) => password.Length is >= 10 and <= 128
        ? password
        : throw new DomainException("비밀번호는 10자 이상 128자 이하여야 합니다.");
}
