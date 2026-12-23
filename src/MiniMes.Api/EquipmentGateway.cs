using System.Buffers;
using System.Collections;
using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using MiniMes.Contracts;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Common;
using MiniMes.Core.Equipments;
using MiniMes.Core.Services;
using MQTTnet.AspNetCore;
using MQTTnet.Protocol;
using MQTTnet.Server;

namespace MiniMes.Api;

/// <summary>설비가 MQTT 로 보낸 메시지를 받아 Core 에 넘긴다. 규칙은 모두 EquipmentService 에 있다.</summary>
public class EquipmentGateway(IServiceScopeFactory scopes, ScopedRunner run, LiveNotifier live,
    ILogger<EquipmentGateway> logger) : IEquipmentConnections
{
    public const string Url = "/mqtt";
    private const int MaxPayload = 16 * 1024;
    private const string StampKey = "stamp";
    private readonly ConcurrentDictionary<string, IDictionary> _online = new();   // 설비 → 지금 연결의 세션

    public bool IsOnline(string code) => _online.ContainsKey(code);

    public void Attach(MqttServer server)
    {
        server.ValidatingConnectionAsync += ConnectAsync;
        server.InterceptingPublishAsync += ReceiveAsync;
        server.InterceptingSubscriptionAsync += e =>
        {
            e.ProcessSubscription = false;   // 설비는 보내기만 한다. 다른 설비의 신호를 들을 수 없다.
            e.Response.ReasonCode = MqttSubscribeReasonCode.NotAuthorized;
            return Task.CompletedTask;
        };
        server.ClientConnectedAsync += e =>
        {
            _online[e.ClientId] = e.SessionItems;
            live.Changed();
            return Task.CompletedTask;
        };
        server.ClientDisconnectedAsync += e =>
        {
            // 같은 설비가 먼저 다시 연결했다면 그 연결은 지우지 않는다
            if (_online.TryRemove(new(e.ClientId, e.SessionItems))) live.Changed();
            return Task.CompletedTask;
        };
    }

    /// <summary>설비 코드와 키로 인증한다. ClientId 도 설비 코드여야 남의 연결을 끊을 수 없다.</summary>
    private async Task ConnectAsync(ValidatingConnectionEventArgs e)
    {
        e.ReasonCode = MqttConnectReasonCode.BadUserNameOrPassword;
        var equipment = await run.RunAsync<EquipmentService, Equipment?>(s => s.VerifyAsync(e.UserName, e.Password));
        if (equipment == null || e.ClientId != equipment.Code)
        {
            logger.LogWarning("설비 인증 실패");
            return;
        }
        e.SessionItems[StampKey] = equipment.Stamp;
        e.ReasonCode = MqttConnectReasonCode.Success;
    }

    /// <summary>이 함수가 끝나야 설비에 "받았다"(PUBACK)고 답한다. 그래서 저장까지 마치고 돌아간다.</summary>
    private async Task ReceiveAsync(InterceptingPublishEventArgs e)
    {
        e.ProcessPublish = false;   // 다른 연결로 전달하지 않는다
        var code = e.ClientId;
        try
        {
            if (e.ApplicationMessage.Topic != EquipmentMessage.TopicOf(code)
                || !await run.RunAsync<EquipmentService, bool>(s => s.IsValidAsync(code, e.SessionItems[StampKey] as string)))
            {
                e.Response.ReasonCode = MqttPubAckReasonCode.NotAuthorized;
                e.CloseConnection = true;
                return;
            }
            if (Parse(e.ApplicationMessage.Payload) is not { } message)
            {
                logger.LogWarning("설비 {Code} 의 메시지 형식이 올바르지 않습니다.", code);
                Refuse(e, MqttPubAckReasonCode.PayloadFormatInvalid, "메시지 형식이 올바르지 않습니다.");
                return;
            }
            if (await HandleAsync(code, message) is { } error)
                Refuse(e, MqttPubAckReasonCode.ImplementationSpecificError, error);
        }
        catch (Exception ex)
        {
            // DB 오류처럼 다시 보내면 될 수도 있는 문제: 답하지 않고 끊으면 설비가 다시 보낸다
            logger.LogError(ex, "설비 {Code} 의 메시지를 처리하지 못했습니다.", code);
            e.CloseConnection = true;
        }
    }

    /// <summary>처리했으면 null, 규칙에 어긋나면 이유. 어느 쪽이든 받은 기록이 남는다.</summary>
    private async Task<string?> HandleAsync(string code, EquipmentMessage message)
    {
        try
        {
            return await RunAsAsync(code, s => s.HandleAsync(code, message));
        }
        catch (DomainException ex)
        {
            return await RunAsAsync(code, s => s.RejectAsync(code, message, ex.Message));   // 새 범위에서
        }
    }

    /// <summary>작업자 자리에 설비 이름을 넣고 실행한다. 저장이 겹치면 다시 시도한다.</summary>
    private Task<string?> RunAsAsync(string code, Func<EquipmentService, Task<string?>> work) =>
        ScopedRunner.RetryAsync(async () =>
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<EquipmentIdentity>().Code = code;
            return await work(scope.ServiceProvider.GetRequiredService<EquipmentService>());
        });

    private static EquipmentMessage? Parse(ReadOnlySequence<byte> payload)
    {
        if (payload.Length > MaxPayload) return null;
        try
        {
            return JsonSerializer.Deserialize<EquipmentMessage>(payload.ToArray(), MesJson.Options) is { } m && m.Id != Guid.Empty ? m : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void Refuse(InterceptingPublishEventArgs e, MqttPubAckReasonCode code, string reason) =>
        (e.Response.ReasonCode, e.Response.ReasonString) = (code, reason);
}

/// <summary>지금 처리 중인 설비. 감사 로그와 Lot 이력에 작업자 대신 남는다.</summary>
public class EquipmentIdentity
{
    public string? Code { get; set; }
    public string? UserId => Code == null ? null : "eq:" + Code;   // 사용자 아이디에는 ':' 를 쓸 수 없다
}

/// <summary>
/// 정지 명령이 겹쳐도 한 번만 멈춘다. MQTT 서버는 동시에 두 번 멈추면 ObjectDisposedException 을 낼 수 있다.
/// (테스트 서버는 끌 때 정지를 두 번 부른다)
/// </summary>
public class StopOnce(IHostedService inner) : IHostedService
{
    private readonly Lock _lock = new();
    private Task? _stop;

    public Task StartAsync(CancellationToken ct) => inner.StartAsync(ct);

    public Task StopAsync(CancellationToken ct)
    {
        lock (_lock) return _stop ??= inner.StopAsync(ct);
    }
}

public static class EquipmentExtensions
{
    public static void AddEquipment(this IServiceCollection services)
    {
        services.AddScoped<EquipmentService>();
        services.AddScoped<EquipmentIdentity>();
        services.AddSingleton<EquipmentGateway>();
        services.AddSingleton<IEquipmentConnections>(sp => sp.GetRequiredService<EquipmentGateway>());
        services.AddHostedMqttServer(o => o.WithoutDefaultEndpoint());   // 별도 포트(1883)를 열지 않는다
        var mqtt = services.Last(x => x.ServiceType == typeof(IHostedService));
        services.Remove(mqtt);
        services.AddSingleton<IHostedService>(sp => new StopOnce((IHostedService)mqtt.ImplementationFactory!(sp)));
        services.AddMqttConnectionHandler();
        services.AddConnections();
    }

    /// <summary>웹과 같은 포트의 /mqtt 로 받는다. HTTPS 규칙도 똑같이 적용된다.</summary>
    public static void MapEquipment(this WebApplication app)
    {
        app.MapConnectionHandler<MqttConnectionHandler>(EquipmentGateway.Url, o =>
        {
            o.Transports = HttpTransportType.WebSockets;
            o.WebSockets.SubProtocolSelector = MqttSubProtocolSelector.SelectSubProtocol;
        }).AllowAnonymous();   // 로그인 토큰이 아니라 설비 키로 인증한다 (ConnectAsync)
        app.UseMqttServer(app.Services.GetRequiredService<EquipmentGateway>().Attach);
    }
}
