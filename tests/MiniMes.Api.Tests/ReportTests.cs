using ClosedXML.Excel;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using MiniMes.ApiClient;
using MiniMes.Core.Common;
using MiniMes.Core.Equipments;
using MiniMes.Core.Items;
using MiniMes.Core.Lots;
using MiniMes.Core.Quality;
using MiniMes.Core.Services;
using MiniMes.Core.Users;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Api.Tests;

/// <summary>일일 생산 보고서와 엑셀 파일 (EP18). 2026-11-30 은 월요일.</summary>
public sealed class ReportTests : IDisposable
{
    private static readonly DateOnly Mon = new(2026, 11, 30), Tue = new(2026, 12, 1), Fri = new(2026, 11, 27);
    private readonly TestDb _db = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.Zero));
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"minimes-report-{Guid.NewGuid():N}");
    private WebApplicationFactory<Program> _factory;

    public ReportTests() => _factory = Create();

    private WebApplicationFactory<Program> Create(string? reportFolder = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            _db.Configure(b);
            if (reportFolder != null) b.UseSetting("ReportFolder", reportFolder);
            b.ConfigureTestServices(s =>
            {
                s.AddDataProtection().UseEphemeralDataProtectionProvider();
                s.AddSingleton<TimeProvider>(_clock);
            });
        });

    public void Dispose()
    {
        _factory.Dispose();
        _db.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private Task<TResult> Run<TService, TResult>(Func<TService, Task<TResult>> work) where TService : notnull =>
        _factory.Services.GetRequiredService<ScopedRunner>().RunAsync(work);

    private Task<DailyReport> ReportAsync(DateOnly date) => Run<ReportService, DailyReport>(s => s.GetAsync(date));

    private void At(DateOnly date, int hour, int minute = 0) =>
        _clock.SetUtcNow(new DateTimeOffset(date.ToDateTime(new TimeOnly(hour, minute)), TimeSpan.Zero));

    private async Task<WorkOrder> StartedOrderAsync(string item = "FG-100")
    {
        var order = await Run<WorkOrderService, WorkOrder>(s => s.CreateAsync(item, 200));
        order = await Run<WorkOrderService, WorkOrder>(s => s.ReleaseAsync(order));
        return await Run<WorkOrderService, WorkOrder>(s => s.StartAsync(order));
    }

    private Task<EquipmentItem> EquipAsync(string code, string? key = null) =>
        Run<FacilityService, EquipmentItem>(s => s.AddEquipmentAsync(code, code, "A", key));

    private async Task<string> NewLotAsync(string orderNo) =>
        (await Run<LotService, Lot>(s => s.CreateAsync(orderNo, "A", 50))).LotId;

    private async Task StepAsync(string lot, DateOnly date, int hour, string equipment, params DefectCount[] defects)
    {
        At(date, hour);
        await Run<LotService, LotInfo>(s => s.TrackInAsync(lot, equipment));
        At(date, hour, 30);
        await Run<LotService, LotInfo>(s => s.TrackOutAsync(lot, defects));
    }

    /// <summary>월요일에 Lot 하나를 끝내고, 다른 하나는 진행 중인 채로 밤을 넘긴다.</summary>
    private async Task<(string Order, string Night)> MondayAsync()
    {
        At(Mon, 9);
        foreach (var code in new[] { "SMT-01", "ASSY-01", "INSP-01" }) await EquipAsync(code);
        var order = (await StartedOrderAsync()).OrderNo;
        var (first, night) = (await NewLotAsync(order), await NewLotAsync(order));
        await StepAsync(first, Mon, 9, "SMT-01", new DefectCount("SOLDER", 2));
        await StepAsync(first, Mon, 10, "ASSY-01");
        await StepAsync(first, Mon, 11, "INSP-01", new DefectCount("FUNC", 1));
        await StepAsync(night, Mon, 14, "SMT-01");
        At(Mon, 17);
        await Run<LotService, LotInfo>(s => s.TrackInAsync(night, "ASSY-01"));
        return (order, night);
    }

    [Fact]
    public async Task 대시보드와_작업지시와_같은_숫자를_보여_준다()
    {
        var (orderNo, _) = await MondayAsync();
        At(Mon, 18);
        var report = await ReportAsync(Mon);
        var dashboard = await Run<DashboardService, DashboardData>(s => s.GetAsync(Mon.ToDateTime(TimeOnly.MinValue)));
        var saved = (await Run<WorkOrderService, IReadOnlyList<WorkOrder>>(s => s.GetOrdersAsync())).Single();

        Assert.Equal((47, 3, 1), (report.Day.FinishedGood, report.Day.Defect, report.RunningLots));
        Assert.Equal(dashboard.Day, report.Day.Day);
        var row = report.Orders.Single();
        Assert.Equal((orderNo, saved.GoodQty, saved.DefectQty), (row.OrderNo, row.TotalGood, row.TotalDefect));
        Assert.Equal(report.Day.FinishedGood, report.Orders.Sum(x => x.Good));
        Assert.Equal(report.Day.Defect, report.Orders.Sum(x => x.Defect));
        Assert.Equal(report.Day.Defect, report.Defects.Sum(x => x.Qty));
        Assert.Equal(report.Day.Defect, report.Runs.Sum(x => x.Defect));
        Assert.Equal(["SMT-01", "ASSY-01", "INSP-01"], report.Day.Equipments.Select(x => x.Code));
        Assert.Equal((480, 60, 98, 2), (report.Day.Equipments[0].PlannedMinutes, report.Day.Equipments[0].RunMinutes,
            report.Day.Equipments[0].Good, report.Day.Equipments[0].Defect));
        // 라인은 하나뿐이므로 공장 전체와 같아야 한다
        var line = report.Day.Lines.Single();
        Assert.Equal(("A", "A 라인", 47, 3, report.Day.Day), (line.Code, line.Name, line.FinishedGood, line.Defect, line.Result));
        Assert.Equal(report.Day.Equipments.Sum(x => x.PlannedMinutes), line.PlannedMinutes);
        Assert.False(report.IsClosed);
    }

    [Fact]
    public async Task 지난_보고서는_다시_뽑아도_수량이_같다()
    {
        var (_, night) = await MondayAsync();
        At(Tue, 6);
        var before = await ReportAsync(Mon);
        At(Tue, 9);
        await Run<LotService, LotInfo>(s => s.TrackOutAsync(night, [new DefectCount("ETC", 4)]));
        await StepAsync(night, Tue, 10, "INSP-01");
        At(Tue, 18);
        var after = await ReportAsync(Mon);

        Assert.True(before.IsClosed);
        Assert.Equal(before.Orders, after.Orders);
        Assert.Equal(before.Runs, after.Runs);
        Assert.Equal(before.Defects, after.Defects);
        Assert.Equal((before.Day.FinishedGood, before.Day.Defect, before.RunningLots), (after.Day.FinishedGood, after.Day.Defect, after.RunningLots));

        var tuesday = await ReportAsync(Tue);
        Assert.Equal((46, 4, 93, 7), (tuesday.Orders[0].Good, tuesday.Orders[0].Defect, tuesday.Orders[0].TotalGood, tuesday.Orders[0].TotalDefect));
        Assert.Equal((Mon, 47, 3), (tuesday.Previous!.Date, tuesday.Previous.Good, tuesday.Previous.Defect));
        Assert.Equal(0, tuesday.RunningLots);
    }

    [Fact]
    public async Task 앞_근무일은_주말과_휴일을_건너뛴다()
    {
        At(Mon, 9);
        Assert.Equal(Fri, (await ReportAsync(Mon)).Previous!.Date);
        await Run<CalendarService, Core.Calendar.SpecialDay>(s => s.SetSpecialDayAsync(Fri, "창립 기념일", null, null));
        Assert.Equal(Fri.AddDays(-1), (await ReportAsync(Mon)).Previous!.Date);
    }

    [Fact]
    public async Task 직접_등록한_실적은_합계에_넣지_않고_따로_알린다()
    {
        At(Mon, 9);
        var order = await StartedOrderAsync();
        await Run<WorkOrderService, WorkOrder>(s => s.ReportAsync(order, 30, 2));
        var report = await ReportAsync(Mon);
        Assert.Equal(0, report.Day.FinishedGood);
        Assert.Equal((order.OrderNo, "양품 30, 불량 2"), (report.Manuals.Single().OrderNo, report.Manuals.Single().Detail));
    }

    [Fact]
    public async Task 설비가_보낸_고장이_들어가고_거절한_신호는_빠진다()
    {
        At(Mon, 9);
        await EquipAsync("SMT-01", Guid.NewGuid().ToString());
        EquipmentMessage M(EquipmentEventType type) => new(Guid.NewGuid(), type, _clock.GetUtcNow(), Detail: "노즐 막힘");
        await Run<EquipmentService, string?>(s => s.HandleAsync("SMT-01", M(EquipmentEventType.Fault)));
        At(Mon, 9, 10);
        await Run<EquipmentService, string?>(s => s.RejectAsync("SMT-01", M(EquipmentEventType.Clear), "거절"));
        At(Mon, 9, 25);
        await Run<EquipmentService, string?>(s => s.HandleAsync("SMT-01", M(EquipmentEventType.Clear)));
        At(Mon, 12);
        var fault = (await ReportAsync(Mon)).Faults.Single();
        Assert.Equal(("SMT-01", "노즐 막힘", 25), (fault.Equipment, fault.Detail, fault.Minutes));
    }

    [Fact]
    public async Task 잘못된_날짜는_거절한다()
    {
        await Assert.ThrowsAsync<DomainException>(() => ReportAsync(Mon.AddYears(1)));
        await Assert.ThrowsAsync<DomainException>(() => ReportAsync(DateOnly.MinValue));
    }

    [Fact]
    public async Task 엑셀은_숫자와_날짜로_저장하고_수식처럼_보이는_글자는_글자로_둔다()
    {
        const string name = "=1+1", odd = "센서\u0001<&>";
        At(Mon, 9);
        await Run<MasterDataService, Item>(s => s.RegisterItemAsync("FG-EQ", name, ItemType.Finished, null, "EA", "R-FG100"));
        await Run<MasterDataService, Item>(s => s.RegisterItemAsync("FG-ODD", odd, ItemType.Finished, null, "EA", "R-FG100"));
        await EquipAsync("SMT-01");
        foreach (var item in new[] { "FG-EQ", "FG-ODD" })
        {
            var lot = await NewLotAsync((await StartedOrderAsync(item)).OrderNo);
            await StepAsync(lot, Mon, item == "FG-EQ" ? 10 : 11, "SMT-01", new DefectCount("SOLDER", 5));
        }
        At(Mon, 18);
        var password = Guid.NewGuid().ToString();
        await Run<UserService, User>(s => s.AddAsync("worker", "작업자", UserRole.Operator, password));
        var api = new MesApiClient(_factory.CreateClient());
        await api.LoginAsync("worker", password);

        using var book = new XLWorkbook(new MemoryStream(await api.GetDailyReportExcelAsync(Mon)));
        var json = await api.GetDailyReportAsync(Mon);
        var orders = book.Worksheet("작업지시");
        Assert.Equal((XLDataType.Text, name, false), (orders.Cell("C2").DataType, orders.Cell("C2").GetText(), orders.Cell("C2").HasFormula));
        Assert.Equal(odd, orders.Cell("C3").GetText());
        Assert.Equal(XLDataType.Number, orders.Cell("F2").DataType);
        Assert.Equal(json.Day.Defect, orders.Range("F2:F3").Cells().Sum(x => x.GetDouble()));

        var runs = book.Worksheet("공정 이력");
        Assert.Equal((XLDataType.DateTime, new DateTime(2026, 11, 30, 10, 0, 0)), (runs.Cell("G2").DataType, runs.Cell("G2").GetDateTime()));
        Assert.Equal(json.Runs.Count + 1, runs.LastRowUsed()!.RowNumber());
        Assert.Equal(json.DefectRate, book.Worksheet("요약").Cell("B8").GetDouble());
        Assert.Equal(json.Day.Lines[0].Result.Oee, book.Worksheet("라인").Cell("H2").GetDouble());
        Assert.Equal("없음", book.Worksheet("설비 고장").Cell("A2").GetText());

        using var holiday = new XLWorkbook(new MemoryStream(ReportWorkbook.Create(await ReportAsync(Fri.AddDays(1)))));
        Assert.Equal("OEE", holiday.Worksheet("요약").Cell("A9").GetText());
        Assert.True(holiday.Worksheet("요약").Cell("B9").IsEmpty());   // 쉬는 날의 OEE 는 0% 가 아니라 빈 칸
    }

    // ------------------------------------------------------------ 날마다 자동 저장

    private ReportWriter Writer => _factory.Services.GetServices<IHostedService>().OfType<ReportWriter>().Single();

    private string[] Files => Directory.GetFiles(_folder).Select(x => Path.GetFileName(x)!).Order().ToArray();

    [Fact]
    public async Task 없는_날의_보고서만_아침_6시부터_만든다()
    {
        At(Tue, 5, 59);
        Assert.Equal(7, await Writer.WriteMissingAsync(_folder));
        Assert.Equal("일일생산보고서_2026-11-29.xlsx", Files[^1]);   // 월요일 것은 아직

        At(Tue, 6);
        var old = Path.Combine(_folder, Files[0]);
        await File.WriteAllTextAsync(old, "사람이 고친 파일");
        Assert.Equal(1, await Writer.WriteMissingAsync(_folder));
        Assert.Equal("일일생산보고서_2026-11-30.xlsx", Files[^1]);
        Assert.Equal(0, await Writer.WriteMissingAsync(_folder));
        Assert.Equal("사람이 고친 파일", await File.ReadAllTextAsync(old));
        Assert.DoesNotContain(Files, x => x.EndsWith(".tmp"));
    }

    [Fact]
    public async Task 하루가_실패해도_나머지_날과_서버는_멈추지_않는다()
    {
        At(Tue, 6);
        Directory.CreateDirectory(Path.Combine(_folder, ReportWorkbook.FileName(Fri)));   // 이 이름으로는 파일을 만들 수 없다
        _factory.Dispose();
        _factory = Create(_folder);
        using var http = _factory.CreateClient();
        for (var i = 0; i < 100 && (!Directory.Exists(_folder) || !File.Exists(Path.Combine(_folder, ReportWorkbook.FileName(Mon)))); i++)
            await Task.Delay(100);

        Assert.Equal(6, Files.Count(x => x.EndsWith(".xlsx")));
        Assert.False(Writer.ExecuteTask!.IsCompleted);   // 다음 확인을 기다리는 중
        Assert.Equal("ok", await http.GetStringAsync("/health"));
    }
}
