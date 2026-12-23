using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using MiniMes.Contracts;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Users;
using MiniMes.Infrastructure.Persistence;
using MiniMes.Infrastructure.Repositories;

namespace MiniMes.Api;

/// <summary>화면이 연결해 두는 곳. 서버가 "바뀌었다" 고 알리기만 하고, 화면이 부를 수 있는 기능은 없다.</summary>
public class LiveHub : Hub;

/// <summary>변경을 모아 연결된 모든 화면에 알린다.</summary>
public class LiveNotifier(IHubContext<LiveHub> hub, ILogger<LiveNotifier> logger) : BackgroundService
{
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(300);

    // 자리가 하나뿐인 대기열: 이미 알릴 일이 있으면 더 쌓지 않는다
    private readonly Channel<bool> _pending =
        Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>기다리지 않고, 실패하지도 않는다. 알림 때문에 저장이 늦어지면 안 된다.</summary>
    public void Changed() => _pending.Writer.TryWrite(true);

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        await foreach (var _ in _pending.Reader.ReadAllAsync(stopping))
        {
            try
            {
                await hub.Clients.All.SendAsync(LiveSignal.Changed, stopping);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "변경 알림을 보내지 못했습니다.");
            }
            await Task.Delay(Quiet, stopping);   // 연달아 바뀌면 한 번으로 모은다
        }
    }
}

/// <summary>저장에 성공한 뒤에만 알린다.</summary>
public class NotifyingUnitOfWork(DuplicateAwareUnitOfWork inner, MesDbContext db, LiveNotifier live) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        // 로그인 기록이나 계정 변경은 화면의 숫자를 바꾸지 않는다
        var visible = db.ChangeTracker.Entries().Any(x =>
            x.State != Microsoft.EntityFrameworkCore.EntityState.Unchanged && x.Entity is not (AuditLog or User));
        await inner.SaveChangesAsync(ct);
        if (visible) live.Changed();
    }
}

public static class LiveBoard
{
    public static void AddLiveBoard(this IServiceCollection services)
    {
        services.AddSignalR();
        services.AddSingleton<LiveNotifier>();
        services.AddHostedService(sp => sp.GetRequiredService<LiveNotifier>());
        services.AddScoped<DuplicateAwareUnitOfWork>();
        services.AddScoped<IUnitOfWork, NotifyingUnitOfWork>();
    }

    // 로그인하지 않으면 연결할 수 없고(기본 정책), 토큰이 만료되면 연결도 끊는다
    public static void MapLiveBoard(this WebApplication app) =>
        app.MapHub<LiveHub>(LiveSignal.Url, o => o.CloseOnAuthenticationExpiration = true);
}
