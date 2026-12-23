using System.Text.Json;
using System.Threading.Channels;
using MiniMes.Contracts;
using MiniMes.Core.Equipments;
using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Protocol;

namespace MiniMes.Simulator;

/// <summary>설비 한 대의 통신. 서버가 받았다고 답할 때까지 보관했다가 같은 Id 로 다시 보낸다.</summary>
public sealed class EquipmentClient(Uri server, string code, string key, Action<string>? log = null) : IDisposable
{
    private sealed record Pending(EquipmentMessage Message, TaskCompletionSource<string?> Done);

    private readonly Channel<Pending> _outbox = Channel.CreateUnbounded<Pending>();
    private readonly IMqttClient _mqtt = new MqttClientFactory().CreateMqttClient();

    public string Code => code;
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>보낼 메시지를 넣는다. 서버가 처리하면 null, 거절하면 이유가 돌아온다.</summary>
    public Task<string?> ReportAsync(EquipmentMessage message)
    {
        var pending = new Pending(message, new(TaskCreationOptions.RunContinuationsAsynchronously));
        _outbox.Writer.TryWrite(pending);
        return pending.Done.Task;
    }

    /// <summary>연결하고, 끊어지면 다시 연결한다. 키가 틀리면 멈춘다.</summary>
    public async Task RunAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                if (!await ConnectAsync(stop)) return;
                await SendAllAsync(stop);
            }
            catch (Exception ex) when (!stop.IsCancellationRequested)
            {
                log?.Invoke($"{code} 연결 끊김, 보관 {_outbox.Reader.Count}건 ({ex.GetType().Name})");
            }
            catch (OperationCanceledException) { return; }
            await Task.Delay(RetryDelay, stop).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task<bool> ConnectAsync(CancellationToken stop)
    {
        var address = new UriBuilder(server) { Scheme = server.Scheme == "https" ? "wss" : "ws", Path = "/mqtt" }.Uri;
        var result = await _mqtt.ConnectAsync(new MqttClientOptionsBuilder()
            .WithProtocolVersion(MqttProtocolVersion.V500)
            .WithWebSocketServer(o => o.WithUri(address.ToString()))
            .WithClientId(code)
            .WithCredentials(code, key)
            .WithKeepAlivePeriod(TimeSpan.FromSeconds(5))   // 케이블이 빠져도 서버가 곧 알아챈다
            .WithTimeout(TimeSpan.FromSeconds(10))
            .Build(), stop);
        if (result.ResultCode == MqttClientConnectResultCode.Success)
        {
            log?.Invoke($"{code} 연결됨");
            return true;
        }
        log?.Invoke($"{code} 연결 거부: 설비 코드와 키를 확인하세요.");
        return false;
    }

    private async Task SendAllAsync(CancellationToken stop)
    {
        while (true)
        {
            while (_outbox.Reader.TryPeek(out var item))   // 답을 받기 전에는 꺼내지 않는다
            {
                var ack = await _mqtt.PublishAsync(new MqttApplicationMessageBuilder()
                    .WithTopic(EquipmentMessage.TopicOf(code))
                    .WithPayload(JsonSerializer.SerializeToUtf8Bytes(item.Message, MesJson.Options))
                    .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                    .Build(), stop);
                _outbox.Reader.TryRead(out _);
                item.Done.TrySetResult(ack.IsSuccess ? null : ack.ReasonString ?? ack.ReasonCode.ToString());
            }
            if (!_mqtt.IsConnected) throw new IOException("끊어짐");

            // 새 메시지를 기다리되, 1초마다 연결을 확인한다
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop);
            wait.CancelAfter(TimeSpan.FromSeconds(1));
            try { await _outbox.Reader.WaitToReadAsync(wait.Token); }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
        }
    }

    public void Dispose() => _mqtt.Dispose();
}
