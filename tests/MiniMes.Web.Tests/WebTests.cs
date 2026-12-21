using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MiniMes.ApiClient;
using MiniMes.Contracts;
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

    private async Task<WorkOrderDto> StartedOrderAsync(int goal = 100)
    {
        var order = await _api.CreateOrderAsync("FG-100", goal);
        return await _api.StartAsync(await _api.ReleaseAsync(order));
    }

    private static string Text(IRenderedComponent<IComponent> page, string selector) => page.Find(selector).TextContent.Trim();

    private static void Wait(IRenderedComponent<IComponent> page, string selector, string expected) =>
        page.WaitForAssertion(() => Assert.Contains(expected, Text(page, selector)), TimeSpan.FromSeconds(5));

    private static string Enabled(IRenderedComponent<IComponent> page) => string.Join(",",
        new[] { "release", "start", "report", "complete", "close" }.Where(x => !page.Find("#" + x).HasAttribute("disabled")));

    [Fact]
    public void 작업지시를_만들고_마감까지_진행한다()
    {
        var page = Render<WorkOrdersPage>();
        page.WaitForAssertion(() => Assert.Contains("센서 모듈", page.Find("#item").TextContent));
        Assert.True(page.Find("#create").HasAttribute("disabled"));

        page.Find("#item").Change("FG-100");
        page.Find("#goal").Change("100");
        page.Find("#create").Click();
        Wait(page, "#message", "만들었습니다: WO-261130-0001");
        Assert.Equal("release", Enabled(page));

        page.Find("#release").Click();
        Wait(page, "#message", "확정:");
        Assert.Equal("start", Enabled(page));
        page.Find("#start").Click();
        Wait(page, "#message", "작업 시작:");
        Assert.Equal("report,complete", Enabled(page));

        page.Find("#good").Change("40");
        page.Find("#defect").Change("2");
        page.Find("#report").Click();
        Wait(page, "#message", "실적 등록:");
        Wait(page, "tr.selected", "40%");
        Assert.Equal("", page.Find("#good").GetAttribute("value") ?? "");

        page.Find("#complete").Click();
        Wait(page, "#message", "완료:");
        Assert.Equal("close", Enabled(page));
        page.Find("#close").Click();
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

        page.Find("#release").Click();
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
        page.Find("#filter").Change("Closed");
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
        page.Find("#release").Click();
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
        page.Find("#order").Change(order.OrderNo);
        page.Find("#qty").Change("60");
        page.Find("#create").Click();
        Wait(page, "#message", "L261130-A-0001");

        page.Find("#qty").Change("60");
        page.Find("#create").Click();
        Wait(page, "#message", "더 만들 수 있는 수량: 40");
        Assert.Equal("60", page.Find("#qty").GetAttribute("value"));   // 입력값 유지
    }

    [Fact]
    public async Task POP에서_세_공정을_마친다()
    {
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 50);
        var page = Render<PopPage>();

        page.Find("#barcode").Change($" {lot.LotId.ToLowerInvariant()} ");
        page.Find("form").Submit();
        Wait(page, "#step", "- → SMT 실장");
        Assert.Equal("", page.Find("#barcode").GetAttribute("value") ?? "");

        foreach (var (eq, defect) in new[] { ("smt-01", ""), ("assy-02", "2"), ("", "") })
        {
            page.Find("#equipment").Change(eq);
            page.Find("#track-in").Click();
            Wait(page, "#message", "투입:");
            Assert.Equal("", page.Find("#equipment").GetAttribute("value") ?? "");   // 다음 공정에 남지 않음
            if (defect != "") page.Find("#defect").Change(defect);
            page.Find("#track-out").Click();
            Wait(page, "#message", "완료:");
        }

        Assert.Equal("48 / 종료", Text(page, "#status"));
        Assert.True(page.Find("#track-in").HasAttribute("disabled"));
        var info = await _api.ScanAsync(lot.LotId);
        Assert.Equal(["SMT-01", "ASSY-02", null], info.Lot.Histories.Select(x => x.EquipmentCode));
        Assert.Equal((48, 2), (await _api.GetOrdersAsync()).Select(x => (x.GoodQty, x.DefectQty)).Single());
    }

    [Fact]
    public async Task POP에서_없는_Lot을_스캔하면_이전_Lot을_지운다()
    {
        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 5);
        var page = Render<PopPage>();
        page.Find("#barcode").Change(lot.LotId);
        page.Find("form").Submit();
        Wait(page, "#lot", lot.LotId);

        page.Find("#barcode").Change("NO-LOT");
        page.Find("form").Submit();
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
        page.Find("#barcode").Change(lot.LotId);
        page.Find("form").Submit();
        Wait(page, "#lot", lot.LotId);
        await _api.TrackInAsync(lot.LotId, "EQ-9");

        page.Find("#equipment").Change("SMT-01");
        page.Find("#track-in").Click();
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
        pop.Find("#barcode").Change("L1");
        pop.Find("form").Submit();
        Wait(pop, "#message", "서버에 연결할 수 없습니다");

        var dashboard = Render<DashboardPage>();
        Wait(dashboard, "#message", "서버에 연결할 수 없습니다");
        _network.Broken = false;
        dashboard.Find("#refresh").Click();
        dashboard.WaitForElement("#oee");
        Assert.Equal("", Text(dashboard, "#message"));
    }

    [Fact]
    public async Task 대시보드는_10초마다_갱신하고_닫으면_멈춘다()
    {
        var page = Render<DashboardPage>();
        page.WaitForElement("#oee");
        Assert.Equal("-", Text(page, "#oee"));

        var order = await StartedOrderAsync();
        var lot = await _api.CreateLotAsync(order.OrderNo, "A", 30);
        await _api.TrackInAsync(lot.LotId, "SMT-01");
        _clock.Advance(TimeSpan.FromMinutes(10));
        await _api.TrackOutAsync(lot.LotId, 3);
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
        page.WaitForElement("#oee");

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
        Assert.Contains("10시~11시 · OEE 50%", chart.Find(".tip").TextContent);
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
        await _api.TrackInAsync(lot.LotId, "EQ-01");

        var page = Render<AuditPage>();
        Wait(page, "#message", "건");
        var rows = page.FindAll("#audit tbody tr").Select(x => x.TextContent).ToList();
        Assert.Contains(rows, x => x.Contains("manager") && x.Contains("공정 투입") && x.Contains(lot.LotId) && x.Contains("EQ-01"));
        Assert.Contains(rows, x => x.Contains("서버 관리 명령") && x.Contains("사용자 추가"));   // 생성자의 계정 추가
        Assert.Contains("공정 투입", rows[0]);   // 최근 것부터

        page.Find("#user-filter").Change("nobody");
        page.Find("form").Submit();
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
        pop.Find("#barcode").Change(lot.LotId);
        pop.Find("form").Submit();
        Wait(pop, "#needs", "RM-PCB 40개");

        pop.Find("#track-in").Click();
        Wait(pop, "#message", "원자재가 부족");

        pop.Find("#materials").Change($" {pcb.MaterialLotId} ");
        pop.Find("#track-in").Click();
        Wait(pop, "#message", "투입");
        pop.WaitForAssertion(() => Assert.Contains(pcb.MaterialLotId, pop.Find("table.materials").TextContent));
        Assert.Empty(pop.FindAll("#needs"));

        var page = Render<MaterialsPage>();
        page.WaitForElement("#materials tbody tr");
        Assert.Contains("60", page.Find("#materials tbody tr").TextContent);   // 잔량 100 - 40
        page.Find("#trace-id").Change(pcb.MaterialLotId);
        page.Find("form").Submit();
        Wait(page, "#message", "제품 Lot 1건");
        Assert.Contains(lot.LotId, page.Find("#usages tbody tr").TextContent);
    }

    [Fact]
    public async Task 원자재_화면에서_입고하고_BOM을_추가한다()
    {
        var page = Render<MaterialsPage>();
        page.WaitForElement("#recv-item option[value='RM-PCB']");
        page.Find("#recv-item").Change("RM-PCB");
        page.Find("#recv-qty").Change("500");
        page.Find("#receive").Click();
        Wait(page, "#message", "입고했습니다");
        Assert.Contains("500", page.Find("#materials tbody tr").TextContent);

        await page.Find("#bom-parent").ChangeAsync(new ChangeEventArgs { Value = "FG-100" });
        page.Find("#bom-op").Change("10");
        page.Find("#bom-child").Change("RM-PCB");
        page.Find("#bom-qty").Change("3");
        page.Find("#add-bom").Click();
        Wait(page, "#message", "BOM 을 추가했습니다");
        Assert.Contains("RM-PCB", page.Find("#bom tbody tr").TextContent);
        Assert.Equal(3, Assert.Single(await _api.GetBomAsync("FG-100")).QtyPer);

        _session.SignIn(_api.Session.Token!, "이작업", UserRole.Operator);
        Assert.Empty(Render<MaterialsPage>().FindAll("#receive"));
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
