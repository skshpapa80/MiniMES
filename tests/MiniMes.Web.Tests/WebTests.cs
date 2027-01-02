using System.Globalization;
using MiniMes.Core.Quality;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MiniMes.ApiClient;
using MiniMes.Contracts;
using MiniMes.Core.Calendar;
using MiniMes.Core.Equipments;
using MiniMes.Core.Dashboard;
using MiniMes.Core.Items;
using MiniMes.Core.Services;
using Microsoft.AspNetCore.DataProtection;
using MiniMes.Core.Users;
using MiniMes.Core.WorkOrders;
using MiniMes.Web.Components;
using MiniMes.Web.Components.Pages;

namespace MiniMes.Web.Tests;

/// <summary>브라우저 없이 화면을 그리고, 메모리에 띄운 API 서버에 연결한다.</summary>
public sealed class WebTests : BunitContext
{
    private readonly SqliteConnection _keepAlive;
    private readonly WebApplicationFactory<MiniMes.Api.ScopedRunner> _factory;
    private readonly MesApiClient _api;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero));
    private readonly BreakableHandler _network;
    private readonly LiveNetwork _live = new();
    private readonly ApiSession _session = new();

    public WebTests()
    {
        var connection = $"Data Source=web-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        _keepAlive = new SqliteConnection(connection);
        _keepAlive.Open();
        _factory = new WebApplicationFactory<MiniMes.Api.ScopedRunner>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Mes", connection);
            b.ConfigureTestServices(s =>
            {
                s.AddDataProtection().UseEphemeralDataProtectionProvider();
                s.AddSingleton<TimeProvider>(_clock);
            });
        });
        var password = Guid.NewGuid().ToString();
        _factory.Services.GetRequiredService<MiniMes.Api.ScopedRunner>()
            .RunAsync<UserService, User>(s => s.AddAsync("manager", "김관리", UserRole.Manager, password)).GetAwaiter().GetResult();
        _api = new MesApiClient(_factory.CreateClient());
        _api.LoginAsync("manager", password).GetAwaiter().GetResult();
        _network = new BreakableHandler();
        _session.SignIn(_api.Session.Token!, "김관리", UserRole.Manager);
        Services.AddSingleton(new MesApiClient(_factory.CreateDefaultClient(_network), _session));
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton(_session);
        Services.AddSingleton(new LiveOptions(_factory.Server.BaseAddress, o =>
        {
            o.Transports = HttpTransportType.LongPolling;   // 메모리 서버에는 진짜 소켓이 없다
            o.HttpMessageHandlerFactory = _ => _live.CreateHandler(_factory.Server.CreateHandler());
        }) { RetryDelay = TimeSpan.FromMilliseconds(100) });
        Services.AddTransient<LiveUpdates>();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        _factory.Dispose();
        _keepAlive.Dispose();
    }

    private sealed class BreakableHandler : DelegatingHandler
    {
        public bool Broken { get; set; }
        public int Requests { get; private set; }
        public Func<HttpRequestMessage, Task>? Before { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            if (Broken) throw new HttpRequestException("refused");
            if (Before != null) await Before(request);
            return await base.SendAsync(request, ct);
        }
    }

    /// <summary>실시간 연결이 쓰는 통신. 끊으면 기다리던 요청까지 바로 실패한다.</summary>
    private sealed class LiveNetwork
    {
        private CancellationTokenSource _up = new();
        public void Break() => _up.Cancel();
        public void Repair() => _up = new();
        public HttpMessageHandler CreateHandler(HttpMessageHandler inner) => new Handler(this) { InnerHandler = inner };

        private sealed class Handler(LiveNetwork network) : DelegatingHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                var up = network._up.Token;
                using var both = CancellationTokenSource.CreateLinkedTokenSource(ct, up);
                try { return await base.SendAsync(request, both.Token); }
                catch (OperationCanceledException) when (up.IsCancellationRequested) { throw new HttpRequestException("broken"); }
            }
        }
    }

    private async Task<WorkOrderDto> StartedOrderAsync(int goal = 100)
    {
        var order = await _api.CreateOrderAsync("FG-100", goal);
        return await _api.StartAsync(await _api.ReleaseAsync(order));
    }

    private static string Text(IRenderedComponent<IComponent> page, string selector) => page.Find(selector).TextContent.Trim();

    // 찾기와 이벤트를 렌더러 스레드에서 한 번에 한다. 그 사이 화면이 다시 그려지면 찾은 요소가 무효가 된다.
    private static void Do(IRenderedComponent<IComponent> page, string selector, Action<IElement> act)
    {
        page.WaitForElement(selector, TimeSpan.FromSeconds(5));
        page.InvokeAsync(() => act(page.Find(selector))).GetAwaiter().GetResult();
    }

    private static void Wait(IRenderedComponent<IComponent> page, string selector, string expected) =>
        page.WaitForAssertion(() => Assert.Contains(expected, Text(page, selector)), TimeSpan.FromSeconds(5));

    private async Task EquipAsync(params string[] codes)
    {
        foreach (var code in codes) await _api.AddEquipmentAsync(code, code, "A");
    }

    private static string Enabled(IRenderedComponent<IComponent> page) => string.Join(",",
        new[] { "release", "start", "report", "complete", "close" }.Where(x => !page.Find("#" + x).HasAttribute("disabled")));

    [Fact]
    public void 작업지시를_만들고_마감까지_진행한다()
    {
        var page = Render<WorkOrdersPage>();
        page.WaitForAssertion(() => Assert.Contains("센서 모듈", page.Find("#item").TextContent));
        Assert.True(page.Find("#create").HasAttribute("disabled"));

        Do(page, "#item", x => x.Change("FG-100"));
        Do(page, "#goal", x => x.Change("100"));
        Do(page, "#create", x => x.Click());
        Wait(page, "#message", "만들었습니다: WO-261130-0001");
        Assert.Equal("release", Enabled(page));

        Do(page, "#release", x => x.Click());
        Wait(page, "#message", "확정:");
        Assert.Equal("start", Enabled(page));
        Do(page, "#start", x => x.Click());
        Wait(page, "#message", "작업 시작:");
        Assert.Equal("report,complete", Enabled(page));

        Do(page, "#good", x => x.Change("40"));
        Do(page, "#defect", x => x.Change("2"));
        Do(page, "#report", x => x.Click());
        Wait(page, "#message", "실적 등록:");
        Wait(page, "tr.selected", "40%");
        Assert.Equal("", page.Find("#good").GetAttribute("value") ?? "");

        Do(page, "#complete", x => x.Click());
        Wait(page, "#message", "완료:");
        Assert.Equal("close", Enabled(page));
        Do(page, "#close", x => x.Click());
        Wait(page, "#message", "마감:");
        Assert.Equal("", Enabled(page));
    }

    [Fact]
    public async Task 다른_단말이_먼저_바꿨으면_안내하고_최신_상태를_보여_준다()
    {
        var order = await _api.CreateOrderAsync("FG-100", 10);
        var page = Render<WorkOrdersPage>();
        page.WaitForElement("#orders tbody tr").Click();
        await _api.ReleaseAsync(order);

        Do(page, "#release", x => x.Click());
        Wait(page, "#message", "다른 단말에서 먼저");
        Assert.Contains("error", page.Find("#message").ClassName);
        page.WaitForAssertion(() => Assert.Equal("start", Enabled(page)));
    }

    [Fact]
    public async Task 걸러서_보이지_않는_작업지시는_바꿀_수_없다()
    {
        await _api.CreateOrderAsync("FG-100", 10);
        var page = Render<WorkOrdersPage>();
        page.WaitForElement("#orders tbody tr").Click();
        page.WaitForAssertion(() => Assert.Equal("release", Enabled(page)));
        Do(page, "#filter", x => x.Change("Closed"));
        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#orders tbody tr")));
        Assert.Equal("", Enabled(page));
    }

    [Fact]
    public async Task 처리하는_동안에는_버튼을_다시_누를_수_없다()
    {
        await _api.CreateOrderAsync("FG-100", 10);
        var page = Render<WorkOrdersPage>();
        page.WaitForElement("#orders tbody tr").Click();

        var gate = new TaskCompletionSource();
        _network.Before = r => r.Method == HttpMethod.Post ? gate.Task : Task.CompletedTask;
        var before = _network.Requests;
        Do(page, "#release", x => x.Click());
        page.WaitForAssertion(() => Assert.True(page.Find("#release").HasAttribute("disabled")));
        Assert.Equal(before + 1, _network.Requests);
        gate.SetResult();
        Wait(page, "#message", "확정:");
    }

    [Fact]
    public async Task Lot을_만들고_한도를_넘으면_안내한다()
    {
        var order = await StartedOrderAsync();
        var page = Render<LotsPage>();
        page.WaitForAssertion(() => Assert.Contains(order.OrderNo, page.Find("#order").TextContent));
        Do(page, "#order", x => x.Change(order.OrderNo));
        Do(page, "#qty", x => x.Input("60"));
        Do(page, "#create", x => x.Click());
        Wait(page, "#message", "L261130-A-0001");

        Do(page, "#qty", x => x.Input("60"));
        Do(page, "#create", x => x.Click());
        Wait(page, "#message", "더 만들 수 있는 수량: 40");
        Assert.Equal("60", page.Find("#qty").GetAttribute("value"));   // 입력값 유지
    }

    /// <summary>저장은 서버까지 가고, 바로 뒤의 조회만 실패한다. 실패로 보이면 사용자가 다시 누른다.</summary>
    private void BreakReads() => _network.Before = r =>
        r.Method == HttpMethod.Get ? throw new HttpRequestException("refused") : Task.CompletedTask;

    private void WaitSaved(IRenderedComponent<IComponent> page, string expected)
    {
        Wait(page, "#message", expected);
        Wait(page, "#message", "다시 읽지 못했습니다");
        Assert.DoesNotContain("error", page.Find("#message").ClassName ?? "");
        _network.Before = null;
    }

    [Fact]
    public async Task 저장한_뒤_조회가_실패해도_저장했다고_알린다()
    {
        var order = await StartedOrderAsync();

        var orders = Render<WorkOrdersPage>();
        Do(orders, "#item", x => x.Change("FG-100"));
        Do(orders, "#goal", x => x.Change("30"));
        BreakReads();
        Do(orders, "#create", x => x.Click());
        WaitSaved(orders, "작업지시를 만들었습니다");
        Assert.True(orders.Find("#create").HasAttribute("disabled"));   // 같은 지시를 또 만들 수 없다
        Assert.Equal(2, (await _api.GetOrdersAsync()).Count);

        var lots = Render<LotsPage>();
        lots.WaitForElement("#line option");   // 라인 목록까지 읽은 뒤에 끊는다
        Do(lots, "#order", x => x.Change(order.OrderNo));
        Do(lots, "#qty", x => x.Input("60"));
        BreakReads();
        Do(lots, "#create", x => x.Click());
        WaitSaved(lots, "Lot을 만들었습니다");
        Assert.Single(await _api.GetLotsAsync());

        var materials = Render<MaterialsPage>();
        Do(materials, "#recv-item", x => x.Change("RM-PCB"));
        Do(materials, "#recv-qty", x => x.Change("500"));
        BreakReads();
        Do(materials, "#receive", x => x.Click());
        WaitSaved(materials, "입고했습니다");
        Assert.Single(await _api.GetMaterialLotsAsync());

        var quality = Render<QualityPage>();
        Do(quality, "#code", x => x.Change("bend"));
        Do(quality, "#name", x => x.Change("휨"));
        BreakReads();
        Do(quality, "#add-code", x => x.Click());
        WaitSaved(quality, "불량 코드를 등록했습니다");

        var calendar = Render<CalendarPage>();
        Do(calendar, "#stop-reason", x => x.Change("노즐 교체"));
        BreakReads();
        Do(calendar, "#add-stop", x => x.Click());
        WaitSaved(calendar, "계획 정지를 등록했습니다");
    }

    [Fact]
    public async Task 상태를_바꾼_뒤_조회가_실패해도_바꿨다고_알린다()
    {
        await _api.CreateOrderAsync("FG-100", 10);
        var page = Render<WorkOrdersPage>();
        Do(page, "tbody tr", x => x.Click());
        BreakReads();
        Do(page, "#release", x => x.Click());
        WaitSaved(page, "확정:");
    }

    [Fact]
    public async Task POP에서_세_공정을_마친다()
    {
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 50);
        await EquipAsync("SMT-01", "ASSY-02");
        var page = Render<PopPage>();

        Do(page, "#barcode", x => x.Change($" {lot.LotId.ToLowerInvariant()} "));
        Do(page, "form", x => x.Submit());
        Wait(page, "#step", "- → SMT 실장");
        Assert.Equal("", page.Find("#barcode").GetAttribute("value") ?? "");

        foreach (var (eq, defect) in new[] { ("SMT-01", ""), ("ASSY-02", "2"), ("", "") })
        {
            Do(page, "#equipment", x => x.Change(eq));
            Do(page, "#track-in", x => x.Click());
            Wait(page, "#message", "투입:");
            Assert.Equal("", page.Find("#equipment").GetAttribute("value") ?? "");   // 다음 공정에 남지 않음
            if (defect != "") Do(page, "#defect-MISSING", x => x.Change(defect));
            Do(page, "#track-out", x => x.Click());
            Wait(page, "#message", "완료:");
        }

        Assert.Equal("48 / 종료", Text(page, "#status"));
        Assert.True(page.Find("#track-in").HasAttribute("disabled"));
        var info = await _api.ScanAsync(lot.LotId);
        Assert.Equal(["SMT-01", "ASSY-02", null], info.Lot.Histories.Select(x => x.EquipmentCode));
        Assert.Equal((48, 2), (await _api.GetOrdersAsync()).Select(x => (x.GoodQty, x.DefectQty)).Single());
        Assert.Equal(("MISSING", 20, 2), info.Lot.Defects.Select(x => (x.DefectCode, x.OpSeq, x.Qty)).Single());
        Assert.Contains("(MISSING 2)", page.Find("table.history").TextContent);
    }

    [Fact]
    public async Task POP에서_없는_Lot을_스캔하면_이전_Lot을_지운다()
    {
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 5);
        var page = Render<PopPage>();
        Do(page, "#barcode", x => x.Change(lot.LotId));
        Do(page, "form", x => x.Submit());
        Wait(page, "#lot", lot.LotId);

        Do(page, "#barcode", x => x.Change("NO-LOT"));
        Do(page, "form", x => x.Submit());
        Wait(page, "#message", "등록되지 않은 Lot");
        Assert.Equal("-", Text(page, "#lot"));
        Assert.True(page.Find("#track-in").HasAttribute("disabled"));
    }

    [Fact]
    public async Task 투입이_거부되면_최신_상태를_보여_주고_입력을_유지한다()
    {
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 5);
        var page = Render<PopPage>();
        Do(page, "#barcode", x => x.Change(lot.LotId));
        Do(page, "form", x => x.Submit());
        Wait(page, "#lot", lot.LotId);
        await EquipAsync("EQ-9", "SMT-01");
        await _api.TrackInAsync(lot.LotId, "EQ-9");

        Do(page, "#equipment", x => x.Change("SMT-01"));
        Do(page, "#track-in", x => x.Click());
        Wait(page, "#message", "이미 투입된 Lot");
        Wait(page, "#status", "5 / 진행");
        Assert.Equal("SMT-01", page.Find("#equipment").GetAttribute("value"));
    }

    [Fact]
    public async Task 품목명에_태그가_있어도_글자로만_보인다()
    {
        await _api.RegisterItemAsync("FG-X", "<script>alert(1)</script>", ItemType.Finished, null, "EA", "R-FG100");
        var page = Render<WorkOrdersPage>();
        page.WaitForAssertion(() => Assert.Contains("&lt;script&gt;", page.Markup));
        Assert.Empty(page.FindAll("script"));
    }

    [Fact]
    public void 서버가_꺼져_있으면_화면에_안내하고_다시_연결되면_지운다()
    {
        _network.Broken = true;
        foreach (var page in new IRenderedComponent<IComponent>[] { Render<WorkOrdersPage>(), Render<LotsPage>(), Render<DashboardPage>() })
            Wait(page, "#message", "서버에 연결할 수 없습니다");

        var pop = Render<PopPage>();
        Do(pop, "#barcode", x => x.Change("L1"));
        Do(pop, "form", x => x.Submit());
        Wait(pop, "#message", "서버에 연결할 수 없습니다");

        var dashboard = Render<DashboardPage>();
        Wait(dashboard, "#message", "서버에 연결할 수 없습니다");
        _network.Broken = false;
        Do(dashboard, "#refresh", x => x.Click());
        dashboard.WaitForElement("#oee");
        Assert.Equal("", Text(dashboard, "#message"));
    }

    [Fact]
    public async Task 연결이_끊어지면_대시보드는_10초마다_갱신하고_닫으면_멈춘다()
    {
        _live.Break();
        var page = Render<DashboardPage>();
        page.WaitForElement("#oee");
        Assert.Equal("-", Text(page, "#oee"));

        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 30);
        await EquipAsync("SMT-01");
        await _api.TrackInAsync(lot.LotId, "SMT-01");
        _clock.Advance(TimeSpan.FromMinutes(10));
        await _api.TrackOutAsync(lot.LotId, new DefectCount("SOLDER", 3));
        _clock.Advance(TimeSpan.FromSeconds(10));
        page.WaitForAssertion(() => Assert.Contains("90.0%", page.Markup), TimeSpan.FromSeconds(5));

        await DisposeComponentsAsync();
        var requests = _network.Requests;
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Task.Delay(300);
        Assert.Equal(requests, _network.Requests);
    }

    [Fact]
    public async Task 늦게_도착한_이전_날짜의_결과는_버린다()
    {
        var page = Render<DashboardPage>();
        Wait(page, "#live", "● 실시간");

        var slow = new TaskCompletionSource();
        _network.Before = r => r.RequestUri!.Query.Contains("2026-11-20") ? slow.Task : Task.CompletedTask;
        var first = page.Find("#date").ChangeAsync(new ChangeEventArgs { Value = "2026-11-20" });
        await page.Find("#date").ChangeAsync(new ChangeEventArgs { Value = "2026-11-21" });
        slow.SetResult();
        await first;

        Assert.Equal("2026-11-21", page.Find("#date").GetAttribute("value"));
        Assert.Equal(new DateTime(2026, 11, 21), ((DashboardData)typeof(DashboardPage)
            .GetField("_data", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(page.Instance)!).Date);
    }

    [Theory]
    [InlineData("ko-KR")]
    [InlineData("de-DE")]   // 소수점을 쉼표로 쓰는 나라
    public void 그래프_좌표는_나라_설정과_상관없고_값이_없으면_선을_끊는다(string culture)
    {
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        HourlyOee P(int hour, double? oee) => new(hour, new OeeResult(oee, 1, 1));
        var chart = Render<HourlyChart>(p => p
            .Add(x => x.Points, [P(9, 0.333), P(10, 0.5), P(11, null), P(12, 0.7), P(13, 0.123)])
            .Add(x => x.Target, 0.85));

        Assert.Equal(2, chart.FindAll("line.series").Count);   // 9-10, 12-13
        Assert.Equal(4, chart.FindAll("circle").Count);
        Assert.All(chart.FindAll("circle"), x => Assert.DoesNotContain(",", x.GetAttribute("cy")));
        Assert.Equal("12%", chart.Find("text.label").TextContent);

        chart.FindAll("rect.hit")[1].MouseEnter();
        Assert.Contains("10시~11시 · 계획 60분 · OEE 50%", chart.Find(".tip").TextContent);
    }

    [Fact]
    public async Task 작업자에게는_등록_화면이_보이지_않고_버튼이_꺼진다()
    {
        var order = await StartedOrderAsync();
        _session.SignIn(_api.Session.Token!, "이작업", UserRole.Operator);
        var page = Render<WorkOrdersPage>();
        page.WaitForElement("#orders tbody tr").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("tr.selected")));
        Assert.Equal("", Enabled(page));
        Assert.Empty(page.FindAll("#create"));
        Assert.Empty(Render<LotsPage>().FindAll("#create"));
    }

    [Fact]
    public async Task 변경_기록에서_누가_무엇을_했는지_본다()
    {
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 10);
        await EquipAsync("EQ-01");
        await _api.TrackInAsync(lot.LotId, "EQ-01");

        var page = Render<AuditPage>();
        Wait(page, "#message", "건");
        var rows = page.FindAll("#audit tbody tr").Select(x => x.TextContent).ToList();
        Assert.Contains(rows, x => x.Contains("manager") && x.Contains("공정 투입") && x.Contains(lot.LotId) && x.Contains("EQ-01"));
        Assert.Contains(rows, x => x.Contains("서버 관리 명령") && x.Contains("사용자 추가"));   // 생성자의 계정 추가
        Assert.Contains("공정 투입", rows[0]);   // 최근 것부터

        Do(page, "#user-filter", x => x.Change("nobody"));
        Do(page, "form", x => x.Submit());
        Wait(page, "#message", "기록이 없습니다");
        Assert.Empty(page.FindAll("#audit tbody tr"));

        var lots = Render<LotsPage>();
        lots.WaitForElement("#lots tbody tr").Click();
        lots.WaitForAssertion(() => Assert.Contains("manager", lots.Find("table.history tbody tr").TextContent));
    }

    [Fact]
    public async Task POP에서_원자재_Lot을_스캔해_투입하고_추적한다()
    {
        await _api.RegisterBomLineAsync("FG-100", 10, "RM-PCB", 2);
        var pcb = await _api.ReceiveMaterialAsync("RM-PCB", 100, "SUP-1");
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 20);

        var pop = Render<PopPage>();
        Do(pop, "#barcode", x => x.Change(lot.LotId));
        Do(pop, "form", x => x.Submit());
        Wait(pop, "#needs", "RM-PCB 40개");

        Do(pop, "#track-in", x => x.Click());
        Wait(pop, "#message", "원자재가 부족");

        Do(pop, "#materials", x => x.Change($" {pcb.MaterialLotId} "));
        Do(pop, "#track-in", x => x.Click());
        Wait(pop, "#message", "투입");
        pop.WaitForAssertion(() => Assert.Contains(pcb.MaterialLotId, pop.Find("table.materials").TextContent));
        Assert.Empty(pop.FindAll("#needs"));

        var page = Render<MaterialsPage>();
        page.WaitForElement("#materials tbody tr");
        Assert.Contains("60", page.Find("#materials tbody tr").TextContent);   // 잔량 100 - 40
        Do(page, "#trace-id", x => x.Change(pcb.MaterialLotId));
        Do(page, "form", x => x.Submit());
        Wait(page, "#message", "제품 Lot 1건");
        Assert.Contains(lot.LotId, page.Find("#usages tbody tr").TextContent);
    }

    [Fact]
    public void 원자재_화면에서_입고한다()
    {
        var page = Render<MaterialsPage>();
        page.WaitForElement("#recv-item option[value='RM-PCB']");
        Do(page, "#recv-item", x => x.Change("RM-PCB"));
        Do(page, "#recv-qty", x => x.Change("500"));
        Do(page, "#receive", x => x.Click());
        Wait(page, "#message", "입고했습니다");
        Assert.Contains("500", page.Find("#materials tbody tr").TextContent);

        _session.SignIn(_api.Session.Token!, "이작업", UserRole.Operator);
        Assert.Empty(Render<MaterialsPage>().FindAll("#receive"));
    }

    // ------------------------------------------------------------ 입고일과 라벨 (EP20)

    [Fact]
    public async Task 어제_받은_원자재를_입고일을_고쳐_등록한다()
    {
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        var page = Render<MaterialsPage>();
        page.WaitForElement("#recv-item option[value='RM-PCB']");
        Assert.Equal($"{today:yyyy-MM-dd}", page.Find("#recv-date").GetAttribute("value"));
        Assert.Equal($"{today:yyyy-MM-dd}", page.Find("#recv-date").GetAttribute("max"));
        Do(page, "#recv-item", x => x.Change("RM-PCB"));
        Do(page, "#recv-qty", x => x.Change("500"));
        Do(page, "#recv-date", x => x.Change($"{today.AddDays(-1):yyyy-MM-dd}"));
        Do(page, "#receive", x => x.Click());
        Wait(page, "#message", $"입고일 {today.AddDays(-1):yyyy-MM-dd}");
        Wait(page, "#materials tbody tr", $"{today.AddDays(-1):yyyy-MM-dd}");

        Assert.Equal($"{today:yyyy-MM-dd}", page.Find("#recv-date").GetAttribute("value"));   // 다음 입고는 다시 오늘부터

        // 입고한 Lot 이 골라져 있어 바로 라벨로 간다
        var lot = Assert.Single(await _api.GetMaterialLotsAsync());
        Assert.Equal("labels?code=" + lot.MaterialLotId, page.Find("#to-labels").GetAttribute("href"));
        Do(page, "#materials input[type=checkbox]", x => x.Change(false));
        Assert.Empty(page.FindAll("#to-labels"));
    }

    [Fact]
    public async Task 자정을_넘긴_화면은_어제_날짜로_입고하지_않는다()
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("night", TimeSpan.FromHours(13), "night", "night"));   // 지금은 밤 10시
        var page = Render<MaterialsPage>();
        page.WaitForElement("#recv-item option[value='RM-PCB']");
        Do(page, "#recv-item", x => x.Change("RM-PCB"));
        Do(page, "#recv-qty", x => x.Change("500"));
        _clock.Advance(TimeSpan.FromHours(3));
        Do(page, "#receive", x => x.Click());
        Wait(page, "#message", "날짜가 바뀌었습니다");
        Assert.Empty(await _api.GetMaterialLotsAsync());

        Do(page, "#receive", x => x.Click());
        Wait(page, "#message", "입고했습니다");
        Assert.Equal(DateOnly.FromDateTime(_clock.GetLocalNow().DateTime), (await _api.GetMaterialLotsAsync()).Single().ReceivedOn);
    }

    private IRenderedComponent<LabelsPage> OpenLabels(params string[] codes)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("labels?" + string.Join("&", codes.Select(x => "code=" + x)));
        return Render<LabelsPage>();
    }

    [Fact]
    public async Task 라벨을_발행하면_기록한_뒤_인쇄_창을_연다()
    {
        var print = JSInterop.SetupVoid("printSoon").SetVoidResult();
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 20);
        var pcb = await _api.ReceiveMaterialAsync("RM-PCB", 100, "<b>SUP</b>");

        var page = OpenLabels(lot.LotId);
        page.WaitForElement(".label");
        Do(page, "#label-code", x => x.Change(pcb.MaterialLotId));
        Do(page, "form", x => x.Submit());
        page.WaitForAssertion(() => Assert.Equal([lot.LotId, pcb.MaterialLotId], page.FindAll(".label strong").Select(x => x.TextContent)), TimeSpan.FromSeconds(5));
        Assert.Contains("<b>SUP</b>", page.FindAll(".label")[1].TextContent);
        Assert.Empty(page.FindAll("#reason, .label em"));
        Assert.Empty(print.Invocations);

        Do(page, "#issue", x => x.Click());
        Wait(page, "#message", "2장을 발행했습니다");
        page.WaitForAssertion(() => Assert.Single(print.Invocations));
        Assert.Empty(page.FindAll(".label em"));   // 첫 발행에는 재발행 표시가 없다

        // 다시 뽑으려면 사유가 있어야 한다
        Assert.True(page.Find("#issue").HasAttribute("disabled"));
        Do(page, "#reason", x => x.Input("찢어짐"));
        Do(page, "#issue", x => x.Click());
        page.WaitForAssertion(() => Assert.Equal(["재발행 2", "재발행 2"], page.FindAll(".label em").Select(x => x.TextContent)), TimeSpan.FromSeconds(5));
        page.WaitForAssertion(() => Assert.Equal(2, print.Invocations.Count));
    }

    [Fact]
    public async Task 다른_단말이_먼저_발행했으면_인쇄하지_않고_사유를_묻는다()
    {
        var print = JSInterop.SetupVoid("printSoon").SetVoidResult();
        var pcb = await _api.ReceiveMaterialAsync("RM-PCB", 100, null);
        var page = OpenLabels(pcb.MaterialLotId);
        page.WaitForElement(".label");
        await _api.IssueLabelsAsync([pcb.MaterialLotId]);

        Do(page, "#issue", x => x.Click());
        Wait(page, "#message", "이미 발행한 라벨");
        page.WaitForElement("#reason", TimeSpan.FromSeconds(5));
        Assert.Empty(print.Invocations);
    }

    [Fact]
    public void QR을_다시_읽으면_같은_번호가_나온다() =>
        Assert.All(Enumerable.Range(1, 50).SelectMany(i => new[] { $"M270101-{i:D4}", $"L270101-ABC-{i:D4}" }), code => Assert.Equal(code, ReadQr(code)));

    private static string? ReadQr(string code)
    {
        var (data, size) = QrPath.Create(code);
        Assert.Equal(29, size);   // 가장 작은 QR(21칸) + 여백
        const int scale = 8;
        var pixels = Enumerable.Repeat((byte)255, size * size * scale * scale).ToArray();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(data, @"M(\d+),(\d+)h(\d+)v1h-\3z"))
        {
            var (x, y, w) = (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value));
            for (var py = y * scale; py < (y + 1) * scale; py++)
                for (var px = x * scale; px < (x + w) * scale; px++) pixels[py * size * scale + px] = 0;
        }
        var image = new ZXing.RGBLuminanceSource(pixels, size * scale, size * scale, ZXing.RGBLuminanceSource.BitmapFormat.Gray8);
        return new ZXing.QrCode.QRCodeReader().decode(new ZXing.BinaryBitmap(new ZXing.Common.HybridBinarizer(image)))?.Text;
    }

    // ------------------------------------------------------------ 휴대폰 카메라 스캔 (EP21)

    private BunitJSModuleInterop Camera(string openResult = "")
    {
        var module = JSInterop.SetupModule("./scanner.js");
        module.Setup<string>("open", _ => true).SetResult(openResult);
        module.SetupVoid("close", _ => true).SetVoidResult();
        return module;
    }

    /// <summary>브라우저의 scanner.js 가 QR 을 읽었을 때처럼 부른다.</summary>
    private static Task<bool?> Shoot(IRenderedComponent<PopPage> pop, string text)
    {
        var camera = pop.FindComponent<QrCamera>();
        return camera.InvokeAsync(() => camera.Instance.ScannedAsync(text));
    }

    private static string Value(IRenderedComponent<IComponent> page, string selector) => page.Find(selector).GetAttribute("value") ?? "";

    [Fact]
    public async Task 카메라로_제품과_원자재를_찍으면_알맞은_칸에_들어간다()
    {
        var js = Camera();
        await _api.RegisterBomLineAsync("FG-100", 10, "RM-PCB", 1);
        var (one, two) = (await _api.ReceiveMaterialAsync("RM-PCB", 30, null), await _api.ReceiveMaterialAsync("RM-PCB", 30, null));
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 50);
        var pop = Render<PopPage>();
        Assert.True(pop.Find("video").HasAttribute("hidden"));

        Do(pop, "#camera", x => x.Click());
        pop.WaitForAssertion(() => Assert.False(pop.Find("video").HasAttribute("hidden")));
        Assert.False(await Shoot(pop, one.MaterialLotId));              // 어느 제품에 넣을지 아직 모른다
        Assert.Contains("먼저 스캔", Text(pop, "#camera-message"));

        Assert.True(await Shoot(pop, lot.LotId));
        Assert.Equal(lot.LotId, Text(pop, "#lot"));
        Assert.Empty(js.Invocations["close"]);                          // 원자재를 더 찍어야 하므로 켜 둔다

        Assert.True(await Shoot(pop, one.MaterialLotId));
        Assert.False(await Shoot(pop, one.MaterialLotId));
        Assert.Contains("이미 넣은", Text(pop, "#camera-message"));
        Assert.True(await Shoot(pop, two.MaterialLotId));
        Assert.Equal($"{one.MaterialLotId} {two.MaterialLotId}", Value(pop, "#materials"));
        Assert.Equal(lot.LotId, Text(pop, "#lot"));

        Do(pop, "#track-in", x => x.Click());
        Wait(pop, "#message", "투입:");
        Assert.Single(JSInterop.Invocations["Blazor._internal.domWrapper.focus"]);   // 처음 한 번뿐. 휴대폰 키보드가 올라오지 않는다
        Assert.Equal([one.MaterialLotId, two.MaterialLotId], (await _api.ScanAsync(lot.LotId)).Lot.Materials.Select(x => x.MaterialLotId).Order());
        Assert.False(await Shoot(pop, one.MaterialLotId));
        Assert.Contains("완료한 뒤에", Text(pop, "#camera-message"));
    }

    [Fact]
    public async Task 같은_제품을_다시_찍어도_넣어_둔_원자재를_지우지_않는다()
    {
        Camera();
        await _api.RegisterBomLineAsync("FG-100", 10, "RM-PCB", 1);
        await _api.RegisterBomLineAsync("FG-100", 20, "RM-PCB", 1);
        var pcb = await _api.ReceiveMaterialAsync("RM-PCB", 100, null);
        var order = await StartedOrderAsync();
        var (lot, other) = (await _api.CreateLotAsync(order.OrderNo, "A", 5), await _api.CreateLotAsync(order.OrderNo, "A", 5));
        await EquipAsync("SMT-01", "SMT-02");
        var pop = Render<PopPage>();
        Do(pop, "#camera", x => x.Click());
        await Shoot(pop, lot.LotId);
        await Shoot(pop, pcb.MaterialLotId);
        Do(pop, "#equipment", x => x.Change("SMT-01"));

        Assert.True(await Shoot(pop, lot.LotId));
        Assert.Equal((pcb.MaterialLotId, "SMT-01"), (Value(pop, "#materials"), Value(pop, "#equipment")));

        // 다른 단말에서 다음 공정으로 넘어갔으면 옛 입력을 쓰지 않는다
        await _api.TrackInAsync(lot.LotId, "SMT-02", [pcb.MaterialLotId]);
        await _api.TrackOutAsync(lot.LotId, []);
        await Shoot(pop, lot.LotId);
        Assert.Equal(("", ""), (Value(pop, "#materials"), Value(pop, "#equipment")));

        await Shoot(pop, pcb.MaterialLotId);
        await Shoot(pop, other.LotId);   // 다른 Lot 이면 비운다
        Assert.Equal("", Value(pop, "#materials"));
    }

    [Fact]
    public async Task 다른_QR이_잡혀도_지금_Lot은_그대로_둔다()
    {
        Camera();
        await _api.RegisterBomLineAsync("FG-100", 10, "RM-PCB", 1);
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 5);
        var pop = Render<PopPage>();
        Do(pop, "#camera", x => x.Click());
        await Shoot(pop, lot.LotId);
        var before = _network.Requests;

        Assert.False(await Shoot(pop, "https://example.com/<b>"));
        Assert.Contains("라벨이 아닙니다", Text(pop, "#camera-message"));
        Assert.Equal(lot.LotId, Text(pop, "#lot"));
        Assert.Equal(before, _network.Requests);   // 서버에도 보내지 않는다
    }

    [Fact]
    public async Task 원자재가_필요_없으면_제품을_찍고_카메라를_끈다()
    {
        var js = Camera();
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 5);
        var pop = Render<PopPage>();
        Do(pop, "#camera", x => x.Click());

        Assert.False(await Shoot(pop, "L270101-A-9999"));              // 없는 Lot 이면 다시 찍게 켜 둔다
        Assert.Empty(js.Invocations["close"]);
        Assert.Equal("-", Text(pop, "#lot"));

        Assert.True(await Shoot(pop, lot.LotId));
        Assert.Single(js.Invocations["close"]);
        pop.WaitForAssertion(() => Assert.True(pop.Find("video").HasAttribute("hidden")));
        Assert.Contains(lot.LotId, Text(pop, "#message"));
    }

    [Fact]
    public async Task 처리하는_동안_찍은_것은_나중에_다시_읽게_한다()
    {
        Camera();
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 5);
        var pop = Render<PopPage>();
        Do(pop, "#camera", x => x.Click());
        var gate = new TaskCompletionSource();
        _network.Before = _ => gate.Task;

        var first = Shoot(pop, lot.LotId);
        Assert.Null(await Shoot(pop, lot.LotId));
        gate.SetResult();
        Assert.True(await first);
    }

    [Fact]
    public async Task 스캐너로_찍은_원자재도_원자재_칸으로_간다()
    {
        await _api.RegisterBomLineAsync("FG-100", 10, "RM-PCB", 1);
        var pcb = await _api.ReceiveMaterialAsync("RM-PCB", 30, null);
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 5);
        var pop = Render<PopPage>();
        foreach (var code in new[] { lot.LotId, pcb.MaterialLotId.ToLowerInvariant() })
        {
            Do(pop, "#barcode", x => x.Change(code));
            Do(pop, "form", x => x.Submit());
            Wait(pop, "#message", code.ToUpperInvariant());
        }
        Assert.Equal(pcb.MaterialLotId, Value(pop, "#materials"));
        Assert.Equal("", Value(pop, "#barcode"));
    }

    [Theory]
    [InlineData("InsecureContext", "HTTPS")]
    [InlineData("NotAllowedError", "허용하세요")]
    [InlineData("NotFoundError", "찾지 못했습니다")]
    public void 카메라를_켤_수_없으면_이유를_알려_준다(string error, string expected)
    {
        Camera(error);
        var pop = Render<PopPage>();
        Do(pop, "#camera", x => x.Click());
        Wait(pop, "#camera-error", expected);
        Assert.True(pop.Find("video").HasAttribute("hidden"));
        Assert.Contains("카메라로 스캔", Text(pop, "#camera"));
    }

    [Fact]
    public async Task 화면을_떠나면_카메라를_끈다()
    {
        var js = Camera();
        var pop = Render<PopPage>();
        Do(pop, "#camera", x => x.Click());
        Assert.Empty(js.Invocations["close"]);
        await DisposeComponentsAsync();
        Assert.Single(js.Invocations["close"]);
    }

    // ------------------------------------------------------------ 품목 · BOM 관리와 예상 수량 (EP19)

    private IRenderedComponent<BomPage> OpenBom()
    {
        var page = Render<BomPage>();
        page.WaitForElement("#product option[value='FG-100']");
        Do(page, "#product", x => x.Change("FG-100"));
        return page;
    }

    [Fact]
    public async Task 품목을_등록하고_BOM에_넣는다()
    {
        var items = Render<ItemsPage>();
        items.WaitForElement("#route option[value='R-FG100']");
        Assert.True(items.Find("#save").HasAttribute("disabled"));
        Do(items, "#code", x => x.Change("rm-chip"));
        Do(items, "#name", x => x.Change("센서 칩"));
        Do(items, "#save", x => x.Click());
        Wait(items, "#message", "저장했습니다: RM-CHIP");
        Wait(items, "#items tr.selected", "센서 칩");

        Do(items, "#code", x => x.Change("rm-chip"));   // 같은 코드
        Do(items, "#name", x => x.Change("다른 칩"));
        Do(items, "#save", x => x.Click());
        Wait(items, "#message", "이미 등록된 품목 코드");
        Assert.Equal("다른 칩", items.Find("#name").GetAttribute("value"));   // 입력은 남긴다

        var page = OpenBom();
        Wait(page, "#empty", "원자재 기록 없이");
        page.WaitForElement("#op option[value='20']");
        Do(page, "#op", x => x.Change("20"));
        Do(page, "#child", x => x.Change("RM-CHIP"));
        Do(page, "#qty-per", x => x.Change("3"));
        Do(page, "#add", x => x.Click());
        Wait(page, "#message", "추가했습니다: 20 공정 RM-CHIP × 3");
        Wait(page, "#bom tbody tr", "20 조립");
        Assert.Contains("센서 칩", Text(page, "#bom tbody tr"));
        Assert.Empty(page.FindAll("#empty"));
        Assert.Equal(3, Assert.Single(await _api.GetBomAsync("FG-100")).QtyPer);
    }

    [Fact]
    public async Task BOM_수량을_고치고_지운다()
    {
        await _api.RegisterBomLineAsync("FG-100", 20, "RM-PCB", 5);
        var page = OpenBom();
        Do(page, "button.edit", x => x.Click());
        page.WaitForElement("#edit-qty");
        Assert.Equal("5", page.Find("#edit-qty").GetAttribute("value"));
        Assert.True(page.Find("#change").HasAttribute("disabled"));   // 바꾼 것이 없다
        Do(page, "#edit-qty", x => x.Change("1"));
        Do(page, "#change", x => x.Click());
        Wait(page, "#message", "바꿨습니다: RM-PCB × 5 → 1");
        Assert.Equal(1, Assert.Single(await _api.GetBomAsync("FG-100")).QtyPer);

        Do(page, "button.edit", x => x.Click());
        Do(page, "#remove", x => x.Click());
        Wait(page, "#message", "삭제했습니다");
        Wait(page, "#empty", "원자재가 없습니다");
        Assert.Empty(await _api.GetBomAsync("FG-100"));
    }

    [Fact]
    public async Task 다른_단말이_먼저_BOM을_바꾸면_최신_수량을_보여_준다()
    {
        var line = await _api.RegisterBomLineAsync("FG-100", 20, "RM-PCB", 5);
        var page = OpenBom();
        Do(page, "button.edit", x => x.Click());
        await _api.ChangeBomLineAsync(line, 2);

        Do(page, "#edit-qty", x => x.Change("9"));
        Do(page, "#change", x => x.Click());
        Wait(page, "#message", "먼저 BOM 을 바꿨습니다");
        page.WaitForAssertion(() => Assert.Equal("2", page.FindAll("#bom tbody td")[3].TextContent));
        Assert.Equal(2, Assert.Single(await _api.GetBomAsync("FG-100")).QtyPer);
    }

    [Fact]
    public async Task 작업자는_품목과_BOM을_보기만_한다()
    {
        await _api.RegisterBomLineAsync("FG-100", 20, "RM-PCB", 5);
        _session.SignIn(_api.Session.Token!, "이작업", UserRole.Operator);
        var page = OpenBom();
        Wait(page, "#bom tbody tr", "RM-PCB");
        Assert.Empty(page.FindAll("aside, button.edit"));
        var items = Render<ItemsPage>();
        items.WaitForElement("#items tbody tr");
        Assert.Empty(items.FindAll("aside"));
    }

    [Fact]
    public async Task Lot_수량을_입력하면_부족한_원자재가_보인다()
    {
        var order = await StartedOrderAsync(300);
        var page = Render<LotsPage>();
        page.WaitForElement($"#order option[value='{order.OrderNo}']");
        Do(page, "#order", x => x.Change(order.OrderNo));
        Assert.Empty(page.FindAll("#forecast"));
        Do(page, "#qty", x => x.Input("100"));
        Wait(page, "#forecast", "BOM 이 없는 제품");

        await _api.RegisterBomLineAsync("FG-100", 20, "RM-PCB", 5);
        await _api.ReceiveMaterialAsync("RM-PCB", 300, null);
        Do(page, "#qty", x => x.Input("60"));
        Wait(page, "#forecast", "필요 300 · 사용 가능 300");
        Assert.DoesNotContain("부족", Text(page, "#forecast"));
        Do(page, "#qty", x => x.Input("100"));
        Wait(page, "#forecast", "200개 부족");

        Do(page, "#create", x => x.Click());   // 부족해도 만들 수 있다
        Wait(page, "#message", "Lot을 만들었습니다");
        Assert.Empty(page.FindAll("#forecast"));
    }

    [Fact]
    public async Task 늦게_온_예상_수량은_버린다()
    {
        await _api.RegisterBomLineAsync("FG-100", 20, "RM-PCB", 1);
        var order = await StartedOrderAsync(300);
        var page = Render<LotsPage>();
        page.WaitForElement($"#order option[value='{order.OrderNo}']");
        Do(page, "#order", x => x.Change(order.OrderNo));

        var slow = new TaskCompletionSource();
        _network.Before = r => r.RequestUri!.Query.EndsWith("qty=1") ? slow.Task : Task.CompletedTask;
        Do(page, "#qty", x => x.Input("1"));    // 12 를 치는 중
        Do(page, "#qty", x => x.Input("12"));
        Wait(page, "#forecast", "필요 12");
        slow.SetResult();
        await Task.Delay(300);
        Wait(page, "#forecast", "필요 12");
    }

    // ------------------------------------------------------------ 실시간 현황판 (EP15)

    [Fact]
    public async Task 다른_단말이_바꾸면_새로_고침_없이_현황판이_바뀐다()
    {
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 50);
        var page = Render<BoardPage>();
        Wait(page, "#live", "● 실시간");
        Wait(page, $"#order-{order.OrderNo}", "0 / 100");
        Assert.Empty(page.FindAll(".equipment"));

        await EquipAsync("SMT-01");
        await _api.TrackInAsync(lot.LotId, "SMT-01");   // 시계는 멈춰 있으므로 타이머로는 바뀌지 않는다
        Wait(page, "#eq-SMT-01", "가동");
        Wait(page, "#eq-SMT-01", lot.LotId);

        await _api.TrackOutAsync(lot.LotId, new DefectCount("SOLDER", 3));
        Wait(page, "#eq-SMT-01", "대기");
        Wait(page, "#defect", "3");
    }

    [Fact]
    public async Task 끊어지면_낡은_값이라고_알리고_다시_연결되면_놓친_변경을_읽는다()
    {
        var page = Render<BoardPage>();
        Wait(page, "#live", "● 실시간");

        _network.Broken = true;
        _live.Break();
        Wait(page, "#live", "○ 연결 끊김");
        Wait(page, "#message", "기준입니다");
        Assert.Contains("stale", page.Find(".board").ClassName);
        Assert.NotEmpty(page.FindAll("#oee"));   // 마지막 값은 남긴다

        var order = await StartedOrderAsync();   // 끊어진 동안 다른 단말이 바꿈
        _network.Broken = false;
        _live.Repair();
        Wait(page, "#live", "● 실시간");
        Wait(page, ".orders", order.OrderNo);
        Assert.DoesNotContain("stale", page.Find(".board").ClassName);
    }

    // ------------------------------------------------------------ 설비 (EP16)

    [Fact]
    public async Task 설비_신호가_화면과_이력에_나타난다()
    {
        var run = _factory.Services.GetRequiredService<MiniMes.Api.ScopedRunner>();
        await run.RunAsync<FacilityService, EquipmentItem>(s => s.AddEquipmentAsync("smt-01", "SMT 1호기", "A", Guid.NewGuid().ToString()));
        var page = Render<EquipmentPage>();
        Wait(page, "#live", "● 실시간");
        Wait(page, "#eq-SMT-01", "○ 신호 없음");
        Wait(page, "#eq-SMT-01", "정상");

        EquipmentMessage M(EquipmentEventType t, string? lot = null, string? detail = null) => new(Guid.NewGuid(), t, _clock.GetUtcNow(), lot, Detail: detail);
        await run.RunAsync<EquipmentService, string?>(s => s.HandleAsync("SMT-01", M(EquipmentEventType.Fault, detail: "노즐 막힘")));
        Wait(page, "#eq-SMT-01", "고장: 노즐 막힘");
        await run.RunAsync<EquipmentService, string?>(s => s.RejectAsync("SMT-01", M(EquipmentEventType.Start, "L-X"), "등록되지 않은 Lot입니다"));
        Wait(page, "#events", "거절: 등록되지 않은 Lot입니다");

        var board = Render<BoardPage>();
        Wait(board, "#eq-SMT-01", "고장");
        Wait(board, "#eq-SMT-01", "신호 없음");
    }

    // ------------------------------------------------------------ 라인과 설비 (EP22)

    [Fact]
    public async Task 라인과_설비를_등록하고_다른_라인으로_옮긴다()
    {
        var page = Render<EquipmentPage>();
        Wait(page, "#line-A", "A · A 라인");
        Do(page, "#line-code", x => x.Change("b"));
        Do(page, "#line-name", x => x.Change("2라인"));
        Do(page, "#add-new-line", x => x.Click());
        Wait(page, "#message", "등록했습니다: B 라인");
        Assert.Equal("B", page.Find("#add-line").GetAttribute("value"));   // 새 라인에 바로 이어서 등록

        Do(page, "#code", x => x.Change("smt-02"));
        Do(page, "#name", x => x.Change("SMT 2호기"));
        Do(page, "#add", x => x.Click());
        Wait(page, "#message", "등록했습니다: B 라인 SMT-02");
        Wait(page, "#eq-SMT-02", "정상");
        Assert.DoesNotContain("신호 없음", Text(page, "#eq-SMT-02"));   // 직접 연결하지 않는 설비

        Do(page, "#eq-SMT-02 button", x => x.Click());
        Do(page, "#edit-line", x => x.Change("A"));
        Do(page, "#change", x => x.Click());
        Wait(page, "#message", "바꿨습니다: SMT-02");
        Assert.Equal("A", (await _api.GetFacilitiesAsync()).Equipments.Single().LineCode);

        Do(page, "#eq-SMT-02 button", x => x.Click());
        Do(page, "#toggle", x => x.Click());
        Wait(page, "#eq-SMT-02", "사용 중지");
        Do(page, "#line-A button", x => x.Click());
        Do(page, "#toggle", x => x.Click());
        Wait(page, "#line-A", "(중지)");

        _session.SignIn(_api.Session.Token!, "이작업", UserRole.Operator);
        var worker = Render<EquipmentPage>();
        Wait(worker, "#line-B", "2라인");
        Assert.Empty(worker.FindAll("aside, button.edit"));
    }

    [Fact]
    public async Task 옮기는_사이_다른_단말이_먼저_옮기면_알리고_최신으로_바꾼다()
    {
        foreach (var x in "BC") await _api.AddLineAsync(x.ToString(), x + " 라인");
        var item = await _api.AddEquipmentAsync("SMT-01", "SMT", "A");
        var page = Render<EquipmentPage>();
        Do(page, "#eq-SMT-01 button", x => x.Click());
        Do(page, "#edit-line", x => x.Change("B"));
        await _api.ChangeEquipmentAsync(item, "SMT", "C");
        Do(page, "#change", x => x.Click());
        Wait(page, "#message", "먼저 C 라인으로 옮겼습니다");
        page.WaitForElement("#add");   // 수정 칸을 닫는다
        Assert.Equal("C", (await _api.GetFacilitiesAsync()).Equipments.Single().LineCode);
    }

    [Fact]
    public async Task POP은_그_Lot의_라인_설비를_맨_위에_보여_준다()
    {
        await _api.AddLineAsync("B", "B 라인");
        foreach (var (code, line) in new[] { ("SMT-01", "A"), ("SMT-02", "B"), ("OLD", "B") }) await _api.AddEquipmentAsync(code, code, line);
        await _api.SetEquipmentActiveAsync("OLD", false);
        var lot = await _api.CreateLotAsync((await StartedOrderAsync()).OrderNo, "B", 5);
        var page = Render<PopPage>();
        page.WaitForAssertion(() => Assert.Equal(["", "SMT-01", "SMT-02"], page.FindAll("#equipment option").Select(x => x.GetAttribute("value") ?? "")));
        Do(page, "#barcode", x => x.Change(lot.LotId));
        Do(page, "form", x => x.Submit());
        page.WaitForAssertion(() => Assert.Equal(["B 라인", "A 라인"], page.FindAll("#equipment optgroup").Select(x => x.GetAttribute("label"))));

        Do(page, "#equipment", x => x.Change("SMT-02"));
        Do(page, "#track-in", x => x.Click());
        Wait(page, "#message", "투입:");
        Wait(page, "table.history tbody tr", "SMT-02");
        var board = Render<BoardPage>();
        Wait(board, "#line-B", "OEE");
        Assert.Equal(["line-A", "line-B"], board.FindAll("h2[id]").Select(x => x.Id));
        Assert.DoesNotContain("OEE", Text(board, "#line-A"));   // 오늘 일하지 않은 라인
    }

    [Fact]
    public async Task Lot_생성은_사용_중인_라인만_고른다()
    {
        foreach (var x in "BC") await _api.AddLineAsync(x.ToString(), x + " 라인");
        await _api.SetLineActiveAsync("A", false);
        var order = await StartedOrderAsync();
        var page = Render<LotsPage>();
        page.WaitForAssertion(() => Assert.Equal(["B", "C"], page.FindAll("#line option").Select(x => x.GetAttribute("value"))));
        Do(page, "#order", x => x.Change(order.OrderNo));
        Do(page, "#qty", x => x.Input("5"));
        Do(page, "#create", x => x.Click());   // 고르지 않으면 첫 라인
        Wait(page, "#message", "-B-0001");
    }

    // ------------------------------------------------------------ 근무 달력 (EP14)

    [Fact]
    public async Task 근무_달력에서_휴일과_정지를_등록하면_달력이_바뀐다()
    {
        await EquipAsync("SMT-01");
        var page = Render<CalendarPage>();   // 2026-11-30 월요일
        Wait(page, "#total", "근무 21일 · 계획 168시간");
        Assert.Equal(6, page.FindAll(".calendar .blank").Count);   // 11월 1일은 일요일
        Assert.Contains("off", page.Find("#day-29").ClassName);

        Do(page, "#day-27", x => x.Click());
        Assert.Equal("2026-11-27", page.Find("#day").GetAttribute("value"));
        Do(page, "#day-name", x => x.Change("창립 기념일"));
        Do(page, "#save-day", x => x.Click());
        Wait(page, "#message", "11-27 창립 기념일 저장");
        Wait(page, "#total", "근무 20일");
        Assert.Contains("창립 기념일", page.Find("#day-27").TextContent);

        Do(page, "#remove-day", x => x.Click());
        Wait(page, "#total", "근무 21일");

        Do(page, "#add-stop", x => x.Click());
        Wait(page, "#message", "사유");   // 사유가 없으면 거절
        Do(page, "#stop-reason", x => x.Change("노즐 교체"));
        Do(page, "#stop-eq", x => x.Change("SMT-01"));
        Do(page, "#add-stop", x => x.Click());
        Wait(page, "#message", "계획 정지를 등록했습니다");
        Assert.Contains("SMT-01", page.Find("#stops tbody tr").TextContent);
        Assert.Contains("정지 1건", page.Find("#day-30").TextContent);

        Do(page, "#work-Saturday", x => x.Change(true));
        Do(page, "#save-Saturday", x => x.Click());
        Wait(page, "#message", "토요일을 저장했습니다");
        Wait(page, "#total", "근무 25일");

        Do(page, "#next", x => x.Click());
        Wait(page, "#month", "2026년 12월");
        page.WaitForAssertion(() => Assert.Equal(31, page.FindAll(".calendar .day").Count));

        var dashboard = Render<DashboardPage>();
        Wait(dashboard, "#plan", "계획 480분");
        Wait(dashboard, ".plan .stop", "SMT-01 · 노즐 교체");

        _session.SignIn(_api.Session.Token!, "이작업", UserRole.Operator);
        var worker = Render<CalendarPage>();
        Wait(worker, "#total", "근무");
        Assert.Empty(worker.FindAll("#save-day, #add-stop, #add-break, #patterns button, #breaks button, #stops button"));
        Assert.Equal(25, (await _api.GetCalendarAsync(new(2026, 11, 1), new(2026, 11, 30))).Days.Count(x => x.IsWorking));
    }

    [Fact]
    public void 휴식_시간은_그래프에_회색으로_보인다()
    {
        var chart = Render<HourlyChart>(p => p.Add(x => x.Points,
            [new(11, new OeeResult(1, 1, 1)), new(12, new OeeResult(null, null, null), 0), new(13, new OeeResult(1, 1, 1))]));
        Assert.Equal("휴식", chart.Find("g.off text").TextContent);
        Assert.Empty(chart.FindAll("line.series"));
    }

    // ------------------------------------------------------------ 품질 검사와 불량 코드 (EP13)

    [Fact]
    public async Task POP는_사용_중인_불량_코드만_입력칸으로_보이고_합계를_보여_준다()
    {
        await _api.SetDefectCodeActiveAsync("SCRATCH", false);
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 50);
        await _api.TrackInAsync(lot.LotId, null);
        await _api.TrackOutAsync(lot.LotId);
        await _api.TrackInAsync(lot.LotId, null);
        await _api.TrackOutAsync(lot.LotId);
        await _api.TrackInAsync(lot.LotId, null);   // 검사 공정 진행 중

        var page = Render<PopPage>();
        Do(page, "#barcode", x => x.Change(lot.LotId));
        Do(page, "form", x => x.Submit());
        Wait(page, ".defects", "검사 불량");
        page.WaitForElement("#defect-SOLDER");
        Assert.Equal(["defect-ETC", "defect-FUNC", "defect-MISSING", "defect-SOLDER"],
            page.FindAll(".defects input").Select(x => x.Id));
        Do(page, "#defect-FUNC", x => x.Change("3"));
        Do(page, "#defect-SOLDER", x => x.Change("1"));
        Do(page, "#defect-FUNC", x => x.Change("60"));
        Wait(page, "#defect-total", "합계 61 · Lot 수량 50 초과");   // 음수 양품을 보여 주지 않는다
        Assert.Contains("over", page.Find("#defect-total").ClassName);
        Do(page, "#defect-FUNC", x => x.Change("3"));
        Wait(page, "#defect-total", "합계 4 · 양품 46");

        Do(page, "#track-out", x => x.Click());
        Wait(page, "#message", "완료:");
        Assert.Equal("46 / 종료", Text(page, "#status"));
        Assert.Empty(page.FindAll(".defects"));
        Assert.Contains("(FUNC 3, SOLDER 1)", page.Find("table.history").TextContent);
    }

    [Fact]
    public async Task 품질_분석은_파레토와_공정별_불량률을_보여_주고_관리자만_코드를_바꾼다()
    {
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 50);
        await _api.TrackInAsync(lot.LotId, null);
        await _api.TrackOutAsync(lot.LotId, new("SOLDER", 4), new("MISSING", 1));

        var page = Render<QualityPage>();
        Wait(page, "#defect-sum", "5");
        Assert.Equal("납땜 불량", Text(page, "#top"));
        Assert.Equal(2, page.FindAll("svg.pareto rect.bar").Count);
        Assert.Contains("10.0%", page.Find("#steps tbody tr").TextContent);   // 50개 중 5개

        Do(page, "#code", x => x.Change("bend"));
        Do(page, "#name", x => x.Change("휨"));
        Do(page, "#add-code", x => x.Click());
        Wait(page, "#message", "불량 코드를 등록했습니다: BEND 휨");
        Do(page, "#toggle-BEND", x => x.Click());
        Wait(page, "#message", "BEND 사용 중지");
        Assert.False((await _api.GetDefectCodesAsync()).Single(x => x.Code == "BEND").IsActive);

        Do(page, "#from", x => x.Change("2026-11-01"));
        Do(page, "#to", x => x.Change("2026-11-29"));
        Do(page, "form", x => x.Submit());
        Wait(page, "#message", "불량 0개");
        Assert.Contains("불량이 없습니다", page.Markup);

        _session.SignIn(_api.Session.Token!, "이작업", UserRole.Operator);
        var worker = Render<QualityPage>();
        Wait(worker, "#defect-sum", "5");
        Assert.Empty(worker.FindAll("#add-code"));
        Assert.Empty(worker.FindAll("#codes button"));
    }

    // ------------------------------------------------------------ 일일 생산 보고서 (EP18)

    [Fact]
    public async Task 보고서는_날짜를_바꿔_보고_작업자도_연다()
    {
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 50);
        for (var i = 0; i < 3; i++)
        {
            await _api.TrackInAsync(lot.LotId, null);
            await _api.TrackOutAsync(lot.LotId, i == 0 ? [new("SOLDER", 5)] : []);
        }
        _session.SignIn(_api.Session.Token!, "이작업", UserRole.Operator);
        var page = Render<ReportPage>();
        Wait(page, "#good", "45");
        Assert.Equal("5", Text(page, "#defect"));
        Assert.Equal("앞 근무일 0 (+45)", Text(page, "#good-diff"));
        Assert.Contains("집계 중", Text(page, "#status"));
        Assert.Contains(order.OrderNo, page.Find("#orders-day tbody tr").TextContent);
        Assert.Contains("납땜 불량", page.Find("#defects tbody tr").TextContent);
        Assert.Equal("report/excel?date=2026-11-30", page.Find("#excel").GetAttribute("href"));

        Do(page, "#date", x => x.Change("2026-11-27"));
        Wait(page, "#status", "마감");
        Assert.Equal("0", Text(page, "#good"));
        Assert.Equal("report/excel?date=2026-11-27", page.Find("#excel").GetAttribute("href"));

        Do(page, "#date", x => x.Change("2026-12-01"));
        Wait(page, "#message", "아직 오지 않은 날짜");
        Assert.Empty(page.FindAll("article, #excel, #print"));   // 다른 날의 숫자를 남기지 않는다
    }

    [Fact]
    public void 변경_기록은_관리자만_연다()
    {
        var roles = typeof(AuditPage).GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>().Single().Roles;
        Assert.Equal(nameof(UserRole.Manager), roles);
        Assert.Equal("서버 관리 명령", Display.User(MiniMes.Core.Audit.AuditTrail.Server));
        Assert.Equal("-", Display.User(null));   // EP11 이전 이력
    }

    [Fact]
    public void 로그인이_만료되면_안내한다()
    {
        _session.SignIn("expired", "김관리", UserRole.Manager);
        var page = Render<WorkOrdersPage>();
        Wait(page, "#message", "다시 로그인하세요");
        Assert.EndsWith("/login?expired=true", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.False(_session.IsLoggedIn);
    }

    [Theory]
    [InlineData("/pop", "/pop")]
    [InlineData(null, "/")]
    [InlineData("https://evil.example", "/")]
    [InlineData("//evil.example", "/")]
    [InlineData("/\\evil.example", "/")]
    [InlineData("/a\r\nSet-Cookie: x", "/")]
    public void 로그인_뒤_다른_사이트로_보내지_않는다(string? url, string expected) =>
        Assert.Equal(expected, WebSession.SafeReturnUrl(url));
}
