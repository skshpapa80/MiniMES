using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.AspNetCore.SignalR.Client;
using MiniMes.Contracts;

namespace MiniMes.ApiClient;

/// <summary>실시간 연결 설정. Configure 는 테스트에서 메모리 서버에 연결할 때 쓴다.</summary>
public record LiveOptions(Uri Server, Action<HttpConnectionOptions>? Configure = null)
{
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(3);
}

/// <summary>서버의 변경 알림을 받는다. 끊어지면 다시 연결될 때까지 계속 시도한다.</summary>
public sealed class LiveUpdates(LiveOptions options, ApiSession session) : IDisposable
{
    private CancellationTokenSource? _running;
    private bool _disposed;

    /// <summary>지금 연결되어 있다.</summary>
    public bool IsLive { get; private set; }

    /// <summary>다시 읽을 때가 됐다: 서버에서 바뀌었거나, 연결되었거나, 끊어졌다. (화면 스레드가 아닐 수 있음)</summary>
    public event Func<Task>? Changed;

    public void Start()
    {
        if (_disposed || _running != null) return;
        _running = new CancellationTokenSource();
        _ = RunAsync(_running.Token);
    }

    public void Stop()
    {
        _running?.Cancel();
        _running = null;
        IsLive = false;
    }

    public void Dispose()
    {
        _disposed = true;
        Changed = null;
        Stop();
    }

    private async Task RunAsync(CancellationToken stop)
    {
        try
        {
            while (true)
            {
                await ConnectAsync(stop);
                await Task.Delay(options.RetryDelay, stop);
            }
        }
        catch (OperationCanceledException) { /* 화면을 닫음 */ }
    }

    /// <summary>연결해서 끊어질 때까지 기다린다. 첫 연결과 재연결이 같은 길을 지난다.</summary>
    private async Task ConnectAsync(CancellationToken stop)
    {
        await using var hub = new HubConnectionBuilder().WithUrl(new Uri(options.Server, LiveSignal.Url), o =>
        {
            o.AccessTokenProvider = () => Task.FromResult(session.Token);   // 주소가 아니라 헤더로 보낸다
            options.Configure?.Invoke(o);
        }).Build();
        var closed = new TaskCompletionSource();
        hub.Closed += _ => { closed.TrySetResult(); return Task.CompletedTask; };
        hub.On(LiveSignal.Changed, () => stop.IsCancellationRequested ? Task.CompletedTask : RaiseAsync());   // 멈춘 뒤 도착한 알림은 버린다

        try
        {
            await hub.StartAsync(stop);
        }
        catch (Exception) when (!stop.IsCancellationRequested)
        {
            return;   // 서버가 꺼져 있거나 로그인이 만료됨 — 잠시 뒤 다시 시도
        }

        await SetLiveAsync(true, stop);    // 끊어진 동안 놓친 알림이 있을 수 있으니 다시 읽는다
        await closed.Task.WaitAsync(stop);
        await SetLiveAsync(false, stop);
    }

    private Task SetLiveAsync(bool live, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        IsLive = live;
        return RaiseAsync();
    }

    private Task RaiseAsync() => Changed?.Invoke() ?? Task.CompletedTask;
}
