using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniMes.Core.Common;

namespace MiniMes.Api;

/// <summary>예외를 알맞은 HTTP 상태 코드와 안내 문구로 바꾼다.</summary>
public class MesExceptionHandler(IProblemDetailsService problems, ILogger<MesExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, detail) = exception switch
        {
            DomainException => (400, exception.Message),
            BadHttpRequestException bad => (bad.StatusCode, "요청 형식이 올바르지 않습니다."),
            LoginFailedException => (401, exception.Message),
            DuplicateKeyException => (409, exception.Message),
            DbUpdateConcurrencyException => (409, "다른 단말에서 먼저 변경했습니다. 최신 내용을 확인하세요."),
            _ => (500, "서버에서 오류가 발생했습니다. 관리자에게 문의하세요."),
        };

        // 내부 오류 내용은 로그에만 남기고 밖으로 보내지 않는다.
        if (status == 500) logger.LogError(exception, "처리하지 못한 오류");

        context.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails { Status = status, Detail = detail },
        });
    }
}
