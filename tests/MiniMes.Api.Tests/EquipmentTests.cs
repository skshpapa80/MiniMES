using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MiniMes.ApiClient;
using MiniMes.Contracts;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Equipments;
using MiniMes.Core.Lots;
using MiniMes.Core.Services;
using MiniMes.Core.Users;
using MiniMes.Simulator;
using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Protocol;
using MQTTnet.Server;

namespace MiniMes.Api.Tests;

/// <summary>진짜 포트를 연 서버에 시뮬레이터의 통신 코드로 연결한다. (EP16)</summary>
public sealed class EquipmentTests : IAsyncLifetime
{
    private const string Smt = "SMT-01", Assy = "ASSY-01";
    private readonly TestDb _db = new();
    private readonly string _key = Guid.NewGuid().ToString();
    private readonly SaveGate _gate = new();
    private readonly CancellationTokenSource _stop = new();
    private WebApplicationFactory<Program> _factory = null!;
    private MesApiClient _api = null!;
    private Uri _server = null!;

    /// <summary>저장을 실패시키거나 붙잡아 두는 스위치</summary>
    private sealed class SaveGate
    {
        public volatile int Failures;
        public volatile TaskCompletionSource? Hold;
        public int Saves;
    }

    private sealed class GatedUnitOfWork(IUnitOfWork inner, SaveGate gate) : IUnitOfWork
    {
        public async Task SaveChangesAsync(CancellationToken ct = default)
        {
            if (gate.Hold is { } hold) await hold.Task;
            if (gate.Failures > 0)
            {
                gate.Failures--;
                throw new IOException("디스크 오류");
            }
            await inner.SaveChangesAsync(ct);
            Interlocked.Increment(ref gate.Saves);
        }
    }

    public async Task InitializeAsync()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            _db.Configure(b);
            b.UseSetting(WebHostDefaults.EnvironmentKey, "Production");
            // appsettings.json 의 5080 대신 빈 포트. 개발 서버가 켜져 있어도 테스트할 수 있다.
            b.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
                { ["Urls"] = "http://127.0.0.1:0", ["AllowedHosts"] = "127.0.0.1" }));
            b.ConfigureTestServices(s =>
            {
                s.AddDataProtection().UseEphemeralDataProtectionProvider();
                s.AddScoped<NotifyingUnitOfWork>();
                s.AddScoped<IUnitOfWork>(sp => new GatedUnitOfWork(sp.GetRequiredService<NotifyingUnitOfWork>(), _gate));
            });
        });
        _factory.UseKestrel(0);
        _factory.StartServer();
        var http = _factory.CreateClient();
        _server = http.BaseAddress!;
        var password = Guid.NewGuid().ToString();
        await Run<UserService, User>(s => s.AddAsync("manager", "관리자", UserRole.Manager, password));
        foreach (var code in new[] { Smt, Assy }) await Run<FacilityService, EquipmentItem>(s => s.AddEquipmentAsync(code, code, "A", _key));
        _api = new MesApiClient(http);
        await _api.LoginAsync("manager", password);
    }

    public async Task DisposeAsync()
    {
        await _stop.CancelAsync();
        await _factory.DisposeAsync();
        _db.Dispose();
    }

    private Task<TResult> Run<TService, TResult>(Func<TService, Task<TResult>> work) where TService : notnull =>
        _factory.Services.GetRequiredService<ScopedRunner>().RunAsync(work);

    private async Task<string> NewLotAsync(int qty = 50)
    {
        var order = await _api.CreateOrderAsync("FG-100", 100);
        order = await _api.StartAsync(await _api.ReleaseAsync(order));
        return (await _api.CreateLotAsync(order.OrderNo, "A", qty)).LotId;
    }

    private EquipmentClient Connect(string code, string? key = null)
    {
        var client = new EquipmentClient(_server, code, key ?? _key) { RetryDelay = TimeSpan.FromMilliseconds(100) };
        _ = client.RunAsync(_stop.Token);
        return client;
    }

    private static EquipmentMessage M(EquipmentEventType type, string? lot = null, DateTimeOffset? at = null, int defect = 0,
        string? detail = null) =>
        new(Guid.NewGuid(), type, at ?? DateTimeOffset.Now, lot, defect == 0 ? null : [new("SOLDER", defect)], Detail: detail);

    private static async Task UntilAsync(Func<Task<bool>> done)
    {
        for (var i = 0; i < 100; i++)
        {
            if (await done()) return;
            await Task.Delay(50);
        }
        Assert.Fail("시간 안에 끝나지 않았습니다.");
    }

    private async Task<EquipmentInfo> InfoAsync(string code) =>
        (await _api.GetEquipmentAsync()).Equipments.Single(x => x.Code == code);

    private sealed class CountingService : IHostedService
    {
        public int Stops;
        public Task StartAsync(CancellationToken ct) => Task.CompletedTask;
        public Task StopAsync(CancellationToken ct) => Task.Delay(20 * Interlocked.Increment(ref Stops), ct);
    }

    [Fact]
    public async Task 정지_명령이_겹쳐도_MQTT_서버는_한_번만_멈춘다()
    {
        var inner = new CountingService();
        var once = new StopOnce(inner);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => once.StopAsync(default))));
        Assert.Equal(1, inner.Stops);

        var mqtt = _factory.Services.GetRequiredService<MqttServer>();
        Assert.True(mqtt.IsStarted);
        await _factory.Services.GetServices<IHostedService>().OfType<StopOnce>().Single().StopAsync(default);
        Assert.False(mqtt.IsStarted);   // 진짜 MQTT 서버를 감싸고 있다
    }

    [Fact]
    public async Task 설비의_투입과_완료가_일어난_시각과_설비_이름으로_남는다()
    {
        var lot = await NewLotAsync();
        using var smt = Connect(Smt);
        var start = DateTimeOffset.Now.AddMinutes(-30);
        Assert.Null(await smt.ReportAsync(M(EquipmentEventType.Start, lot, start)));
        Assert.Null(await smt.ReportAsync(M(EquipmentEventType.Finish, lot, start.AddMinutes(10), defect: 2)));

        var info = (await _api.ScanAsync(lot)).Lot;
        var h = info.Histories.Single();
        Assert.Equal((Smt, 48, 2, "eq:" + Smt, "eq:" + Smt), (h.EquipmentCode, h.GoodQty, h.DefectQty, h.TrackInUser, h.TrackOutUser));
        Assert.Equal((start.LocalDateTime, start.AddMinutes(10).LocalDateTime), (h.TrackInDt, h.TrackOutDt));
        Assert.Contains(await _api.GetAuditAsync(DateTime.Today, null), x => x.Action == AuditAction.TrackIn && x.UserId == "eq:" + Smt);
    }

    [Fact]
    public async Task 같은_메시지가_두_번_와도_한_번만_처리한다()
    {
        var lot = await NewLotAsync();
        using var smt = Connect(Smt);
        await smt.ReportAsync(M(EquipmentEventType.Start, lot));
        var finish = M(EquipmentEventType.Finish, lot, defect: 3);
        Assert.Null(await smt.ReportAsync(finish));
        Assert.Null(await smt.ReportAsync(finish));   // 답을 못 받아 다시 보낸 경우

        Assert.Equal(47, (await _api.ScanAsync(lot)).Lot.Qty);
        Assert.Equal(3, (await _api.GetOrdersAsync()).Single().DefectQty);
        Assert.Equal(2, (await _api.GetEquipmentAsync()).Events.Count);

        var fault = M(EquipmentEventType.Fault, detail: "노즐 막힘");
        Assert.Null(await smt.ReportAsync(fault));
        Assert.Null(await smt.ReportAsync(fault).WaitAsync(TimeSpan.FromSeconds(5)));

        var wrong = M(EquipmentEventType.Start, "L-X");
        Assert.Contains("등록되지 않은", await smt.ReportAsync(wrong));
        Assert.Contains("등록되지 않은", await smt.ReportAsync(wrong));   // 다시 보내도 처음과 같은 답
    }

    [Fact]
    public async Task 저장하기_전에는_받았다고_답하지_않는다()
    {
        var lot = await NewLotAsync();
        using var smt = Connect(Smt);
        await UntilAsync(async () => (await InfoAsync(Smt)).Online == true);
        var hold = _gate.Hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var report = smt.ReportAsync(M(EquipmentEventType.Start, lot));
        await Task.Delay(500);
        Assert.False(report.IsCompleted);
        _gate.Hold = null;
        hold.SetResult();
        Assert.Null(await report);
    }

    [Fact]
    public async Task 저장에_실패하면_설비가_다시_보내_결국_처리된다()
    {
        var lot = await NewLotAsync();
        using var smt = Connect(Smt);
        await UntilAsync(async () => (await InfoAsync(Smt)).Online == true);
        _gate.Failures = 2;
        Assert.Null(await smt.ReportAsync(M(EquipmentEventType.Start, lot)).WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(0, _gate.Failures);
        Assert.Equal(LotStatus.Running, (await _api.ScanAsync(lot)).Lot.Status);
        Assert.Null(Assert.Single((await _api.GetEquipmentAsync()).Events).Error);
    }

    [Fact]
    public async Task 규칙에_어긋난_신호는_거절하고_이유를_남긴다()
    {
        var lot = await NewLotAsync();
        using var smt = Connect(Smt);
        using var assy = Connect(Assy);
        Assert.Contains("등록되지 않은", await smt.ReportAsync(M(EquipmentEventType.Start, "L-X")));
        Assert.Contains("시계", await smt.ReportAsync(M(EquipmentEventType.Start, lot, DateTimeOffset.Now.AddMinutes(5))));
        Assert.Contains("시계", await smt.ReportAsync(M(EquipmentEventType.Start, lot, new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero))));
        Assert.Null(await smt.ReportAsync(M(EquipmentEventType.Start, lot)));
        Assert.Contains("이 설비에서", await assy.ReportAsync(M(EquipmentEventType.Finish, lot)));
        Assert.Contains("빠른 시각", await smt.ReportAsync(M(EquipmentEventType.Finish, lot, DateTimeOffset.Now.AddMinutes(-5))));

        Assert.Equal(LotStatus.Running, (await _api.ScanAsync(lot)).Lot.Status);   // 거절한 신호는 아무것도 바꾸지 않았다
        var events = (await _api.GetEquipmentAsync()).Events;
        Assert.Equal((6, 5), (events.Count, events.Count(x => x.Error != null)));
    }

    [Fact]
    public async Task 고장과_해제가_현황판에_나타나고_연결도_보인다()
    {
        Assert.Equal(false, (await InfoAsync(Smt)).Online);
        using var smt = Connect(Smt);
        await smt.ReportAsync(M(EquipmentEventType.Fault, detail: "노즐 막힘"));
        var s = (await _api.GetBoardAsync()).Equipments.Single(x => x.Code == Smt);
        Assert.Equal((EquipmentState.Down, "노즐 막힘", true), (s.State, s.Detail, s.Online));
        await smt.ReportAsync(M(EquipmentEventType.Clear));
        Assert.NotEqual(EquipmentState.Down, (await _api.GetBoardAsync()).Equipments.Single(x => x.Code == Smt).State);

        smt.Dispose();
        await UntilAsync(async () => (await InfoAsync(Smt)).Online == false);
    }

    // ------------------------------------------------------------ 인증: 라이브러리를 직접 써서 규칙을 어겨 본다

    private async Task<(IMqttClient Client, MqttClientConnectResultCode Result)> RawAsync(string clientId, string user, string key)
    {
        var mqtt = new MqttClientFactory().CreateMqttClient();
        var r = await mqtt.ConnectAsync(new MqttClientOptionsBuilder().WithProtocolVersion(MqttProtocolVersion.V500)
            .WithWebSocketServer(o => o.WithUri($"ws://{_server.Authority}/mqtt")).WithClientId(clientId).WithCredentials(user, key).Build());
        return (mqtt, r.ResultCode);
    }

    private static MqttApplicationMessage Raw(string topic, string payload) => new MqttApplicationMessageBuilder()
        .WithTopic(topic).WithPayload(Encoding.UTF8.GetBytes(payload)).WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce).Build();

    [Fact]
    public async Task 키가_틀리거나_이름이_다르면_연결할_수_없다()
    {
        Assert.Equal(MqttClientConnectResultCode.Success, (await RawAsync(Smt, Smt, _key)).Result);
        foreach (var (id, user, key) in new[] { (Smt, Smt, "wrong-key-wrong-key"), (Smt, Smt, ""), (Assy, Smt, _key), ("NONE", "NONE", _key) })
            Assert.Equal(MqttClientConnectResultCode.BadUserNameOrPassword, (await RawAsync(id, user, key)).Result);

        await Run<FacilityService, EquipmentItem>(s => s.SetEquipmentActiveAsync(Assy, false));
        Assert.Equal(MqttClientConnectResultCode.BadUserNameOrPassword, (await RawAsync(Assy, Assy, _key)).Result);
    }

    [Fact]
    public async Task 다른_설비의_이름으로_보내거나_남의_신호를_들을_수_없다()
    {
        var lot = await NewLotAsync();
        var (mqtt, _) = await RawAsync(Assy, Assy, _key);
        var sub = await mqtt.SubscribeAsync("equipment/#");
        Assert.Equal(MqttClientSubscribeResultCode.NotAuthorized, sub.Items.Single().ResultCode);

        await Assert.ThrowsAnyAsync<Exception>(() => mqtt.PublishAsync(
            Raw(EquipmentMessage.TopicOf(Smt), JsonSerializer.Serialize(M(EquipmentEventType.Start, lot), MesJson.Options))));
        Assert.Empty((await _api.GetEquipmentAsync()).Events);
        Assert.Equal(LotStatus.Waiting, (await _api.ScanAsync(lot)).Lot.Status);
    }

    [Fact]
    public async Task 연결한_뒤에_키를_바꾸면_보내던_설비도_막힌다()
    {
        var (mqtt, _) = await RawAsync(Smt, Smt, _key);
        await Run<FacilityService, bool>(async s => { await s.ChangeKeyAsync(Smt, Guid.NewGuid().ToString()); return true; });
        await Assert.ThrowsAnyAsync<Exception>(() => mqtt.PublishAsync(
            Raw(EquipmentMessage.TopicOf(Smt), JsonSerializer.Serialize(M(EquipmentEventType.Fault), MesJson.Options))));
        Assert.Empty((await _api.GetEquipmentAsync()).Events);
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("null")]
    [InlineData("""{"type":"Start","at":"2026-12-23T10:00:00+09:00"}""")]
    [InlineData("""{"id":"11111111-1111-1111-1111-111111111111","type":99,"at":"2026-12-23T10:00:00+09:00"}""")]
    public async Task 형식이_틀린_메시지는_거절하고_연결은_유지한다(string payload)
    {
        var (mqtt, _) = await RawAsync(Smt, Smt, _key);
        var r = await mqtt.PublishAsync(Raw(EquipmentMessage.TopicOf(Smt), payload));
        Assert.Equal(MqttClientPublishReasonCode.PayloadFormatInvalid, r.ReasonCode);
        Assert.True((await mqtt.PublishAsync(Raw(EquipmentMessage.TopicOf(Smt),
            JsonSerializer.Serialize(M(EquipmentEventType.Clear), MesJson.Options)))).IsSuccess);
    }

    [Fact]
    public async Task 라인에_Lot을_넣으면_두_공정을_지나간다()
    {
        var lot = await NewLotAsync(10);
        var clients = new[] { Smt, Assy }.Select(c => new EquipmentClient(_server, c, _key) { RetryDelay = TimeSpan.FromMilliseconds(100) }).ToList();
        var line = new ProductionLine(clients, TimeSpan.FromMilliseconds(50), 0, new Random(1), _ => { });
        var running = line.RunAsync(_stop.Token);
        line.Put(lot, 10);
        await UntilAsync(async () => (await _api.ScanAsync(lot)).Lot is { CurrentOpSeq: 20, Status: LotStatus.Waiting });
        Assert.DoesNotContain((await _api.GetEquipmentAsync()).Events, x => x.Error != null);
        await _stop.CancelAsync();
        await running.WaitAsync(TimeSpan.FromSeconds(5));   // 종료 명령에 멈춘다
        clients.ForEach(x => x.Dispose());
    }
}
