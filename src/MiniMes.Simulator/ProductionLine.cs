using System.Threading.Channels;
using MiniMes.Core.Equipments;
using MiniMes.Core.Quality;

namespace MiniMes.Simulator;

/// <summary>설비를 순서대로 이은 라인. Lot 을 넣으면 공정을 차례로 지나간다.</summary>
public sealed class ProductionLine(IReadOnlyList<EquipmentClient> equipments, TimeSpan cycle, double defectRate,
    Random random, Action<string> log)
{
    private sealed record Work(string LotId, int Qty);

    private readonly Channel<Work>[] _queues = [.. equipments.Select(_ => Channel.CreateUnbounded<Work>())];
    private readonly TaskCompletionSource?[] _faults = new TaskCompletionSource?[equipments.Count];

    public void Put(string lotId, int qty) => _queues[0].Writer.TryWrite(new(lotId, qty));

    public Task RunAsync(CancellationToken stop) =>
        Task.WhenAll(equipments.Select((e, i) => Task.WhenAll(e.RunAsync(stop), WorkAsync(i, stop))));

    /// <summary>고장: 해제할 때까지 이 설비의 작업이 끝나지 않는다.</summary>
    public async Task FaultAsync(string code, string detail)
    {
        if (IndexOf(code) is not (>= 0 and var i) || _faults[i] != null) return;
        _faults[i] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await SendAsync(equipments[i], new(Guid.NewGuid(), EquipmentEventType.Fault, DateTimeOffset.Now, Detail: detail));
    }

    public async Task ClearAsync(string code)
    {
        if (IndexOf(code) is not (>= 0 and var i) || _faults[i] is not { } fault) return;
        await SendAsync(equipments[i], new(Guid.NewGuid(), EquipmentEventType.Clear, DateTimeOffset.Now));
        _faults[i] = null;
        fault.SetResult();
    }

    private async Task WorkAsync(int i, CancellationToken stop)
    {
        try
        {
            await foreach (var work in _queues[i].Reader.ReadAllAsync(stop))
            {
                var e = equipments[i];
                if (!await SendAsync(e, new(Guid.NewGuid(), EquipmentEventType.Start, DateTimeOffset.Now, work.LotId))) continue;
                await Task.Delay(cycle, stop);
                while (_faults[i] is { } fault) await fault.Task.WaitAsync(stop);

                var defect = Enumerable.Range(0, work.Qty).Count(_ => random.NextDouble() < defectRate);
                IReadOnlyList<DefectCount> defects = defect == 0 ? [] : [new("SOLDER", defect)];
                if (!await SendAsync(e, new(Guid.NewGuid(), EquipmentEventType.Finish, DateTimeOffset.Now, work.LotId, defects))) continue;

                // 완료를 MES 가 받은 뒤에 다음 설비로 넘긴다. 먼저 넘기면 투입이 완료보다 먼저 도착할 수 있다.
                if (i + 1 < equipments.Count && work.Qty > defect)
                    _queues[i + 1].Writer.TryWrite(new(work.LotId, work.Qty - defect));
            }
        }
        catch (OperationCanceledException) { /* 종료 */ }
    }

    private async Task<bool> SendAsync(EquipmentClient e, EquipmentMessage m)
    {
        var error = await e.ReportAsync(m);
        log($"{e.Code} {m.Type} {m.LotId}{m.Detail} {(error == null ? "→ 처리됨" : "→ 거절: " + error)}");
        return error == null;
    }

    private int IndexOf(string code) =>
        equipments.ToList().FindIndex(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
}
