using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using MiniMes.ApiClient;
using MiniMes.Contracts;
using MiniMes.Core.Users;

namespace MiniMes.Web;

/// <summary>로그인 정보를 암호화된 쿠키에 담고, 화면에서 다시 꺼낸다.</summary>
public static class WebSession
{
    private const string TokenClaim = "api-token";

    public static void AddWebLogin(this IServiceCollection services)
    {
        services.AddScoped<ApiSession>();   // 접속한 사람마다 하나
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
        {
            o.LoginPath = "/login";
            o.AccessDeniedPath = "/denied";             // 로그인은 했지만 권한이 없는 화면
            o.ExpireTimeSpan = TimeSpan.FromHours(8);   // API 토큰과 같은 시간
            o.SlidingExpiration = false;
            o.Cookie.Name = "minimes";
            o.Cookie.HttpOnly = true;                   // 자바스크립트가 읽을 수 없음
            o.Cookie.SameSite = SameSiteMode.Strict;    // 다른 사이트에서 보낸 요청에는 쿠키가 빠짐
        });
        services.AddAuthorization();
        services.AddCascadingAuthenticationState();
    }

    public static Task SignInAsync(HttpContext http, LoginResponse login)
    {
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, login.UserName),
            new Claim(ClaimTypes.Role, login.Role.ToString()),
            new Claim(TokenClaim, login.AccessToken),
        ], CookieAuthenticationDefaults.AuthenticationScheme);
        return http.SignInAsync(new ClaimsPrincipal(identity));
    }

    /// <summary>쿠키의 로그인 정보를 이 접속의 API 호출에 사용한다.</summary>
    public static void Restore(this ApiSession session, ClaimsPrincipal user)
    {
        if (session.IsLoggedIn || user.FindFirstValue(TokenClaim) is not { } token) return;
        Enum.TryParse<UserRole>(user.FindFirstValue(ClaimTypes.Role), out var role);
        session.SignIn(token, user.Identity?.Name ?? "", role);
    }

    /// <summary>로그인 뒤 다른 사이트로 보내는 공격을 막는다.</summary>
    public static string SafeReturnUrl(string? url) =>
        url is ['/', ..] && url is not ['/', '/' or '\\', ..] && !url.Any(char.IsControl) ? url : "/";
}
