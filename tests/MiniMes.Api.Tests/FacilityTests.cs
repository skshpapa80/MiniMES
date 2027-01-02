using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MiniMes.ApiClient;
using MiniMes.Core.Audit;
using MiniMes.Core.Common;
using MiniMes.Core.Equipments;
using MiniMes.Core.Lots;
using MiniMes.Core.Services;
using MiniMes.Core.Users;

namespace MiniMes.Api.Tests;

/// <summary>라인과 설비 등록, 라인별 OEE (EP22). 2026-11-30 은 월요일.</summary>
public sealed class FacilityTests : IDisposable
{
    private static readonly DateTime Mon = new(2026, 11, 30), Tue = Mon.AddDays(1);
    private readonly TestDb _db = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(Mon.AddHours(9), TimeSpan.Zero));
    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _password = Guid.NewGuid().ToString();
    private readonly MesApiClient _api;

    public FacilityTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            _db.Configure(b);
            b.ConfigureTestServices(s =>
            {
                s.AddDataProtection().UseEphemeralDataProtectionProvider();
                s.AddSingleton<TimeProvider>(_clock);
            });
        });
        Run<UserService, User>(s => s.AddAsync("manager", "관리자", UserRole.Manager, _password)).GetAwaiter().GetResult();
        _api = new MesApiClient(_factory.CreateClient());
        _api.LoginAsync("manager", _password).GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _factory.Dispose();
        _db.Dispose();
    }

    private Task<TResult> Run<TService, TResult>(Func<TService, Task<TResult>> work) where TService : notnull =>
        _factory.Services.GetRequiredService<ScopedRunner>().RunAsync(work);

    private async Task<string> RefusedAsync(Func<Task> work) => (await Assert.ThrowsAsync<ApiException>(work)).Message;

    private async Task<string> NewLotAsync(string line = "A", int qty = 50)
    {
        var order = await _api.StartAsync(await _api.ReleaseAsync(await _api.CreateOrderAsync("FG-100", qty)));
        return (await _api.CreateLotAsync(order.OrderNo, line, qty)).LotId;
    }

    private async Task StepAsync(string lot, string? equipment, DateTime from, DateTime to)
    {
        _clock.SetUtcNow(new DateTimeOffset(from, TimeSpan.Zero));
        await Run<LotService, LotInfo>(s => s.TrackInAsync(lot, equipment));
        _clock.SetUtcNow(new DateTimeOffset(to, TimeSpan.Zero));
        await Run<LotService, LotInfo>(s => s.TrackOutAsync(lot, []));
    }

    private Task<DashboardData> DayAsync(DateTime day) => Run<DashboardService, DashboardData>(s => s.GetAsync(day));

    [Fact]
    public async Task 라인_아래에_설비를_등록하고_기록을_남긴다()
    {
        await _api.AddLineAsync(" b ", " 2라인 ");
        var added = await _api.AddEquipmentAsync(" smt-02 ", " SMT 2호기 ", "b");
        Assert.Equal(new EquipmentItem("SMT-02", "SMT 2호기", "B", true, false), added);
        await _api.ChangeEquipmentAsync(added, "새 이름", "A");
        await _api.SetEquipmentActiveAsync("SMT-02", false);
        await _api.SetEquipmentActiveAsync("SMT-02", true);
        await _api.RenameLineAsync("B", "예비 라인");

        var data = await _api.GetFacilitiesAsync();
        Assert.Equal([("A", "A 라인"), ("B", "예비 라인")], data.Lines.Select(x => (x.Code, x.Name)));
        Assert.Equal(new EquipmentItem("SMT-02", "새 이름", "A", true, false), data.Equipments.Single());
        var logs = (await _api.GetAuditAsync(Mon)).Where(x => x.UserId == "manager").ToList();
        Assert.Contains(logs, x => x.Action == AuditAction.LineAdded && x.Target == "B" && x.Detail == "2라인");
        Assert.Contains(logs, x => x.Action == AuditAction.EquipmentChanged && x.Detail == "B 라인 SMT 2호기 → A 라인 새 이름");
        Assert.Contains(logs, x => x.Action == AuditAction.EquipmentDisabled);
        Assert.Contains(logs, x => x.Action == AuditAction.EquipmentEnabled);
    }

    [Fact]
    public async Task 규칙에_맞지_않는_라인과_설비는_등록할_수_없다()
    {
        foreach (var code in new[] { "", "ABCD", "A-1", "가" }) Assert.Contains("1~3자", await RefusedAsync(() => _api.AddLineAsync(code, "이름")));
        Assert.Contains("이름은", await RefusedAsync(() => _api.AddLineAsync("B", " ")));
        Assert.Contains("이미 있는 라인", await RefusedAsync(() => _api.AddLineAsync("a", "이름")));
        foreach (var code in new[] { "", "X", "SMT 01", "SMT/01", new string('E', 21) })
            Assert.Contains("2~20자", await RefusedAsync(() => _api.AddEquipmentAsync(code, "이름", "A")));
        Assert.Contains("없는 라인", await RefusedAsync(() => _api.AddEquipmentAsync("SMT-01", "이름", "Z")));
        Assert.Contains("없는 라인", await RefusedAsync(() => _api.AddEquipmentAsync("SMT-01", "이름", "")));
        await _api.AddEquipmentAsync("SMT-01", "이름", "A");
        Assert.Contains("이미 있는 설비", await RefusedAsync(() => _api.AddEquipmentAsync("smt-01", "이름", "A")));
        Assert.Single((await _api.GetFacilitiesAsync()).Equipments);
    }

    /// <summary>EP22 를 만든 이유: 설비 칸에 라인 이름을 넣어도 받았다.</summary>
    [Fact]
    public async Task 등록하지_않은_설비는_어디에서도_받지_않는다()
    {
        await _api.AddEquipmentAsync("SMT-01", "SMT", "A");
        await _api.AddEquipmentAsync("OLD-01", "옛 설비", "A");
        await _api.SetEquipmentActiveAsync("OLD-01", false);
        var lot = await NewLotAsync();
        foreach (var (wrong, expected) in new[] { ("A", "등록되지 않은 설비"), ("A 라인", "등록되지 않은 설비"), ("SMT-02", "등록되지 않은 설비"), ("OLD-01", "중지한 설비") })
        {
            Assert.Contains(expected, await RefusedAsync(() => _api.TrackInAsync(lot, wrong)));
            Assert.Contains(expected, await RefusedAsync(() => _api.RegisterStepAsync("R-X", 10, "CUT", "절단", wrong, false, 0)));
            Assert.Contains(expected, await RefusedAsync(() => _api.AddStopAsync(Mon, Mon.AddHours(1), wrong, "점검")));
        }
        Assert.Empty((await _api.ScanAsync(lot)).Lot.Histories);
        Assert.Empty(await _api.GetStepsAsync("R-X"));

        var h = (await _api.TrackInAsync(lot, " smt-01 ")).Lot.Histories.Single();
        Assert.Equal(("SMT-01", "A"), (h.EquipmentCode, h.LineCode));
        await _api.TrackOutAsync(lot);
        h = (await _api.TrackInAsync(lot, null)).Lot.Histories.Last();   // 손으로 조립하는 공정처럼 설비가 없을 수도 있다
        Assert.Equal((null, "A"), (h.EquipmentCode, h.LineCode));
    }

    [Fact]
    public async Task 다른_라인의_설비에서_일하면_일한_라인에_남는다()
    {
        await _api.AddLineAsync("B", "B 라인");
        await _api.AddEquipmentAsync("SMT-02", "SMT", "B");
        var lot = await NewLotAsync("A");
        Assert.Equal("B", (await _api.TrackInAsync(lot, "SMT-02")).Lot.Histories.Single().LineCode);
        var order = (await _api.GetOrdersAsync()).Single().OrderNo;
        Assert.Contains("등록한 라인", await RefusedAsync(() => _api.CreateLotAsync(order, "Z", 1)));
    }

    [Fact]
    public async Task 라인은_설비를_모두_옮긴_뒤에만_중지할_수_있다()
    {
        await _api.AddLineAsync("B", "B 라인");
        var smt = await _api.AddEquipmentAsync("SMT-01", "SMT", "B");
        Assert.Contains("1대", await RefusedAsync(() => _api.SetLineActiveAsync("B", false)));
        await _api.SetEquipmentActiveAsync("SMT-01", false);
        await _api.SetLineActiveAsync("B", false);

        Assert.Contains("중지한 라인", await RefusedAsync(() => _api.SetEquipmentActiveAsync("SMT-01", true)));
        Assert.Contains("중지한 라인", await RefusedAsync(() => _api.AddEquipmentAsync("SMT-02", "SMT", "B")));
        var order = await _api.StartAsync(await _api.ReleaseAsync(await _api.CreateOrderAsync("FG-100", 10)));
        Assert.Contains("라인 코드", await RefusedAsync(() => _api.CreateLotAsync(order.OrderNo, "B", 10)));

        await _api.ChangeEquipmentAsync(smt, "SMT", "A");   // 중지한 라인에 남은 설비도 꺼내 올 수 있다
        await _api.SetEquipmentActiveAsync("SMT-01", true);
    }

    [Fact]
    public async Task 키가_없는_설비로는_연결할_수_없다()
    {
        await _api.AddEquipmentAsync("SMT-01", "SMT", "A");
        foreach (var key in new[] { "", "dummy-key", "SMT-01" })   // dummy-key: 걸리는 시간을 맞추려고 대신 확인하는 값
            Assert.Null(await Run<EquipmentService, Equipment?>(s => s.VerifyAsync("SMT-01", key)));
        Assert.Null((await _api.GetEquipmentAsync()).Equipments.Single().Online);

        var secret = Guid.NewGuid().ToString();
        await Run<FacilityService, bool>(async s => { await s.ChangeKeyAsync("SMT-01", secret); return true; });
        Assert.NotNull(await Run<EquipmentService, Equipment?>(s => s.VerifyAsync("SMT-01", secret)));
        Assert.True((await _api.GetFacilitiesAsync()).Equipments.Single().HasKey);
        Assert.Equal(false, (await _api.GetEquipmentAsync()).Equipments.Single().Online);
    }

    [Fact]
    public async Task 설비를_옮겨도_지난_실적은_옛_라인에_남는다()
    {
        await _api.AddLineAsync("B", "B 라인");
        var smt = await _api.AddEquipmentAsync("SMT-01", "SMT", "A");
        await StepAsync(await NewLotAsync(), "SMT-01", Mon.AddHours(9), Mon.AddHours(11));
        _clock.SetUtcNow(new DateTimeOffset(Tue.AddHours(9), TimeSpan.Zero));
        await _api.LoginAsync("manager", _password);
        var before = (await DayAsync(Mon)).Lines.Single();
        Assert.Equal(("A", 480, 120), (before.Code, before.PlannedMinutes, before.RunMinutes));

        await _api.ChangeEquipmentAsync(smt, "SMT", "B");
        await StepAsync(await NewLotAsync("B"), "SMT-01", Tue.AddHours(9), Tue.AddHours(10));

        Assert.Equal(before, (await DayAsync(Mon)).Lines.Single());
        Assert.Equal("B", (await DayAsync(Tue)).Lines.Single().Code);
        Assert.Equal("B", (await _api.GetBoardAsync()).Equipments.Single().LineCode);
    }

    [Fact]
    public async Task 하루_중에_옮기면_계획_시간을_두_라인이_나눠_갖는다()
    {
        await _api.AddLineAsync("B", "B 라인");
        var smt = await _api.AddEquipmentAsync("SMT-01", "SMT", "A");
        var (first, second) = (await NewLotAsync(), await NewLotAsync("B"));
        await StepAsync(first, "SMT-01", Mon.AddHours(9), Mon.AddHours(10));
        await _api.ChangeEquipmentAsync(smt, "SMT", "B");
        await StepAsync(second, "SMT-01", Mon.AddHours(14), Mon.AddHours(18));

        var day = await DayAsync(Mon);
        Assert.Equal([("A", 240, 60), ("B", 240, 240)], day.Lines.Select(x => (x.Code, x.PlannedMinutes, x.RunMinutes)));   // 9~14시(점심 제외), 14~18시
        Assert.Equal(day.Equipments.Single().PlannedMinutes, day.Lines.Sum(x => x.PlannedMinutes));
    }

    [Fact]
    public async Task 라인마다_따로_계산하고_설비가_없는_공정은_Lot의_라인으로_센다()
    {
        await _api.AddLineAsync("B", "B 라인");
        await _api.AddEquipmentAsync("SMT-01", "SMT", "A");
        await _api.AddEquipmentAsync("SMT-02", "SMT", "B");
        var (a, b) = (await NewLotAsync(), await NewLotAsync("B", 30));
        await StepAsync(a, "SMT-01", Mon.AddHours(9), Mon.AddHours(10));
        await StepAsync(b, "SMT-02", Mon.AddHours(10), Mon.AddHours(12));
        foreach (var (lot, hour) in new[] { (a, 13), (b, 14), (a, 15), (b, 16) })
            await StepAsync(lot, null, Mon.AddHours(hour), Mon.AddHours(hour + 1));
        _clock.SetUtcNow(new DateTimeOffset(Mon.AddHours(18), TimeSpan.Zero));

        var day = await DayAsync(Mon);
        Assert.Equal([("A", 50, 0.1875), ("B", 30, 0.25)], day.Lines.Select(x => (x.Code, x.FinishedGood, x.Result.Availability!.Value)));   // 960분 중 180분, 240분
        Assert.Equal(day.FinishedGood, day.Lines.Sum(x => x.FinishedGood));
    }
}
