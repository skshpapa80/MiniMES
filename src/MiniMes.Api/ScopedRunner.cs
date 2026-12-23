using Microsoft.EntityFrameworkCore;
using MiniMes.Core.Common;

namespace MiniMes.Api;

/// <summary>작업 하나마다 새 범위(= 새 DbContext)를 열고, 끝나면 닫는다.</summary>
public class ScopedRunner(IServiceScopeFactory scopes)
{
    public async Task<TResult> RunAsync<TService, TResult>(Func<TService, Task<TResult>> work)
        where TService : notnull
    {
        await using var scope = scopes.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<TService>());
    }

    /// <summary>번호 중복이나 동시 저장으로 실패하면, 새 범위에서 처음부터 다시 시도한다.</summary>
    public async Task<TResult> RunWithRetryAsync<TService, TResult>(
        Func<TService, Task<TResult>> work) where TService : notnull => await RetryAsync(() => RunAsync(work));

    public static async Task<TResult> RetryAsync<TResult>(Func<Task<TResult>> attemptOnce, int maxAttempts = 10)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await attemptOnce();
            }
            catch (Exception ex) when (attempt < maxAttempts
                                       && ex is DuplicateKeyException or DbUpdateConcurrencyException)
            {
                // 최신 데이터를 다시 읽어 시도한다
            }
        }
    }
}
