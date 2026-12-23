using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using MiniMes.Contracts;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Services;
using MiniMes.Core.Users;

namespace MiniMes.Api;

public static class Auth
{
    public const string ManagerOnly = "ManagerOnly";
    private const string StampClaim = "stamp";
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);   // 한 근무조

    public static void AddMesAuth(this IServiceCollection services)
    {
        services.AddSingleton<IPasswordHasher, AspPasswordHasher>();
        services.AddScoped<UserService>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<AuditTrail>();
        services.AddAuthentication(BearerTokenDefaults.AuthenticationScheme).AddBearerToken();
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser().Build())   // 따로 정하지 않은 주소는 모두 로그인 필요
            .AddPolicy(ManagerOnly, p => p.RequireRole(nameof(UserRole.Manager)));
    }

    public static void UseMesAuth(this WebApplication app)
    {
        app.UseAuthentication();

        // 토큰이 남아 있어도 계정이 차단되거나 비밀번호가 바뀌면 바로 막는다.
        app.Use(async (context, next) =>
        {
            var user = context.User;
            if (user.Identity?.IsAuthenticated == true)
            {
                var service = context.RequestServices.GetRequiredService<UserService>();
                if (!await service.IsValidAsync(user.FindFirstValue(ClaimTypes.NameIdentifier),
                        user.FindFirstValue(StampClaim), user.FindFirstValue(ClaimTypes.Role)))
                    context.User = new ClaimsPrincipal(new ClaimsIdentity());
            }
            await next();
        });
        app.UseAuthorization();
    }

    public static void MapLogin(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/login", async (LoginRequest r, ScopedRunner run,
            IOptionsMonitor<BearerTokenOptions> options, TimeProvider clock) =>
        {
            var user = await run.RunWithRetryAsync<UserService, User>(s => s.LoginAsync(r.UserId, r.Password));
            return new LoginResponse(CreateToken(user, options, clock), user.UserId, user.UserName, user.Role);
        }).AllowAnonymous();

    private static string CreateToken(User user, IOptionsMonitor<BearerTokenOptions> options, TimeProvider clock)
    {
        const string scheme = BearerTokenDefaults.AuthenticationScheme;
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.UserId),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim(StampClaim, user.Stamp),
        ], scheme);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity),
            new AuthenticationProperties { ExpiresUtc = clock.GetUtcNow() + Lifetime }, $"{scheme}:AccessToken");
        return options.Get(scheme).BearerTokenProtector.Protect(ticket);   // 서버 키로 암호화
    }

    /// <summary>설비의 신호면 설비, 아니면 토큰에 담긴 아이디. 위의 검사를 통과한 요청에만 값이 있다.</summary>
    private sealed class HttpCurrentUser(IHttpContextAccessor accessor, EquipmentIdentity equipment) : ICurrentUser
    {
        public string? UserId => equipment.UserId ?? accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
    }

    /// <summary>ASP.NET Core 의 비밀번호 해시(PBKDF2)를 사용한다.</summary>
    private sealed class AspPasswordHasher : IPasswordHasher
    {
        private static readonly object Owner = new();
        private readonly PasswordHasher<object> _hasher = new();

        public string Hash(string password) => _hasher.HashPassword(Owner, password);

        public bool Verify(string hash, string password) =>
            _hasher.VerifyHashedPassword(Owner, hash, password) != PasswordVerificationResult.Failed;
    }
}
