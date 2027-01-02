using MiniMes.Core.Equipments;
using MiniMes.Contracts;
using MiniMes.Core.Quality;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Common;
using MiniMes.Core.Lots;
using MiniMes.Core.Materials;
using MiniMes.Core.Services;
using MiniMes.Core.WorkOrders;
using MiniMes.Infrastructure.Persistence;
using MiniMes.Infrastructure.Repositories;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Tests;

public sealed class LotTests : IDisposable
{
    private readonly SaveHook _hook = new();
    private readonly TestServer _server;
    private ServiceProvider _services => _server.Client;

    public LotTests()
    {
        _server = new TestServer(new FixedClock(), s =>
        {
            s.AddSingleton(_hook);
            s.AddScoped<IWorkOrderRepository, HookedOrders>();
            s.AddScoped<ILotRepository, HookedLots>();
            s.AddScoped<IUnitOfWork>(sp => new HookedUnitOfWork(
                ActivatorUtilities.CreateInstance<DuplicateAwareUnitOfWork>(sp), _hook));
        });
    }

    public void Dispose() => _server.Dispose();

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    /// <summary>저장 직전이나 첫 번째 조회 직후에 다른 단말이 끼어드는 상황을 한 번 만든다.</summary>
    private sealed class SaveHook
    {
        public Func<Task>? BeforeNextSave { get; set; }
        public Func<Task>? AfterNextRead { get; set; }

        public async Task<T> ReadAsync<T>(Task<T> read)
        {
            var result = await read;
            var after = AfterNextRead;
            AfterNextRead = null;
            if (after != null) await after();
            return result;
        }
    }

    private sealed class HookedOrders(MesDbContext db, SaveHook hook) : EfWorkOrderRepository(db), IWorkOrderRepository
    {
        Task<WorkOrder?> IWorkOrderRepository.FindAsync(string orderNo, CancellationToken ct) => hook.ReadAsync(FindAsync(orderNo, ct));
    }

    private sealed class HookedLots(MesDbContext db, SaveHook hook) : EfLotRepository(db), ILotRepository
    {
        Task<IReadOnlyList<Lot>> ILotRepository.ListByOrderAsync(string orderNo, CancellationToken ct) => hook.ReadAsync(ListByOrderAsync(orderNo, ct));
    }

    private sealed class HookedUnitOfWork(IUnitOfWork inner, SaveHook hook) : IUnitOfWork
    {
        public async Task SaveChangesAsync(CancellationToken ct = default)
        {
            var before = hook.BeforeNextSave;
            hook.BeforeNextSave = null;
            if (before != null) await before();
            await inner.SaveChangesAsync(ct);
        }
    }

    private Task<T> OtherTerminalAsync<TService, T>(Func<TService, Task<T>> work) where TService : notnull =>
        _server.OtherTerminalAsync(work);

    private async Task<WorkOrder> StartedOrderAsync(int goal = 100)
    {
        var order = await OtherTerminalAsync<WorkOrderService, WorkOrder>(s => s.CreateAsync("FG-100", goal));
        order = await OtherTerminalAsync<WorkOrderService, WorkOrder>(s => s.ReleaseAsync(order));
        return await OtherTerminalAsync<WorkOrderService, WorkOrder>(s => s.StartAsync(order));
    }

    private Task<Lot> NewLotAsync(string orderNo, int qty) =>
        OtherTerminalAsync<LotService, Lot>(s => s.CreateAsync(orderNo, "A", qty));

    private async Task<WorkOrder> ReadOrderAsync(string orderNo) =>
        (await OtherTerminalAsync<WorkOrderService, IReadOnlyList<WorkOrder>>(s => s.GetOrdersAsync()))
        .Single(x => x.OrderNo == orderNo);

    private PopViewModel? _pop;

    /// <summary>한 테스트에서는 같은 POP 화면에 이어서 스캔한다.</summary>
    private async Task<PopViewModel> ScanAsync(string barcode)
    {
        var vm = _pop ??= _services.GetRequiredService<PopViewModel>();
        vm.Barcode = barcode;
        await vm.ScanCommand.ExecuteAsync();
        return vm;
    }

    private async Task<LotsViewModel> OpenLotsAsync()
    {
        var vm = _services.GetRequiredService<LotsViewModel>();
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task 진행_중인_작업지시에서_Lot을_만든다()
    {
        var order = await StartedOrderAsync();
        var vm = await OpenLotsAsync();
        vm.TargetOrder = vm.OpenOrders.Single();
        vm.LineCode = "a";
        vm.Qty = "50";
        await vm.CreateCommand.ExecuteAsync();

        Assert.False(vm.IsError, vm.Message);
        Assert.Equal("L261130-A-0001", vm.Selected?.LotId);
        Assert.Equal(order.OrderNo, vm.Selected?.OrderNo);
        Assert.Equal(order.OrderNo, vm.TargetOrder?.OrderNo);   // 이어서 만들 수 있게 선택 유지
    }

    [Theory]
    [InlineData("A", "0", "1 이상")]
    [InlineData("A", "x", "숫자로")]
    [InlineData("A-1", "10", "라인 코드")]
    [InlineData("A", "101", "더 만들 수 있는 수량: 100")]
    public async Task 잘못된_Lot은_만들_수_없다(string line, string qty, string expected)
    {
        await StartedOrderAsync();
        var vm = await OpenLotsAsync();
        vm.TargetOrder = vm.OpenOrders.Single();
        vm.LineCode = line;
        vm.Qty = qty;
        await vm.CreateCommand.ExecuteAsync();

        Assert.True(vm.IsError);
        Assert.Contains(expected, vm.Message);
        Assert.Empty(vm.Lots);
    }

    /// <summary>Lot 이 먼저 생겼으면 규칙이, 확인한 뒤에 생겼으면 저장이 막아야 한다.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task 완료나_실적_등록_중에_Lot이_생기면_거부한다(bool report, bool beforeSave)
    {
        var order = await StartedOrderAsync();
        Func<Task> otherTerminal = () => NewLotAsync(order.OrderNo, 60);
        if (beforeSave) _hook.BeforeNextSave = otherTerminal;
        else _hook.AfterNextRead = otherTerminal;

        var error = await Record.ExceptionAsync(() => OtherTerminalAsync<WorkOrderService, WorkOrder>(
            s => report ? s.ReportAsync(order, 50, 0) : s.CompleteAsync(order)));
        Assert.IsType(beforeSave ? typeof(DbUpdateConcurrencyException) : typeof(DomainException), error);

        var saved = await ReadOrderAsync(order.OrderNo);
        Assert.Equal((WorkOrderState.InProgress, 0), (saved.State, saved.GoodQty));
        var lot = Assert.Single(await OtherTerminalAsync<LotService, IReadOnlyList<Lot>>(s => s.GetLotsAsync()));
        await OtherTerminalAsync<LotService, LotInfo>(s => s.TrackInAsync(lot.LotId, null));   // 만든 Lot 은 투입할 수 있다
    }

    [Fact]
    public async Task 세_공정을_마치면_이력이_쌓이고_작업지시_실적이_오른다()
    {
        var order = await StartedOrderAsync();
        var lot = await NewLotAsync(order.OrderNo, 50);
        var vm = await ScanAsync(lot.LotId);

        Assert.Equal("SMT", vm.Info?.Next?.OpCode);
        vm.Equipment = "eq-01";
        await vm.TrackInCommand.ExecuteAsync();
        Assert.Equal("SMT", vm.Info?.Current?.OpCode);
        await vm.TrackOutCommand.ExecuteAsync();

        await vm.TrackInCommand.ExecuteAsync();
        vm.Defects.Single(x => x.Code == "SOLDER").Qty = "2";
        await vm.TrackOutCommand.ExecuteAsync();
        Assert.Equal(0, (await ReadOrderAsync(order.OrderNo)).GoodQty);    // 양품은 아직
        Assert.Equal(2, (await ReadOrderAsync(order.OrderNo)).DefectQty);  // 불량은 바로

        await vm.TrackInCommand.ExecuteAsync();
        await vm.TrackOutCommand.ExecuteAsync();

        Assert.False(vm.IsError, vm.Message);
        Assert.Equal(LotStatus.Finished, vm.Info?.Lot.Status);
        Assert.Equal(["SMT", "ASSY", "INSP"], vm.Info!.Lot.Histories.Select(x => x.StepCode));
        Assert.Equal("EQ-01", vm.Info.Lot.Histories[0].EquipmentCode);
        var saved = await ReadOrderAsync(order.OrderNo);
        Assert.Equal((48, 2), (saved.GoodQty, saved.DefectQty));
    }

    [Fact]
    public async Task 불량은_코드별로_입력하고_완료하면_입력칸을_비운다()
    {
        var order = await StartedOrderAsync();
        var lot = await NewLotAsync(order.OrderNo, 20);
        var vm = await ScanAsync(lot.LotId);
        Assert.Equal(["ETC", "FUNC", "MISSING", "SCRATCH", "SOLDER"], vm.Defects.Select(x => x.Code));

        await vm.TrackInCommand.ExecuteAsync();
        Assert.Equal("불량", vm.DefectLabel);
        vm.Defects.Single(x => x.Code == "MISSING").Qty = "3";
        vm.Defects.Single(x => x.Code == "SCRATCH").Qty = "1";
        await vm.TrackOutCommand.ExecuteAsync();

        Assert.False(vm.IsError, vm.Message);
        Assert.Equal([("MISSING", 3), ("SCRATCH", 1)], vm.Info!.Lot.Defects.Select(x => (x.DefectCode, x.Qty)));
        Assert.All(vm.Defects, x => Assert.Equal("", x.Qty));
        Assert.Equal(16, vm.Info.Lot.Qty);

        await vm.TrackInCommand.ExecuteAsync();
        await vm.TrackOutCommand.ExecuteAsync();
        await vm.TrackInCommand.ExecuteAsync();
        Assert.Equal("검사 불량", vm.DefectLabel);   // 검사 공정은 따로 표시
    }

    [Fact]
    public async Task 앞_공정의_설비가_다음_공정에_남지_않는다()
    {
        var order = await StartedOrderAsync();
        var lot = await NewLotAsync(order.OrderNo, 10);
        var vm = await ScanAsync(lot.LotId);
        vm.Equipment = "SMT-01";
        await vm.TrackInCommand.ExecuteAsync();
        await vm.TrackOutCommand.ExecuteAsync();
        await vm.TrackInCommand.ExecuteAsync();   // 설비를 입력하지 않음

        Assert.Equal(["SMT-01", null], vm.Info!.Lot.Histories.Select(x => x.EquipmentCode));
    }

    [Fact]
    public async Task 투입이_거부되면_입력한_설비를_유지한다()
    {
        var order = await StartedOrderAsync();
        var lot = await NewLotAsync(order.OrderNo, 10);
        var vm = await ScanAsync(lot.LotId);
        await OtherTerminalAsync<LotService, LotInfo>(s => s.TrackInAsync(lot.LotId, "EQ-9"));
        vm.Equipment = "SMT-01";
        await vm.TrackInCommand.ExecuteAsync();

        Assert.True(vm.IsError);
        Assert.Equal("SMT-01", vm.Equipment);
        Assert.Equal("EQ-9", Assert.Single(vm.Info!.Lot.Histories).EquipmentCode);
    }

    [Fact]
    public async Task Lot_상태에_맞는_버튼만_켜진다()
    {
        var order = await StartedOrderAsync();
        var lot = await NewLotAsync(order.OrderNo, 10);
        var vm = await ScanAsync(lot.LotId);
        Assert.True(vm.TrackInCommand.CanExecute(null));
        Assert.False(vm.TrackOutCommand.CanExecute(null));

        await vm.TrackInCommand.ExecuteAsync();
        Assert.False(vm.TrackInCommand.CanExecute(null));
        Assert.True(vm.TrackOutCommand.CanExecute(null));

        vm.Defects.Single(x => x.Code == "SOLDER").Qty = "10";   // 전량 불량이면 남은 공정 없이 종료
        await vm.TrackOutCommand.ExecuteAsync();
        Assert.Equal(LotStatus.Finished, vm.Info?.Lot.Status);
        Assert.False(vm.TrackInCommand.CanExecute(null));
        Assert.False(vm.TrackOutCommand.CanExecute(null));
    }

    [Fact]
    public async Task 바코드는_공백과_소문자를_허용하고_없는_Lot은_안내한다()
    {
        var order = await StartedOrderAsync();
        var lot = await NewLotAsync(order.OrderNo, 10);
        var vm = await ScanAsync($" {lot.LotId.ToLowerInvariant()} ");
        Assert.Equal(lot.LotId, vm.Info?.Lot.LotId);
        Assert.Equal("", vm.Barcode);

        await ScanAsync("NO-LOT");
        Assert.True(vm.IsError);
        Assert.Null(vm.Info);   // 이전 Lot 이 남아 잘못 처리되지 않게
        Assert.False(vm.TrackInCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("11")]
    [InlineData("-1")]
    [InlineData("x")]
    public async Task 잘못된_불량_수량은_저장하지_않는다(string defect)
    {
        var order = await StartedOrderAsync();
        var lot = await NewLotAsync(order.OrderNo, 10);
        var vm = await ScanAsync(lot.LotId);
        await vm.TrackInCommand.ExecuteAsync();
        vm.Defects.Single(x => x.Code == "SOLDER").Qty = defect;
        await vm.TrackOutCommand.ExecuteAsync();

        Assert.True(vm.IsError);
        Assert.Equal(LotStatus.Running, vm.Info?.Lot.Status);
        Assert.Equal(defect, vm.Defects.Single(x => x.Code == "SOLDER").Qty);
        Assert.Equal(0, (await ReadOrderAsync(order.OrderNo)).DefectQty);
    }

    [Fact]
    public async Task 불량이_난_만큼_Lot을_더_만들_수_있다()
    {
        var order = await StartedOrderAsync(goal: 10);
        var lot = await NewLotAsync(order.OrderNo, 10);
        var vm = await ScanAsync(lot.LotId);
        await vm.TrackInCommand.ExecuteAsync();
        vm.Defects.Single(x => x.Code == "SOLDER").Qty = "3";
        await vm.TrackOutCommand.ExecuteAsync();

        Assert.Equal("L261130-A-0002", (await NewLotAsync(order.OrderNo, 3)).LotId);
    }

    [Fact]
    public async Task 끝나지_않은_Lot이_있으면_작업지시를_완료할_수_없다()
    {
        var order = await StartedOrderAsync();
        var lot = await NewLotAsync(order.OrderNo, 10);
        var ex = await Assert.ThrowsAsync<MiniMes.Core.Common.DomainException>(() =>
            OtherTerminalAsync<WorkOrderService, WorkOrder>(s => s.CompleteAsync(order)));
        Assert.Contains(lot.LotId, ex.Message);

        // Lot 이 있는 작업지시는 실적을 손으로 넣을 수 없다 (이중 집계 방지)
        await Assert.ThrowsAsync<MiniMes.Core.Common.DomainException>(() =>
            OtherTerminalAsync<WorkOrderService, WorkOrder>(s => s.ReportAsync(order, 10, 0)));
    }

    [Fact]
    public async Task 번호가_겹치면_다음_번호로_다시_만든다()
    {
        var order = await StartedOrderAsync();
        var vm = await OpenLotsAsync();
        vm.TargetOrder = vm.OpenOrders.Single();
        vm.Qty = "10";
        _hook.BeforeNextSave = () => NewLotAsync(order.OrderNo, 20);   // 저장 직전, 다른 단말이 0001 을 차지
        await vm.CreateCommand.ExecuteAsync();

        Assert.False(vm.IsError, vm.Message);
        Assert.Equal("L261130-A-0002", vm.Selected?.LotId);
        Assert.Equal(2, vm.Lots.Count);
    }

    [Fact]
    public async Task 다른_라인에서_동시에_만들어도_목표를_넘지_않는다()
    {
        await _server.OtherTerminalAsync<FacilityService, Line>(s => s.AddLineAsync("B", "B 라인"));
        var order = await StartedOrderAsync(goal: 100);
        var vm = await OpenLotsAsync();
        vm.TargetOrder = vm.OpenOrders.Single();
        vm.LineCode = "B";   // 번호가 겹치지 않는 다른 라인
        vm.Qty = "60";
        _hook.BeforeNextSave = () => NewLotAsync(order.OrderNo, 60);
        await vm.CreateCommand.ExecuteAsync();

        Assert.True(vm.IsError);
        Assert.Contains("더 만들 수 있는 수량: 40", vm.Message);
    }

    [Fact]
    public async Task Lot을_만드는_사이_작업지시가_완료되면_거부한다()
    {
        var order = await StartedOrderAsync();
        var vm = await OpenLotsAsync();
        vm.TargetOrder = vm.OpenOrders.Single();
        vm.Qty = "10";
        _hook.BeforeNextSave = () => OtherTerminalAsync<WorkOrderService, WorkOrder>(s => s.CompleteAsync(order));
        await vm.CreateCommand.ExecuteAsync();

        Assert.True(vm.IsError);
        Assert.Contains("진행 중인 작업지시가 아닙니다", vm.Message);
    }

    [Fact]
    public async Task 서로_다른_Lot을_동시에_완료해도_실적이_모두_더해진다()
    {
        var order = await StartedOrderAsync();
        var lot1 = await NewLotAsync(order.OrderNo, 10);
        var lot2 = await NewLotAsync(order.OrderNo, 10);
        await OtherTerminalAsync<LotService, LotInfo>(s => s.TrackInAsync(lot2.LotId, null));
        var vm = await ScanAsync(lot1.LotId);
        await vm.TrackInCommand.ExecuteAsync();

        vm.Defects.Single(x => x.Code == "SOLDER").Qty = "1";
        _hook.BeforeNextSave = () => OtherTerminalAsync<LotService, LotInfo>(s => s.TrackOutAsync(lot2.LotId, [new("SOLDER", 2)]));
        await vm.TrackOutCommand.ExecuteAsync();

        Assert.False(vm.IsError, vm.Message);
        Assert.Equal(3, (await ReadOrderAsync(order.OrderNo)).DefectQty);
    }

    [Fact]
    public async Task 같은_Lot을_두_단말이_완료하면_한_번만_처리된다()
    {
        var order = await StartedOrderAsync();
        var lot = await NewLotAsync(order.OrderNo, 10);
        var vm = await ScanAsync(lot.LotId);
        await vm.TrackInCommand.ExecuteAsync();

        vm.Defects.Single(x => x.Code == "SOLDER").Qty = "1";
        _hook.BeforeNextSave = () => OtherTerminalAsync<LotService, LotInfo>(s => s.TrackOutAsync(lot.LotId, [new("SOLDER", 1)]));
        await vm.TrackOutCommand.ExecuteAsync();

        Assert.True(vm.IsError);
        Assert.Equal(9, vm.Info?.Lot.Qty);
        Assert.Equal(1, (await ReadOrderAsync(order.OrderNo)).DefectQty);
    }

    [Fact]
    public async Task 저장_직전에_다른_라인이_같은_원자재를_쓰면_잔량을_다시_보고_거부한다()
    {
        await OtherTerminalAsync<MaterialService, BomLine>(s => s.RegisterBomLineAsync("FG-100", 10, "RM-PCB", 1));
        var pcb = await OtherTerminalAsync<MaterialService, MaterialLot>(s => s.ReceiveAsync("RM-PCB", 100, null));
        var order = await StartedOrderAsync(200);
        var mine = await NewLotAsync(order.OrderNo, 50);
        var other = await NewLotAsync(order.OrderNo, 60);

        var vm = await ScanAsync(mine.LotId);
        Assert.Equal("필요 원자재: RM-PCB 50개", vm.Needs);
        vm.Materials = pcb.MaterialLotId;
        _hook.BeforeNextSave = () => OtherTerminalAsync<LotService, LotInfo>(s => s.TrackInAsync(other.LotId, null, [pcb.MaterialLotId]));
        await vm.TrackInCommand.ExecuteAsync();

        Assert.True(vm.IsError);
        Assert.Contains("RM-PCB 10개 더", vm.Message);
        Assert.Equal(LotStatus.Waiting, vm.Info?.Lot.Status);
        Assert.Equal(pcb.MaterialLotId, vm.Materials);   // 입력은 남긴다
        var left = await OtherTerminalAsync<MaterialService, IReadOnlyList<MaterialLot>>(s => s.GetMaterialLotsAsync(null));
        Assert.Equal(40, left.Single().RemainingQty);

        await OtherTerminalAsync<MaterialService, MaterialLot>(s => s.ReceiveAsync("RM-PCB", 10, null));
        vm.Materials = $"{pcb.MaterialLotId}, {left.Single().MaterialLotId[..^1]}2";
        await vm.TrackInCommand.ExecuteAsync();
        Assert.False(vm.IsError, vm.Message);
        Assert.Equal([40, 10], vm.Info!.Lot.Materials.Select(x => x.Qty));
        Assert.Equal("", vm.Materials);
        Assert.Equal("", vm.Needs);
    }
}