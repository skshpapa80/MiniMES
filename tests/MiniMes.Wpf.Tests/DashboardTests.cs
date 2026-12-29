using MiniMes.Contracts;
using MiniMes.Core.Quality;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniMes.Core.Lots;
using MiniMes.Core.Services;
using MiniMes.Core.WorkOrders;
using MiniMes.Infrastructure.Persistence;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Tests;

public sealed class DashboardTests : IDisposable
{
    private readonly MovingClock _clock = new() { Now = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero) };
    private readonly TestServer _server;
    private ServiceProvider _services => _server.Client;

    public DashboardTests()
    {
        _server = new TestServer(_clock);
    }

    public void Dispose() => _server.Dispose();

    private sealed class MovingClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public void At(int hour, int minute = 0) => Now = new(Now.Date.AddHours(hour).AddMinutes(minute), TimeSpan.Zero);
    }

    private Task<T> DoAsync<TService, T>(Func<TService, Task<T>> work) where TService : notnull =>
        _server.OtherTerminalAsync(work);

    private async Task<Lot> NewLotAsync(int qty)
    {
        var order = await DoAsync<WorkOrderService, WorkOrder>(s => s.CreateAsync("FG-100", 1000));
        order = await DoAsync<WorkOrderService, WorkOrder>(s => s.ReleaseAsync(order));
        order = await DoAsync<WorkOrderService, WorkOrder>(s => s.StartAsync(order));
        return await DoAsync<LotService, Lot>(s => s.CreateAsync(order.OrderNo, "A", qty));
    }

    private async Task StepAsync(string lotId, string eq, int inMin, int outMin, int defect = 0)
    {
        _clock.At(9, inMin);
        await DoAsync<LotService, LotInfo>(s => s.TrackInAsync(lotId, eq));
        _clock.At(9, outMin);
        await DoAsync<LotService, LotInfo>(s => s.TrackOutAsync(lotId, defect == 0 ? [] : [new("SOLDER", defect)]));
    }

    private async Task<DashboardViewModel> OpenAsync()
    {
        var vm = _services.GetRequiredService<DashboardViewModel>();
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task 공정을_진행하면_수율과_생산량이_집계된다()
    {
        var lot = await NewLotAsync(50);
        await StepAsync(lot.LotId, "SMT-01", 0, 20);
        await StepAsync(lot.LotId, "ASSY-01", 20, 50, defect: 2);
        await StepAsync(lot.LotId, "INSP-01", 50, 65);
        _clock.At(18);
        await _server.LoginAsync();   // 8시간이 지나 다시 로그인
        var vm = await OpenAsync();

        Assert.Equal((48, 2, 0), (vm.Data!.FinishedGood, vm.Data.Defect, vm.Data.RunningLots));
        Assert.Equal(["SMT 실장", "조립", "최종 검사"], vm.Data.Yields.Select(x => x.StepName));
        Assert.Equal(0.96, vm.Data.Yields[1].Yield, 6);
        Assert.Equal(9, vm.Data.Hours.Count);
        Assert.Equal(60.0 / 180, vm.Data.Hours[0].Result.Availability!.Value, 6);   // 설비 3대 중 60분
        Assert.Equal(0, vm.Data.Hours[2].Result.Oee);
    }

    [Fact]
    public async Task 공정_중인_Lot은_아직_완성이_아니다()
    {
        var lot = await NewLotAsync(50);
        _clock.At(9, 10);
        await DoAsync<LotService, LotInfo>(s => s.TrackInAsync(lot.LotId, "SMT-01"));
        _clock.At(9, 30);
        var vm = await OpenAsync();

        Assert.Equal((0, 1), (vm.Data!.FinishedGood, vm.Data.RunningLots));
        Assert.Equal(20.0 / 30, vm.Data.Hours[0].Result.Availability!.Value, 6);
        Assert.Null(vm.Data.Hours[1].Result.Oee);   // 아직 오지 않은 시간
    }

    [Fact]
    public async Task 서버가_알리면_다시_읽고_멈추면_받지_않는다()
    {
        var vm = await OpenAsync();
        Assert.Contains("연결 끊김", vm.LiveText);
        var reading = Task.CompletedTask;
        vm.Live.Changed += () => reading = Task.WhenAll(reading, vm.OpenAsync());   // 화면(DashboardView)이 하는 일
        vm.Live.Start();
        await UntilAsync(() => vm.LiveText == "● 실시간");

        var lot = await NewLotAsync(50);
        await DoAsync<LotService, LotInfo>(s => s.TrackInAsync(lot.LotId, "SMT-01"));
        await UntilAsync(() => vm.Data!.RunningLots == 1);

        vm.Live.Stop();
        await Task.Delay(100);
        await reading;   // 멈추기 전에 시작한 읽기는 끝까지 간다. 그 뒤에 바꿔야 "멈추면 받지 않는다"를 확인할 수 있다.
        await DoAsync<LotService, LotInfo>(s => s.TrackOutAsync(lot.LotId, []));
        await Task.Delay(600);
        Assert.Equal(1, vm.Data!.RunningLots);

        vm.Live.Start();   // 다시 열면 놓친 변경까지 읽는다
        await UntilAsync(() => vm.Data!.RunningLots == 0);
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 100 && !done(); i++) await Task.Delay(50);
        Assert.True(done());
    }

    [Fact]
    public async Task 점심과_계획_정지는_OEE에서_빠진다()
    {
        await DoAsync<CalendarService, object>(async s => await s.AddStopAsync(_clock.Now.Date.AddHours(14), _clock.Now.Date.AddHours(18), "smt-01", "정기 점검"));
        var lot = await NewLotAsync(50);
        _clock.At(9);
        await DoAsync<LotService, LotInfo>(s => s.TrackInAsync(lot.LotId, "SMT-01"));
        _clock.At(14);
        await DoAsync<LotService, LotInfo>(s => s.TrackOutAsync(lot.LotId, []));
        _clock.At(18);
        await _server.LoginAsync();
        var vm = await OpenAsync();

        Assert.Equal(1, vm.Data!.Day.Availability!.Value, 6);   // 9~14시에서 점심을 뺀 4시간 모두 가동
        Assert.Equal(1000.0 / (4 * 3600), vm.Data.Day.Performance!.Value, 6);
        Assert.Equal((0, null), (vm.Data.Hours[3].PlannedMinutes, vm.Data.Hours[3].Result.Oee));
        Assert.Contains("계획 480분", vm.PlanText);
        Assert.Contains("14:00~18:00 SMT-01 · 정기 점검", vm.PlanText);
    }

    [Fact]
    public async Task 밤을_넘긴_작업도_이튿날_달력으로_나눈다()
    {
        var lot = await NewLotAsync(50);
        _clock.At(17);
        await DoAsync<LotService, LotInfo>(s => s.TrackInAsync(lot.LotId, "SMT-01"));
        _clock.Now = _clock.Now.Date.AddDays(1).AddHours(10);
        await DoAsync<LotService, LotInfo>(s => s.TrackOutAsync(lot.LotId, []));
        await _server.LoginAsync();
        var vm = await OpenAsync();
        Assert.Equal(1, vm.Data!.Hours[0].Result.Availability!.Value, 6);
        Assert.Equal(500.0 / 3600, vm.Data.Hours[0].Result.Performance!.Value, 6);   // 50개 × 20초의 절반
    }

    [Fact]
    public async Task 휴무일에는_시간대가_없고_이유를_보여_준다()
    {
        var vm = await OpenAsync();
        vm.Date = new DateTime(2026, 11, 29);   // 일요일
        await vm.Loaded;
        Assert.Empty(vm.Data!.Hours);
        Assert.StartsWith("휴무", vm.PlanText);
    }

    [Fact]
    public async Task 이력이_없는_날짜를_고르면_비어_있다()
    {
        var lot = await NewLotAsync(10);
        await StepAsync(lot.LotId, "SMT-01", 0, 10);
        var vm = await OpenAsync();
        Assert.Single(vm.Data!.Yields);

        vm.Date = vm.Date.AddDays(-1);
        await vm.Loaded;
        Assert.Empty(vm.Data!.Yields);
        Assert.Null(vm.Data.Day.Oee);
        Assert.Equal(vm.Date, vm.Data.Date);
    }

    [Fact]
    public async Task 자정이_지나면_새_날짜를_보여_준다()
    {
        var vm = await OpenAsync();
        _clock.Now = _clock.Now.AddDays(1);
        await _server.LoginAsync();
        await vm.LoadAsync();
        Assert.Equal(new DateTime(2026, 12, 1), vm.Date);

        // 지난 날짜를 일부러 고른 경우에는 그대로 둔다
        vm.Date = new DateTime(2026, 11, 30);
        _clock.Now = _clock.Now.AddDays(1);
        await _server.LoginAsync();
        await vm.LoadAsync();
        Assert.Equal(new DateTime(2026, 11, 30), vm.Date);
    }

    [Fact]
    public async Task 공정을_등록할_때_표준_시간을_넣을_수_있다()
    {
        var vm = _services.GetRequiredService<RoutesViewModel>();
        await vm.LoadAsync();
        Assert.Equal([20, 30, 15], vm.Steps.Select(x => x.StdSeconds));

        vm.OpSeq = "15";
        vm.OpCode = "AOI";
        vm.OpName = "외관 검사";
        vm.StdSeconds = "7.5";
        await vm.SaveCommand.ExecuteAsync();
        Assert.False(vm.IsError, vm.Message);
        Assert.Equal(7.5, vm.Steps.Single(x => x.OpCode == "AOI").StdSeconds);

        vm.OpSeq = "16";
        vm.OpCode = "X";
        vm.OpName = "X";
        foreach (var bad in new[] { "-1", "NaN", "∞", "x" })
        {
            vm.StdSeconds = bad;
            await vm.SaveCommand.ExecuteAsync();
            Assert.True(vm.IsError, bad);
        }
    }
}
