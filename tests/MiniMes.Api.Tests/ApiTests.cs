using System.Net;
using MiniMes.Core.Quality;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MiniMes.ApiClient;
using MiniMes.Contracts;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Calendar;
using MiniMes.Core.Items;
using MiniMes.Core.Lots;
using MiniMes.Core.Materials;
using MiniMes.Core.Common;
using MiniMes.Core.Services;
using MiniMes.Core.Users;
using MiniMes.Core.WorkOrders;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using MiniMes.Infrastructure.Persistence;
using MiniMes.Shared;

namespace MiniMes.Api.Tests;

/// <summary>실제 DB 파일을 쓰는 서버에 HTTP 로 요청한다.</summary>
public sealed class ApiTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _http;
    private readonly string _password = Guid.NewGuid().ToString();
    private readonly MovableClock _clock = new();
    private readonly MesApiClient _api;

    public ApiTests()
    {
        _factory = Create();
        _http = _factory.CreateClient();
        _api = LoginAsync(_factory, _http).GetAwaiter().GetResult();
    }

    private WebApplicationFactory<Program> Create(Action<IServiceCollection>? services = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            _db.Configure(b);
            b.UseSetting(WebHostDefaults.EnvironmentKey, "Production");
            b.ConfigureTestServices(s =>
            {
                s.AddDataProtection().UseEphemeralDataProtectionProvider();
                s.AddSingleton<TimeProvider>(_clock);
                services?.Invoke(s);
            });
        });

    private async Task<MesApiClient> LoginAsync(WebApplicationFactory<Program> factory, HttpClient http, string id = "manager")
    {
        var run = factory.Services.GetRequiredService<ScopedRunner>();
        foreach (var (userId, role) in new[] { ("manager", UserRole.Manager), ("worker", UserRole.Operator) })
            try { await run.RunAsync<UserService, User>(s => s.AddAsync(userId, userId, role, _password)); }
            catch (DomainException) { /* 이미 있음 */ }
        var api = new MesApiClient(http);
        await api.LoginAsync(id, _password);
        http.DefaultRequestHeaders.Authorization = new("Bearer", api.Session.Token);
        return api;
    }

    public void Dispose()
    {
        _factory.Dispose();
        _db.Dispose();
    }

    private Task<HttpResponseMessage> PostRawAsync(string url, string json) =>
        _http.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"));

    private static async Task<string> DetailAsync(HttpResponseMessage r) =>
        (await r.Content.ReadFromJsonAsync<Problem>())!.Detail!;

    private async Task EquipAsync(params string[] codes)
    {
        foreach (var code in codes) await _api.AddEquipmentAsync(code, code, "A");
    }

    private record Problem(string? Detail);

    private static DefectCount[] D(int n) => n == 0 ? [] : [new("SOLDER", n)];   // 불량 n개 (EP13: 코드별)

    private sealed class MovableClock : TimeProvider
    {
        public TimeSpan Offset { get; set; }
        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
    }

    private async Task<WorkOrderDto> StartedOrderAsync(int goal = 100)
    {
        var order = await _api.CreateOrderAsync("FG-100", goal);
        return await _api.StartAsync(await _api.ReleaseAsync(order));
    }

    [Fact]
    public async Task 작업지시부터_Lot_완료까지_HTTP로_진행한다()
    {
        var order = await StartedOrderAsync();
        Assert.True(order is { State: WorkOrderState.InProgress, CanReport: true, CanRelease: false });

        await EquipAsync("EQ-1");
        var lot = await _api.CreateLotAsync(order.OrderNo, "a", 50);
        for (var i = 0; i < 3; i++)
        {
            await _api.TrackInAsync(lot.LotId, "EQ-1");
            await _api.TrackOutAsync(lot.LotId, D(i == 1 ? 2 : 0));
        }
        var info = await _api.ScanAsync(lot.LotId.ToLowerInvariant());
        Assert.Equal(3, info.Lot.Histories.Count);
        Assert.All(info.Lot.Histories, x => Assert.NotNull(x.TrackOutDt));
        Assert.Equal("센서 모듈", info.Product.ItemName);

        order = (await _api.GetOrdersAsync()).Single();
        Assert.Equal((48, 2), (order.GoodQty, order.DefectQty));
        Assert.Equal(WorkOrderState.Closed, (await _api.CloseAsync(await _api.CompleteAsync(order))).State);
    }

    [Fact]
    public async Task 규칙_위반은_400과_안내를_돌려준다()
    {
        var r = await PostRawAsync("/api/orders", """{"itemCode":"RM-PCB","goalQty":10}""");
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("공정 루트가 없거나", await DetailAsync(r));
    }

    [Theory]
    [InlineData("/api/orders", """{"itemCode":null,"goalQty":10}""")]
    [InlineData("/api/orders", """{"goalQty":10}""")]
    [InlineData("/api/orders", """{"itemCode":"FG-100","goalQty":"x"}""")]
    [InlineData("/api/orders", "{ broken")]
    [InlineData("/api/lots", """{"orderNo":"A","lineCode":null,"qty":1}""")]
    [InlineData("/api/items", """{"code":"A","name":"A","type":99,"unit":"EA","spec":null,"routeCode":null}""")]
    [InlineData("/api/items", """{"code":"A","name":"A","type":"Unknown","unit":"EA","spec":null,"routeCode":null}""")]
    public async Task 잘못된_형식은_400이다(string url, string json)
    {
        var r = await PostRawAsync(url, json);
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("요청 형식이 올바르지 않습니다.", await DetailAsync(r));
    }

    [Fact]
    public async Task 화면을_거치지_않아도_서버가_값을_검사한다()
    {
        await Assert.ThrowsAsync<ApiException>(() => _api.RegisterItemAsync(new string('A', 31), "A", ItemType.Raw, null, "EA", null));
        await Assert.ThrowsAsync<ApiException>(() => _api.RegisterStepAsync("R", 1, "A", "A", new string('E', 31), false, 0));
        await Assert.ThrowsAsync<ApiException>(() => _api.CreateOrderAsync("FG-100", int.MaxValue));
        var order = await StartedOrderAsync();
        await _api.CreateLotAsync(order.OrderNo, "A", 50);
        await Assert.ThrowsAsync<ApiException>(() => _api.CreateLotAsync(order.OrderNo, "A", int.MaxValue));   // 덧셈이 넘치는 값
        await Assert.ThrowsAsync<ApiException>(() => _api.CreateLotAsync(order.OrderNo, "A/B", 1));
        Assert.Single(await _api.GetLotsAsync());
    }

    [Fact]
    public async Task 보던_상태와_다르면_거부한다()
    {
        var seen = await _api.CreateOrderAsync("FG-100", 10);
        await _api.ReleaseAsync(seen);
        var ex = await Assert.ThrowsAsync<ApiException>(() => _api.ReleaseAsync(seen));
        Assert.Contains("다른 단말에서 먼저", ex.Message);
    }

    [Fact]
    public async Task 동시에_만들어도_번호가_겹치지_않는다()
    {
        var order = await StartedOrderAsync(goal: 1000);
        var lots = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => _api.CreateLotAsync(order.OrderNo, "A", 10)));
        Assert.Equal(8, lots.Select(x => x.LotId).Distinct().Count());

        var orders = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _api.CreateOrderAsync("FG-100", 1)));
        Assert.Equal(5, orders.Select(x => x.OrderNo).Distinct().Count());
    }

    [Fact]
    public async Task 여러_라인이_동시에_만들어도_목표를_넘지_않는다()
    {
        var order = await StartedOrderAsync(goal: 100);
        foreach (var line in "BCDEF") await _api.AddLineAsync(line.ToString(), line + " 라인");
        await Task.WhenAll("ABCDEF".Select(async line =>
        {
            try { await _api.CreateLotAsync(order.OrderNo, line.ToString(), 40); } catch (ApiException) { }
        }));
        Assert.Equal(80, (await _api.GetLotsAsync()).Sum(x => x.Qty));   // 40 × 2 까지만
    }

    [Fact]
    public async Task 서버_내부_오류는_밖으로_내보내지_않는다()
    {
        using var broken = Create(s => s.AddScoped<IItemRepository>(_ => throw new InvalidOperationException("secret-connection-string")));
        var http = broken.CreateClient();
        await LoginAsync(broken, http);
        var r = await http.GetAsync("/api/items");
        var body = await r.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        Assert.DoesNotContain("secret", body);
        Assert.Contains("관리자에게", await DetailAsync(r));
    }

    [Fact]
    public async Task 없는_주소는_404이다()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/api/nothing")).StatusCode);
    }

    [Fact]
    public async Task 특수_문자가_있는_루트도_조회한다()
    {
        await _api.RegisterStepAsync("R/A&B 1", 10, "CUT", "절단", null, false, 5);
        Assert.Contains("R/A&B 1", await _api.GetRouteCodesAsync());
        Assert.Equal("CUT", Assert.Single(await _api.GetStepsAsync("R/A&B 1")).OpCode);
    }

    [Fact]
    public async Task 서버를_다시_켜도_데이터가_남는다()
    {
        await _api.RegisterItemAsync("FG-200", "온도 모듈", ItemType.Finished, null, "EA", "R-FG100");
        using var restarted = Create();
        Assert.Contains(await (await LoginAsync(restarted, restarted.CreateClient())).GetItemsAsync(), x => x.ItemCode == "FG-200");
    }

    // ------------------------------------------------------------ 로그인과 권한

    private static readonly string[] GetUrls =
        ["/api/items", "/api/items/producible", "/api/routes", "/api/routes/steps?routeCode=R", "/api/orders", "/api/orders/open",
         "/api/lots", "/api/lots/scan?barcode=A", "/api/dashboard?date=2026-11-30", "/api/board", "/api/equipment",
         "/api/facilities", "/api/items/FG-100/bom", "/api/items/FG-100/forecast?qty=1", "/api/materials", "/api/materials/A/trace", "/api/labels?code=A",
         "/api/defect-codes", "/api/quality?from=2026-11-30&to=2026-11-30",
         "/api/reports/daily?date=2026-11-30", "/api/reports/daily/excel?date=2026-11-30",
         "/api/calendar?from=2026-11-01&to=2026-11-30"];

    private static readonly (string Url, string Json)[] ManagerPosts =
    [
        ("/api/items", """{"code":"A","name":"A","type":"Raw","spec":null,"unit":"EA","routeCode":null}"""),
        ("/api/routes/steps", """{"routeCode":"A","opSeq":1,"opCode":"A","opName":"A","equipment":null,"isInspection":false,"stdSeconds":0}"""),
        ("/api/orders", """{"itemCode":"FG-100","goalQty":1}"""),
        ("/api/orders/A/release", """{"seenState":"Created"}"""), ("/api/orders/A/start", """{"seenState":"Created"}"""),
        ("/api/orders/A/complete", """{"seenState":"Created"}"""), ("/api/orders/A/close", """{"seenState":"Created"}"""),
        ("/api/orders/A/report", """{"seenState":"Created","good":1,"defect":0}"""),
        ("/api/lots", """{"orderNo":"A","lineCode":"A","qty":1}"""),
        ("/api/items/FG-100/bom", """{"opSeq":10,"childCode":"RM-PCB","qtyPer":1}"""),
        ("/api/items/FG-100/bom/change", """{"opSeq":10,"childCode":"RM-PCB","seenQtyPer":1,"qtyPer":2}"""),
        ("/api/materials", """{"itemCode":"RM-PCB","qty":1,"supplierLot":null}"""),
        ("/api/defect-codes", """{"code":"A","name":"A"}"""), ("/api/defect-codes/ETC/active", """{"active":true}"""),
        ("/api/calendar/patterns", """{"day":"Monday","isWorking":true,"start":"09:00:00","end":"18:00:00"}"""),
        ("/api/calendar/breaks", """{"name":"A","start":"15:00:00","end":"15:10:00"}"""),
        ("/api/calendar/days", """{"date":"2026-12-25","name":"A","start":null,"end":null}"""),
        ("/api/calendar/stops", """{"from":"2026-12-01T09:00:00","to":"2026-12-01T10:00:00","equipment":null,"reason":"A"}"""),
        ("/api/lines", """{"code":"A","name":"A"}"""), ("/api/lines/A/name", """{"name":"A"}"""), ("/api/lines/A/active", """{"active":true}"""),
        ("/api/equipment", """{"code":"A1","name":"A","lineCode":"A"}"""), ("/api/equipment/A1/active", """{"active":true}"""),
        ("/api/equipment/A1/change", """{"seenLine":null,"name":"A","lineCode":"A"}"""),
    ];

    private static readonly (string Url, string Json)[] WorkerPosts =
        [("/api/lots/A/track-in", """{"equipment":null}"""), ("/api/lots/A/track-out", """{"defects":[]}"""),
         ("/api/labels", """{"codes":["A"],"reason":null}""")];

    private static readonly string[] ManagerDeletes =
        ["/api/items/FG-100/bom?opSeq=10&child=RM-PCB&seen=1", "/api/calendar/breaks/1", "/api/calendar/days/2026-12-25", "/api/calendar/stops/1"];

    private static readonly string[] ManagerGets = ["/api/audit?date=2026-11-30"];

    [Fact]
    public async Task 로그인하지_않으면_모든_주소가_막힌다()
    {
        var anonymous = _factory.CreateClient();
        foreach (var url in GetUrls.Concat(ManagerGets))
            Assert.True((await anonymous.GetAsync(url)).StatusCode == HttpStatusCode.Unauthorized, url);
        foreach (var url in ManagerDeletes)
            Assert.True((await anonymous.DeleteAsync(url)).StatusCode == HttpStatusCode.Unauthorized, url);
        foreach (var (url, json) in ManagerPosts.Concat(WorkerPosts))
            Assert.True((await anonymous.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"))).StatusCode == HttpStatusCode.Unauthorized, url);
    }

    [Fact]
    public void 위_목록에_모든_주소가_들어_있다()
    {
        var mapped = _factory.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>().Count(x => x.RoutePattern.RawText!.StartsWith("/api"));
        Assert.Equal(GetUrls.Length + ManagerGets.Length + ManagerPosts.Length + WorkerPosts.Length + ManagerDeletes.Length + 1, mapped);   // + 로그인
    }

    [Fact]
    public async Task 작업자는_조회와_공정만_할_수_있다()
    {
        var http = _factory.CreateClient();
        await LoginAsync(_factory, http, "worker");
        foreach (var (url, json) in ManagerPosts)
            Assert.True((await http.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"))).StatusCode == HttpStatusCode.Forbidden, url);
        foreach (var url in ManagerDeletes)
            Assert.True((await http.DeleteAsync(url)).StatusCode == HttpStatusCode.Forbidden, url);
        foreach (var url in ManagerGets)
            Assert.True((await http.GetAsync(url)).StatusCode == HttpStatusCode.Forbidden, url);
        foreach (var (url, json) in WorkerPosts)   // 권한은 통과하고, 없는 Lot 이라 400
            Assert.True((await http.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"))).StatusCode == HttpStatusCode.BadRequest, url);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/orders")).StatusCode);
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("")]
    public async Task 위조한_토큰은_거부한다(string token)
    {
        var http = _factory.CreateClient();
        http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer " + token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/items")).StatusCode);
    }

    [Fact]
    public async Task 여덟_시간이_지나면_다시_로그인해야_한다()
    {
        _clock.Offset = TimeSpan.FromHours(7.9);
        Assert.Equal(HttpStatusCode.OK, (await _http.GetAsync("/api/items")).StatusCode);
        _clock.Offset = TimeSpan.FromHours(8.1);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.GetAsync("/api/items")).StatusCode);
    }

    [Theory]
    [InlineData("disable")]
    [InlineData("password")]
    public async Task 차단하거나_비밀번호를_바꾸면_쓰던_로그인이_바로_막힌다(string action)
    {
        Assert.Equal(HttpStatusCode.OK, (await _http.GetAsync("/api/items")).StatusCode);
        await _factory.Services.GetRequiredService<ScopedRunner>().RunAsync<UserService, int>(async s =>
        {
            if (action == "disable") await s.DisableAsync("manager");
            else await s.ChangePasswordAsync("manager", "new-password-123");
            return 0;
        });
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.GetAsync("/api/items")).StatusCode);
    }

    private Task<HttpResponseMessage> TryLoginAsync(string id, string password) =>
        _factory.CreateClient().PostAsJsonAsync("/api/login", new LoginRequest(id, password));

    [Fact]
    public async Task 다섯_번_틀리면_맞는_비밀번호도_5분_동안_막힌다()
    {
        // 동시에 시도해도 빠짐없이 센다
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => TryLoginAsync("manager", "wrong-password")));
        var locked = await TryLoginAsync("manager", _password);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await TryLoginAsync("worker", _password)).StatusCode);   // 다른 사람은 정상

        _clock.Offset = TimeSpan.FromMinutes(5.1);
        Assert.Equal(HttpStatusCode.OK, (await TryLoginAsync("manager", _password)).StatusCode);
    }

    [Fact]
    public async Task 실패_이유를_구분할_수_없다()
    {
        var wrong = await DetailAsync(await TryLoginAsync("manager", "wrong-password"));
        Assert.Equal(wrong, await DetailAsync(await TryLoginAsync("nobody", "wrong-password")));
        for (var i = 0; i < 5; i++) await TryLoginAsync("manager", "wrong-password");
        Assert.Equal(wrong, await DetailAsync(await TryLoginAsync("manager", _password)));
    }

    [Fact]
    public async Task 비밀번호_원문은_저장하지_않는다()
    {
        var dump = await _db.SqlAsync("SELECT USER_ID, PWD_HASH, STAMP FROM TB_USER");
        Assert.Contains("manager", dump);
        Assert.DoesNotContain(_password, dump);
    }

    [Theory]
    [InlineData("ab", "long-password-1")]
    [InlineData("a b c", "long-password-1")]
    [InlineData("good.id", "short")]
    public async Task 잘못된_계정은_만들_수_없다(string id, string password)
    {
        await Assert.ThrowsAsync<DomainException>(() => _factory.Services.GetRequiredService<ScopedRunner>()
            .RunAsync<UserService, User>(s => s.AddAsync(id, "이름", UserRole.Operator, password)));
    }

    // ------------------------------------------------------------ 작업자 기록과 감사 로그 (EP11)

    private DateTime Today => _clock.GetLocalNow().DateTime;

    private Task<string> DumpAuditAsync() => _db.SqlAsync("SELECT USER_ID, ACTION, TARGET, DETAIL FROM TB_AUDIT_LOG");

    [Fact]
    public async Task 누가_무엇을_했는지_기록된다()
    {
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 10);

        var workerHttp = _factory.CreateClient();
        var worker = await LoginAsync(_factory, workerHttp, "worker");
        await worker.TrackInAsync(lot.LotId, null);
        var info = await worker.TrackOutAsync(lot.LotId, D(1));

        var history = info.Lot.Histories.Single();
        Assert.Equal(("worker", "worker"), (history.TrackInUser, history.TrackOutUser));

        var logs = await _api.GetAuditAsync(Today);
        string Who(AuditAction action, string target) => logs.Single(x => x.Action == action && x.Target == target).UserId;
        Assert.Equal("manager", Who(AuditAction.OrderCreated, order.OrderNo));
        Assert.Equal("manager", Who(AuditAction.OrderStarted, order.OrderNo));
        Assert.Equal("manager", Who(AuditAction.LotCreated, lot.LotId));
        Assert.Equal("worker", Who(AuditAction.TrackIn, lot.LotId));
        Assert.Equal("worker", Who(AuditAction.TrackOut, lot.LotId));
        Assert.Contains("불량 1", logs.Single(x => x.Action == AuditAction.TrackOut).Detail);
        Assert.Equal("Released → InProgress", logs.Single(x => x.Action == AuditAction.OrderStarted).Detail);
        Assert.Equal(AuditAction.TrackOut, logs[0].Action);   // 최근 것부터

        Assert.All(await _api.GetAuditAsync(Today, " WORKER "), x => Assert.Equal("worker", x.UserId));
        Assert.Empty(await _api.GetAuditAsync(Today.AddDays(-1)));
    }

    [Fact]
    public async Task 거부되거나_저장에_실패한_변경은_기록되지_않는다()
    {
        var seen = await _api.CreateOrderAsync("FG-100", 10);
        await _api.ReleaseAsync(seen);
        await Assert.ThrowsAsync<ApiException>(() => _api.ReleaseAsync(seen));   // 보던 상태가 다름
        await Assert.ThrowsAsync<ApiException>(() => _api.CreateOrderAsync("RM-PCB", 10));   // 규칙 위반

        // 같은 Lot 을 동시에 완료: 한쪽은 저장 단계에서 거부되고, 그쪽 기록도 함께 취소된다
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 10);
        await _api.TrackInAsync(lot.LotId, null);
        await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            try { await _api.TrackOutAsync(lot.LotId); } catch (ApiException) { }
        }));

        var logs = await _api.GetAuditAsync(Today);
        Assert.Single(logs, x => x.Action == AuditAction.OrderReleased && x.Target == seen.OrderNo);
        Assert.Single(logs, x => x.Action == AuditAction.TrackOut);
        Assert.Equal(2, logs.Count(x => x.Action == AuditAction.OrderCreated));
    }

    [Fact]
    public async Task 로그인_실패는_남기되_비밀번호와_없는_아이디는_남기지_않는다()
    {
        await TryLoginAsync("manager", "typed-wrong-secret");
        await TryLoginAsync("nobody-typed-id", "another-secret");

        var log = (await _api.GetAuditAsync(Today)).First(x => x.Action == AuditAction.LoginFailed);
        Assert.Equal(("manager", "비밀번호 오류 1회"), (log.UserId, log.Detail));

        var dump = await DumpAuditAsync();
        Assert.Contains("LoginSucceeded", dump);
        foreach (var secret in new[] { "typed-wrong-secret", "another-secret", "nobody-typed-id", _password })
            Assert.DoesNotContain(secret, dump);
    }

    [Fact]
    public async Task 관리_명령은_서버로_기록하고_기록은_고칠_수_없다()
    {
        await _factory.Services.GetRequiredService<ScopedRunner>().RunAsync<UserService, int>(async s =>
        {
            await s.DisableAsync("worker");
            return 0;
        });
        var log = (await _api.GetAuditAsync(Today)).First(x => x.Action == AuditAction.UserDisabled);
        Assert.Equal((AuditTrail.Server, "worker"), (log.UserId, log.Target));

        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await _http.DeleteAsync("/api/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await PostRawAsync("/api/audit", "{}")).StatusCode);
    }

    // ------------------------------------------------------------ BOM 과 원자재 Lot (EP12)

    private async Task<string> MaterialReadyLotAsync(int qty = 50)
    {
        await _api.RegisterItemAsync("RM-CHIP", "센서 칩", ItemType.Raw, null, "EA", null);
        await _api.RegisterBomLineAsync("FG-100", 10, "RM-PCB", 1);
        await _api.RegisterBomLineAsync("fg-100", 10, "rm-chip", 2);
        var order = await StartedOrderAsync();
        return (await _api.CreateLotAsync(order.OrderNo, "A", qty)).LotId;
    }

    [Fact]
    public async Task 원자재를_스캔해야_투입되고_양방향으로_추적된다()
    {
        var lotId = await MaterialReadyLotAsync();
        var pcb = await _api.ReceiveMaterialAsync("RM-PCB", 200, " SUP-7781 ");
        var chip1 = await _api.ReceiveMaterialAsync("RM-CHIP", 30, null);
        var chip2 = await _api.ReceiveMaterialAsync("RM-CHIP", 500, null);
        Assert.Equal(("M" + DateTime.Now.ToString("yyMMdd") + "-0001", "SUP-7781"), (pcb.MaterialLotId, pcb.SupplierLot));

        // 스캔하면 다음 공정에 넣을 원자재를 안내한다
        var info = await _api.ScanAsync(lotId);
        Assert.Equal([new("RM-PCB", 50), new("RM-CHIP", 100)], info.Needs.OrderByDescending(x => x.ItemCode == "RM-PCB"));

        // 원자재 없이 투입하면 거부되고, 아무것도 바뀌지 않는다
        var e = await Assert.ThrowsAsync<ApiException>(() => _api.TrackInAsync(lotId, null));
        Assert.Contains("원자재가 부족", e.Message);
        Assert.Equal(LotStatus.Waiting, (await _api.ScanAsync(lotId)).Lot.Status);

        // 칩이 모자라면 거부: PCB 잔량도 그대로
        await Assert.ThrowsAsync<ApiException>(() => _api.TrackInAsync(lotId, null, [pcb.MaterialLotId, chip1.MaterialLotId]));
        Assert.Equal(200, (await _api.GetMaterialLotsAsync("RM-PCB")).Single().RemainingQty);

        var worker = await LoginAsync(_factory, _factory.CreateClient(), "worker");
        await EquipAsync("SMT-01");
        info = await worker.TrackInAsync(lotId, "SMT-01", [pcb.MaterialLotId.ToLowerInvariant(), chip1.MaterialLotId, chip2.MaterialLotId]);
        Assert.Equal([(10, pcb.MaterialLotId, 50), (10, chip1.MaterialLotId, 30), (10, chip2.MaterialLotId, 70)],
            info.Lot.Materials.Select(x => (x.OpSeq, x.MaterialLotId, x.Qty)).OrderBy(x => x.MaterialLotId));
        Assert.Empty(info.Needs);

        var remain = (await _api.GetMaterialLotsAsync()).ToDictionary(x => x.MaterialLotId, x => x.RemainingQty);
        Assert.Equal((150, 0, 430), (remain[pcb.MaterialLotId], remain[chip1.MaterialLotId], remain[chip2.MaterialLotId]));

        // 정방향: 이 칩 Lot 은 어느 제품 Lot 에 들어갔나
        var trace = await _api.TraceMaterialAsync(chip2.MaterialLotId.ToLowerInvariant());
        var usage = Assert.Single(trace.Usages);
        Assert.Equal((lotId, 10, 70, "worker"), (usage.LotId, usage.OpSeq, usage.Qty, usage.UsedBy));

        // BOM 이 없는 다음 공정은 그대로 진행된다
        await worker.TrackOutAsync(lotId);
        await worker.TrackInAsync(lotId, null);
        Assert.Equal(3, (await _api.GetLotsAsync()).Single().Materials.Count);

        var log = (await _api.GetAuditAsync(Today)).Where(x => x.Action == AuditAction.TrackIn).ToList();
        Assert.Contains(log, x => x.Detail!.Contains($"{chip2.MaterialLotId}×70"));
        Assert.Equal(3, (await _api.GetAuditAsync(Today)).Count(x => x.Action == AuditAction.MaterialReceived));
    }

    [Fact]
    public async Task BOM과_입고는_규칙을_지킨다()
    {
        await _api.RegisterBomLineAsync("FG-100", 10, "RM-PCB", 1);
        foreach (var bad in new Func<Task>[]
                 {
                     () => _api.RegisterBomLineAsync("FG-100", 10, "RM-PCB", 1),     // 중복
                     () => _api.RegisterBomLineAsync("FG-100", 99, "RM-PCB", 1),     // 없는 공정
                     () => _api.RegisterBomLineAsync("FG-100", 10, "SF-BRD", 1),     // 원자재가 아님
                     () => _api.RegisterBomLineAsync("RM-PCB", 10, "RM-PCB", 1),     // 루트 없는 품목
                     () => _api.RegisterBomLineAsync("FG-100", 10, "RM-PCB", 0),
                     () => _api.ReceiveMaterialAsync("FG-100", 10, null),
                     () => _api.ReceiveMaterialAsync("RM-PCB", 0, null),
                     () => _api.ReceiveMaterialAsync("RM-PCB", 1, new string('S', 51)),
                     () => _api.TraceMaterialAsync("M000000-0000"),
                 })
            await Assert.ThrowsAsync<ApiException>(bad);
        Assert.Single(await _api.GetBomAsync("FG-100"));
        Assert.Empty(await _api.GetMaterialLotsAsync());
    }

    [Fact]
    public async Task 같은_원자재_Lot을_동시에_써도_잔량을_넘지_않는다()
    {
        await _api.RegisterBomLineAsync("FG-100", 10, "RM-PCB", 1);
        var order = await StartedOrderAsync(200);
        var lots = new[] { await _api.CreateLotAsync(order.OrderNo, "A", 60), await _api.CreateLotAsync(order.OrderNo, "A", 60) };
        var pcb = await _api.ReceiveMaterialAsync("RM-PCB", 100, null);

        var ok = await Task.WhenAll(lots.Select(async lot =>
        {
            try { await _api.TrackInAsync(lot.LotId, null, [pcb.MaterialLotId]); return true; }
            catch (ApiException) { return false; }
        }));

        Assert.Equal(1, ok.Count(x => x));
        Assert.Equal(40, (await _api.GetMaterialLotsAsync()).Single().RemainingQty);
    }

    // ------------------------------------------------------------ BOM 관리와 예상 수량 (EP19)

    [Fact]
    public async Task BOM을_고치고_지우면_기록이_남는다()
    {
        var line = await _api.RegisterBomLineAsync("FG-100", 20, "RM-PCB", 5);
        var changed = await _api.ChangeBomLineAsync(line, 1);
        Assert.Equal(1, changed.QtyPer);
        Assert.Equal(1, Assert.Single(await _api.GetBomAsync("FG-100")).QtyPer);

        // 처음에 보던 수량(5)으로는 고칠 수도 지울 수도 없다
        foreach (var stale in new Func<Task>[] { () => _api.ChangeBomLineAsync(line, 3), () => _api.RemoveBomLineAsync(line) })
            Assert.Contains("먼저 BOM 을 바꿨습니다", (await Assert.ThrowsAsync<ApiException>(stale)).Message);
        foreach (var bad in new[] { 0, 1001 })
            await Assert.ThrowsAsync<ApiException>(() => _api.ChangeBomLineAsync(changed, bad));
        Assert.Equal(1, Assert.Single(await _api.GetBomAsync("FG-100")).QtyPer);

        await _api.RemoveBomLineAsync(changed);
        Assert.Empty(await _api.GetBomAsync("FG-100"));
        await Assert.ThrowsAsync<ApiException>(() => _api.RemoveBomLineAsync(changed));   // 이미 지웠다

        var log = await _api.GetAuditAsync(Today);
        Assert.Equal("20 공정, RM-PCB × 5 → 1", Assert.Single(log, x => x.Action == AuditAction.BomChanged).Detail);
        Assert.Equal("20 공정, RM-PCB × 1", Assert.Single(log, x => x.Action == AuditAction.BomRemoved).Detail);
    }

    [Fact]
    public async Task 동시에_고치면_한_사람만_저장된다()
    {
        var line = await _api.RegisterBomLineAsync("FG-100", 20, "RM-PCB", 5);
        var ok = await Task.WhenAll(Enumerable.Range(6, 8).Select(async qty =>
        {
            try { await _api.ChangeBomLineAsync(line, qty); return true; }
            catch (ApiException) { return false; }
        }));
        Assert.Single(ok, x => x);
        Assert.Single(await _api.GetAuditAsync(Today), x => x.Action == AuditAction.BomChanged);
    }

    [Fact]
    public async Task Lot을_만들기_전에_부족한_원자재를_알려_주고_막지는_않는다()
    {
        Assert.Empty(await _api.ForecastAsync("FG-100", 100));   // BOM 이 없으면 빈 목록

        var line = await _api.RegisterBomLineAsync("FG-100", 20, "RM-PCB", 5);
        var pcb = await _api.ReceiveMaterialAsync("RM-PCB", 500, null);
        var order = await StartedOrderAsync(300);

        var row = Assert.Single(await _api.ForecastAsync("fg-100", 100));
        Assert.Equal(("RM-PCB", "PCB 기판", 500L, 500L, 0L), (row.ItemCode, row.ItemName, row.Need, row.Available, row.Short));

        // 첫 Lot 이 500 을 쓸 예정이므로, 아직 투입하지 않았어도 둘째 Lot 은 부족하다
        var first = await _api.CreateLotAsync(order.OrderNo, "A", 100);
        row = Assert.Single(await _api.ForecastAsync("FG-100", 40));
        Assert.Equal((500L, 500L, 0L, 200L), (row.Stock, row.Reserved, row.Available, row.Short));
        var second = await _api.CreateLotAsync(order.OrderNo, "A", 40);   // 경고만 하고 만들 수 있다
        Assert.Equal(40, second.Qty);

        // 투입하면 예약이 재고에서 빠진다: 두 번 빼지 않는다
        await _api.TrackInAsync(first.LotId, null);
        await _api.TrackOutAsync(first.LotId);
        await _api.TrackInAsync(first.LotId, null, [pcb.MaterialLotId]);
        row = Assert.Single(await _api.ForecastAsync("FG-100", 10));
        Assert.Equal((0L, 200L, 50L), (row.Stock, row.Reserved, row.Short));

        // 1개당 수량을 고치면 아직 투입하지 않은 Lot 부터 바로 적용되고, 투입한 기록은 그대로다
        await _api.ChangeBomLineAsync(line, 1);
        Assert.Equal(40, Assert.Single(await _api.ForecastAsync("FG-100", 10)).Reserved);
        Assert.Equal(500, Assert.Single((await _api.ScanAsync(first.LotId)).Lot.Materials).Qty);

        foreach (var bad in new[] { 0, -1, 10_000_000 })
            await Assert.ThrowsAsync<ApiException>(() => _api.ForecastAsync("FG-100", bad));
    }

    // ------------------------------------------------------------ 입고일과 라벨 (EP20)

    [Fact]
    public async Task 입고일을_저장하고_미래는_거부한다()
    {
        var today = DateOnly.FromDateTime(Today);
        var lot = await _api.ReceiveMaterialAsync("RM-PCB", 10, null, today.AddDays(-2));
        Assert.StartsWith($"M{today:yyMMdd}-", lot.MaterialLotId);   // 번호는 등록한 날로 붙인다
        await _api.ReceiveMaterialAsync("RM-PCB", 20, null);
        Assert.Equal([today, today.AddDays(-2)], (await _api.GetMaterialLotsAsync()).Select(x => x.ReceivedOn));
        Assert.Contains("늦을 수 없습니다", (await Assert.ThrowsAsync<ApiException>(() => _api.ReceiveMaterialAsync("RM-PCB", 10, null, today.AddDays(1)))).Message);
        Assert.Contains(await _api.GetAuditAsync(Today), x => x.Action == AuditAction.MaterialReceived && x.Detail!.Contains($"입고일 {today.AddDays(-2):yyyy-MM-dd}"));
    }

    [Fact]
    public async Task 라벨을_발행하고_다시_발행할_때는_사유를_남긴다()
    {
        var pcb = await _api.ReceiveMaterialAsync("RM-PCB", 1500, "SUP-1", DateOnly.FromDateTime(Today).AddDays(-1));
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 50);
        var codes = new[] { lot.LotId, $" {pcb.MaterialLotId.ToLowerInvariant()} ", lot.LotId };   // 소문자와 중복

        Assert.Equal([0, 0], (await _api.GetLabelsAsync(codes)).Select(x => x.Issued));
        var worker = await LoginAsync(_factory, _factory.CreateClient(), "worker");
        var labels = await worker.IssueLabelsAsync(codes);
        Assert.Equal([(lot.LotId, "제품", "FG-100", 1, false), (pcb.MaterialLotId, "원자재", "RM-PCB", 1, false)],
            labels.Select(x => (x.Code, x.Kind, x.ItemCode, x.Issued, x.IsReissue)));
        Assert.Equal([new("수량", "50 EA"), new("작업지시", order.OrderNo)], labels[0].Fields);
        Assert.Equal([new("수량", "1,500 EA"), new("입고일", $"{Today.AddDays(-1):yyyy-MM-dd}"), new("공급사 Lot", "SUP-1")], labels[1].Fields);

        // 하나라도 이미 발행했으면 사유가 필요하고, 거부되면 처음인 것도 기록하지 않는다
        var second = await _api.CreateLotAsync(order.OrderNo, "A", 10);
        foreach (var reason in new[] { null, "  ", new string('가', 101) })
            await Assert.ThrowsAsync<ApiException>(() => worker.IssueLabelsAsync([second.LotId, lot.LotId], reason));
        Assert.Equal([0, 1], (await _api.GetLabelsAsync(second.LotId, lot.LotId)).Select(x => x.Issued));

        // 불량이 나와 수량이 줄어도 라벨의 수량은 처음 값 그대로다
        await worker.TrackInAsync(lot.LotId, null);
        await worker.TrackOutAsync(lot.LotId, D(3));
        var again = Assert.Single(await worker.IssueLabelsAsync([lot.LotId], " 찢어짐 "));
        Assert.True(again is { Issued: 2, IsReissue: true });
        Assert.Equal("50 EA", again.Fields[0].Value);

        var log = (await _api.GetAuditAsync(Today)).Where(x => x.Action is AuditAction.LabelIssued or AuditAction.LabelReissued).ToList();
        Assert.Equal(3, log.Count);
        Assert.Equal((AuditAction.LabelReissued, lot.LotId, "worker", "2번째, 사유: 찢어짐"), (log[0].Action, log[0].Target, log[0].UserId, log[0].Detail));
    }

    [Fact]
    public async Task 없는_번호나_너무_많은_장수는_발행하지_않는다()
    {
        var pcb = await _api.ReceiveMaterialAsync("RM-PCB", 1, null);
        foreach (var bad in new string[][] { [], [pcb.MaterialLotId, "L000000-A-0001"], [.. Enumerable.Range(0, 51).Select(x => "M" + x)] })
            await Assert.ThrowsAsync<ApiException>(() => _api.IssueLabelsAsync(bad));
        Assert.Equal(0, (await _api.GetLabelsAsync(pcb.MaterialLotId)).Single().Issued);
    }

    [Fact]
    public async Task 두_단말이_동시에_첫_라벨을_발행하면_한쪽만_된다()
    {
        var pcb = await _api.ReceiveMaterialAsync("RM-PCB", 1, null);
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
        {
            try { await _api.IssueLabelsAsync([pcb.MaterialLotId]); return ""; }
            catch (ApiException ex) { return ex.Message; }
        }));
        Assert.Single(results, "");
        Assert.All(results.Where(x => x != ""), x => Assert.Contains("이미 발행한 라벨", x));
        Assert.Equal(1, (await _api.GetLabelsAsync(pcb.MaterialLotId)).Single().Issued);
    }

    // ------------------------------------------------------------ 품질 검사와 불량 코드 (EP13)

    private async Task<string> RunningLotAsync(WorkOrderDto order, int qty)
    {
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", qty);
        await _api.TrackInAsync(lot.LotId, null);
        return lot.LotId;
    }

    [Fact]
    public async Task 불량은_코드별로_남고_파레토와_공정별_불량률로_모인다()
    {
        var order = await StartedOrderAsync(200);
        var a = await RunningLotAsync(order, 50);
        var b = await RunningLotAsync(order, 30);

        await _api.TrackOutAsync(a, new("solder", 3), new("MISSING", 1));            // SMT
        await _api.TrackOutAsync(b, new DefectCount("SOLDER", 2));
        await _api.TrackInAsync(a, null); await _api.TrackOutAsync(a);                // ASSY
        await _api.TrackInAsync(a, null);
        var info = await _api.TrackOutAsync(a, new("FUNC", 2), new("SOLDER", 1));    // INSP (검사)

        Assert.Equal(43, info.Lot.Qty);
        Assert.Equal([(10, "SOLDER", 3), (10, "MISSING", 1), (30, "FUNC", 2), (30, "SOLDER", 1)],
            info.Lot.Defects.Select(x => (x.OpSeq, x.DefectCode, x.Qty)));
        Assert.Equal((43, 9), (await _api.GetOrdersAsync()).Select(x => (x.GoodQty, x.DefectQty)).Single());

        var report = await _api.GetQualityAsync(Today, Today);
        Assert.Equal(9, report.DefectQty);
        Assert.Equal([("SOLDER", "납땜 불량", 6), ("FUNC", "기능 불량", 2), ("MISSING", "부품 누락", 1)],
            report.Pareto.Select(x => (x.Code, x.Name, x.Qty)));
        Assert.Equal([6 / 9.0, 8 / 9.0, 1.0], report.Pareto.Select(x => x.CumulativeShare), new RoundedEquality());
        Assert.Equal([(10, false, 80, 6), (20, false, 46, 0), (30, true, 46, 3)],
            report.Steps.Select(x => (x.OpSeq, x.IsInspection, x.InputQty, x.DefectQty)));
        Assert.Empty((await _api.GetQualityAsync(Today.AddDays(-3), Today.AddDays(-1))).Pareto);

        Assert.Contains(await _api.GetAuditAsync(Today), x => x.Action == AuditAction.TrackOut && x.Detail!.EndsWith("(SOLDER×3 MISSING×1)"));
    }

    private sealed class RoundedEquality : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) < 1e-9;
        public int GetHashCode(double obj) => 0;
    }

    [Fact]
    public async Task 사용할_수_없는_불량_코드는_거부하고_Lot은_그대로다()
    {
        var order = await StartedOrderAsync();
        var lot = await RunningLotAsync(order, 10);
        await _api.SetDefectCodeActiveAsync("scratch", false);

        foreach (var bad in new DefectCount[][] { [new("NOPE", 1)], [new("SCRATCH", 1)], [new("SOLDER", 0)],
                                                  [new("SOLDER", 1), new("solder", 1)], [new("SOLDER", 11)] })
            await Assert.ThrowsAsync<ApiException>(() => _api.TrackOutAsync(lot, bad));
        Assert.Equal(LotStatus.Running, (await _api.ScanAsync(lot)).Lot.Status);
        Assert.Equal(0, (await _api.GetOrdersAsync()).Single().DefectQty);

        await _api.SetDefectCodeActiveAsync("SCRATCH", true);
        Assert.Equal(9, (await _api.TrackOutAsync(lot, new DefectCount("SCRATCH", 1))).Lot.Qty);
    }

    [Fact]
    public async Task 불량_코드는_등록하고_사용_중지할_뿐_지우지_않는다()
    {
        var code = await _api.RegisterDefectCodeAsync(" bend ", " 휨 ");
        Assert.Equal(("BEND", "휨", true), (code.Code, code.Name, code.IsActive));
        foreach (var (c, n) in new[] { ("BEND", "중복"), ("bad code!", "공백"), ("X", ""), (new string('A', 21), "길다") })
            await Assert.ThrowsAsync<ApiException>(() => _api.RegisterDefectCodeAsync(c, n));
        await Assert.ThrowsAsync<ApiException>(() => _api.SetDefectCodeActiveAsync("NOPE", false));

        Assert.False((await _api.SetDefectCodeActiveAsync("BEND", false)).IsActive);
        Assert.Equal(["BEND", "ETC", "FUNC", "MISSING", "SCRATCH", "SOLDER"], (await _api.GetDefectCodesAsync()).Select(x => x.Code));
        Assert.Equal(HttpStatusCode.NotFound, (await _http.DeleteAsync("/api/defect-codes/BEND")).StatusCode);   // 삭제 주소는 없다

        var logs = await _api.GetAuditAsync(Today);
        Assert.Contains(logs, x => x.Action == AuditAction.DefectCodeRegistered && x.Target == "BEND");
        Assert.Contains(logs, x => x.Action == AuditAction.DefectCodeChanged && x.Detail == "사용 중지");

        await Assert.ThrowsAsync<ApiException>(() => _api.GetQualityAsync(Today, Today.AddDays(-1)));
        await Assert.ThrowsAsync<ApiException>(() => _api.GetQualityAsync(Today.AddDays(-40), Today));
    }

    [Fact]
    public async Task 코드_없이_수량만_있는_예전_불량도_파레토에_나온다()
    {
        var order = await StartedOrderAsync();
        var lot = await RunningLotAsync(order, 10);
        await _api.TrackOutAsync(lot, new DefectCount("SOLDER", 2));

        // EP13 이전 데이터처럼 코드 기록만 지운다 (수량은 공정 이력에 남아 있음)
        await _db.SqlAsync("DELETE FROM TB_LOT_DEFECT");

        var row = Assert.Single((await _api.GetQualityAsync(Today, Today)).Pareto);
        Assert.Equal((QualityService.Uncoded, "코드 없음 (EP13 이전)", 2), (row.Code, row.Name, row.Qty));
    }

    // ------------------------------------------------------------ 실시간 알림 (EP15)

    private LiveUpdates Listen(ApiSession session, Action heard)
    {
        var live = new LiveUpdates(new LiveOptions(_factory.Server.BaseAddress, o =>
        {
            o.Transports = HttpTransportType.LongPolling;
            o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
        }) { RetryDelay = TimeSpan.FromMilliseconds(100) }, session);
        live.Changed += () => { heard(); return Task.CompletedTask; };
        live.Start();
        return live;
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 100 && !done(); i++) await Task.Delay(50);
        Assert.True(done());
    }

    [Fact]
    public async Task 저장에_성공한_변경만_알리고_로그인은_알리지_않는다()
    {
        var count = 0;
        using var live = Listen(_api.Session, () => Interlocked.Increment(ref count));
        await UntilAsync(() => live.IsLive && count == 1);   // 연결되면 한 번 읽는다

        await _api.CreateOrderAsync("FG-100", 10);
        await UntilAsync(() => count == 2);

        await _api.LoginAsync("manager", _password);                                       // 감사 로그만 저장
        await Assert.ThrowsAsync<ApiException>(() => _api.CreateOrderAsync("FG-100", 0));  // 거절
        using (var scope = _factory.Services.CreateScope())   // DB 가 거절한 저장
        {
            scope.ServiceProvider.GetRequiredService<MesDbContext>().Items.Add(
                new Item { ItemCode = "FG-100", ItemName = "중복", ItemType = ItemType.Finished });
            await Assert.ThrowsAsync<DuplicateKeyException>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync());
        }
        await _api.GetBoardAsync();
        await Task.Delay(700);
        Assert.Equal(2, count);
    }

    [Fact]
    public async Task 한꺼번에_바뀌면_알림을_모으고_마지막_변경은_놓치지_않는다()
    {
        int count = 0, seen = 0;
        var reading = new Lock();
        var finished = false;
        using var live = Listen(_api.Session, () =>
        {
            lock (reading)
            {
                if (finished) return;
                Interlocked.Increment(ref count);
                seen = _api.GetOrdersAsync().GetAwaiter().GetResult().Count;
            }
        });
        try
        {
            await UntilAsync(() => live.IsLive && count == 1);
            for (var i = 0; i < 40; i++) await _api.CreateOrderAsync("FG-100", 1);
            await UntilAsync(() => seen == 40);
            Assert.InRange(count, 2, 20);
        }
        finally
        {
            // 남은 알림이 한 번 더 읽을 수 있다. 읽기가 끝나기를 기다리고 더 읽지 않게 해야 DB 파일을 지울 수 있다.
            lock (reading) finished = true;
        }
    }

    [Fact]
    public async Task 로그인하지_않으면_알림에_연결할_수_없다()
    {
        const string negotiate = LiveSignal.Url + "/negotiate?negotiateVersion=1";
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().PostAsync(negotiate, null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _http.PostAsync(negotiate, null)).StatusCode);

        using var live = Listen(new ApiSession(), () => { });
        await Task.Delay(500);
        Assert.False(live.IsLive);
    }

    [Fact]
    public async Task 현황판은_진행_중인_작업지시와_설비를_보여_준다()
    {
        var order = await StartedOrderAsync();
        await _api.CreateOrderAsync("FG-100", 10);   // 시작하지 않은 지시
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 50);
        await EquipAsync("SMT-01");
        await _api.TrackInAsync(lot.LotId, "smt-01");
        var board = await _api.GetBoardAsync();
        Assert.Equal((order.OrderNo, "센서 모듈", 100), (board.Orders.Single().OrderNo, board.Orders[0].ItemName, board.Orders[0].GoalQty));
        Assert.Equal((EquipmentState.Running, lot.LotId), (board.Equipments.Single().State, board.Equipments[0].LotId));
    }

    // ------------------------------------------------------------ 근무 달력 (EP14)

    private static readonly DateOnly Nov = new(2026, 11, 1), Xmas = new(2026, 12, 25);

    private async Task<DayPlan> PlanAsync(DateOnly date) => (await _api.GetCalendarAsync(date, date)).Days.Single();

    [Fact]
    public async Task 휴일_특근_휴식을_바꾸면_계획_시간이_달라지고_기록이_남는다()
    {
        Assert.Equal(480, (await PlanAsync(Xmas)).PlannedMinutes);   // 금요일
        await _api.SetSpecialDayAsync(Xmas, " 성탄절 ");
        Assert.Equal(("성탄절", 0), ((await PlanAsync(Xmas)).Name, (await PlanAsync(Xmas)).PlannedMinutes));
        await _api.SetSpecialDayAsync(Xmas, "특근", new(9, 0), new(12, 0));   // 같은 날짜는 바꾼다
        Assert.Equal(180, (await PlanAsync(Xmas)).PlannedMinutes);
        await _api.RemoveSpecialDayAsync(Xmas);
        await Assert.ThrowsAsync<ApiException>(() => _api.RemoveSpecialDayAsync(Xmas));

        var rest = await _api.AddBreakAsync("오후 휴식", new(15, 0), new(15, 20));
        Assert.Equal(460, (await PlanAsync(Xmas)).PlannedMinutes);
        await _api.RemoveBreakAsync(rest.Id);
        await _api.SetPatternAsync(DayOfWeek.Friday, true, new(8, 0), new(17, 0));
        var stop = await _api.AddStopAsync(Xmas.ToDateTime(new(8, 0)), Xmas.ToDateTime(new(9, 0)), " ", "정기 점검");
        Assert.Null(stop.Equipment);
        Assert.Equal(420, (await PlanAsync(Xmas)).PlannedMinutes);
        await _api.RemoveStopAsync(stop.Id);
        Assert.Equal(480, (await PlanAsync(Xmas)).PlannedMinutes);

        var logs = (await _api.GetAuditAsync(Today)).Where(x => x.Action == AuditAction.CalendarChanged).ToList();
        Assert.Equal(8, logs.Count);
        Assert.Contains(logs, x => x.Target == "2026-12-25" && x.Detail == "휴일 성탄절");
        Assert.All(logs, x => Assert.Equal("manager", x.UserId));
    }

    [Fact]
    public async Task 잘못된_달력은_거부하고_아무것도_바꾸지_않는다()
    {
        TimeOnly nine = new(9, 0), ten = new(10, 0);
        var day = Xmas.ToDateTime(nine);
        foreach (var bad in new Func<Task>[]
        {
            () => _api.SetPatternAsync(DayOfWeek.Monday, true, ten, nine),
            () => _api.AddBreakAsync("", nine, ten),
            () => _api.AddBreakAsync("겹침", new(12, 30), new(13, 30)),
            () => _api.SetSpecialDayAsync(Xmas, "특근", nine, null),
            () => _api.SetSpecialDayAsync(Xmas, "특근", nine, nine),
            () => _api.SetSpecialDayAsync(Xmas, new string('가', 51)),
            () => _api.AddStopAsync(day, day, null, "점검"),
            () => _api.AddStopAsync(day, day.AddDays(63), null, "점검"),
            () => _api.AddStopAsync(day, day.AddHours(1), null, " "),
            () => _api.GetCalendarAsync(Nov, Nov.AddDays(-1)),
            () => _api.GetCalendarAsync(Nov, Nov.AddDays(62)),
        }) await Assert.ThrowsAsync<ApiException>(bad);

        var data = await _api.GetCalendarAsync(Xmas, Xmas);
        Assert.Equal((1, 0, 0), (data.Breaks.Count, data.SpecialDays.Count, data.Stops.Count));
        Assert.DoesNotContain(await _api.GetAuditAsync(Today), x => x.Action == AuditAction.CalendarChanged);
    }

    [Theory]
    [InlineData("http", "127.0.0.1", true)]
    [InlineData("http", "::1", true)]
    [InlineData("http", "192.168.0.20", false)]
    [InlineData("https", "192.168.0.20", true)]
    public void 다른_PC에서는_HTTPS만_허용한다(string scheme, string ip, bool allowed)
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = scheme;
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        Assert.Equal(allowed, RequireHttps.IsAllowed(context));
    }

    // ------------------------------------------------------------ SQL Server 와 서비스 운영 (EP17)

    [Fact]
    public async Task 상태_확인은_로그인_없이_되고_상태만_알려_준다()
    {
        using var http = _factory.CreateClient();
        Assert.Equal("ok", await http.GetStringAsync("/health"));
    }

    [Fact]
    public async Task 원자재를_많이_투입해_기록이_길어져도_투입된다()
    {
        await _api.RegisterBomLineAsync("FG-100", 10, "RM-PCB", 1);
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 40);
        var materials = new List<string>();
        for (var i = 0; i < 40; i++) materials.Add((await _api.ReceiveMaterialAsync("RM-PCB", 1, null)).MaterialLotId);

        var info = await _api.TrackInAsync(lot.LotId, null, materials);
        Assert.Equal(40, info.Lot.Materials.Count);   // 실제 기록은 모두 남고
        var log = (await _api.GetAuditAsync(Today)).Single(x => x.Action == AuditAction.TrackIn);
        Assert.Equal(AuditLog.MaxDetail, log.Detail!.Length);   // 설명만 줄어든다
        Assert.EndsWith("…", log.Detail);
    }
}
