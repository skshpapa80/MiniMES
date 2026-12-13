using System.Net;

namespace MiniMes.Shared;

public static class RequireHttps
{
    /// <summary>다른 PC 에서는 HTTPS 로만 접속할 수 있다. (비밀번호가 그대로 전송되는 사고 방지)</summary>
    public static void UseHttpsOutsideThisPc(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (IsAllowed(context))
        {
            await next();
            return;
        }
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync("HTTPS 로 접속하세요.");
    });

    public static bool IsAllowed(HttpContext context) =>
        context.Request.IsHttps
        || context.Connection.RemoteIpAddress is not { } ip
        || IPAddress.IsLoopback(ip);
}
