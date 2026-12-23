using Microsoft.AspNetCore.Components;
using MiniMes.ApiClient;

namespace MiniMes.Web;

/// <summary>서버에서 바뀌면 바로 다시 읽는 화면 (대시보드, 현황판)</summary>
public abstract class LivePage : MesPage, IDisposable
{
    private const int SlowTicks = 6;   // 연결되어 있으면 10초 × 6 = 1분마다
    private readonly CancellationTokenSource _closed = new();

    [Inject] protected LiveUpdates Live { get; set; } = null!;
    [Inject] protected TimeProvider Clock { get; set; } = null!;

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();
        if (_closed.IsCancellationRequested) return;   // 읽는 사이 화면을 닫음
        Live.Changed += ReloadAsync;
        Live.Start();
        _ = PollAsync();
    }

    protected Task ReloadAsync() => InvokeAsync(async () =>
    {
        await TryAsync(LoadAsync);
        StateHasChanged();
    });

    /// <summary>
    /// 연결이 끊어지면 10초마다 직접 확인한다.
    /// 연결되어 있어도 가동률은 시간이 흐르면 바뀌므로 1분마다 다시 읽는다.
    /// </summary>
    private async Task PollAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10), Clock);
        try
        {
            for (var tick = 1; await timer.WaitForNextTickAsync(_closed.Token); tick++)
                if (!Live.IsLive || tick % SlowTicks == 0) await ReloadAsync();
        }
        catch (OperationCanceledException) { /* 화면을 닫음 */ }
    }

    public void Dispose()
    {
        Live.Dispose();
        _closed.Cancel();
        _closed.Dispose();
        GC.SuppressFinalize(this);
    }
}
