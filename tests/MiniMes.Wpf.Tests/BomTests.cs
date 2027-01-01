using Microsoft.Extensions.DependencyInjection;
using MiniMes.Core.Materials;
using MiniMes.Core.Services;
using MiniMes.Core.WorkOrders;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Tests;

/// <summary>BOM 관리 화면과 Lot 을 만들 때의 예상 수량 (EP19)</summary>
public sealed class BomTests : IDisposable
{
    private readonly TestServer _server = new();
    public void Dispose() => _server.Dispose();

    private Task<T> ServerAsync<T>(Func<MaterialService, Task<T>> work) => _server.OtherTerminalAsync(work);
    private Task<IReadOnlyList<BomLine>> SavedAsync() => ServerAsync(s => s.GetBomAsync("FG-100"));

    private async Task<BomViewModel> OpenAsync()
    {
        var vm = _server.Client.GetRequiredService<BomViewModel>();
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task 공정과_원자재를_골라_추가하고_고치고_지운다()
    {
        var vm = await OpenAsync();
        Assert.Equal("FG-100", vm.Product?.ItemCode);
        Assert.Equal(["RM-PCB"], vm.Materials.Select(x => x.ItemCode));   // 원자재만
        Assert.Equal([10, 20, 30], vm.Steps.Select(x => x.OpSeq));
        Assert.False(vm.AddCommand.CanExecute(null));

        vm.Step = vm.Steps[1];
        vm.Child = vm.Materials[0];
        vm.QtyPer = "다섯";
        await vm.AddCommand.ExecuteAsync();
        Assert.True(vm.IsError);
        vm.QtyPer = "5";
        await vm.AddCommand.ExecuteAsync();
        Assert.Equal("추가했습니다: 20 공정 RM-PCB × 5", vm.Message);

        Assert.False(vm.ChangeCommand.CanExecute(null));
        vm.Selected = Assert.Single(vm.Lines);
        Assert.Equal("5", vm.EditQty);
        Assert.False(vm.ChangeCommand.CanExecute(null));   // 바꾼 것이 없다
        vm.EditQty = "1";
        await vm.ChangeCommand.ExecuteAsync();
        Assert.Equal("바꿨습니다: RM-PCB × 5 → 1", vm.Message);
        Assert.Equal(1, Assert.Single(await SavedAsync()).QtyPer);

        vm.Selected = vm.Lines[0];
        await vm.RemoveCommand.ExecuteAsync();
        Assert.Empty(vm.Lines);
        Assert.Empty(await SavedAsync());
    }

    [Fact]
    public async Task 다른_단말이_먼저_바꾸면_최신_수량을_보여_준다()
    {
        await ServerAsync(s => s.RegisterBomLineAsync("FG-100", 20, "RM-PCB", 5));
        var vm = await OpenAsync();
        vm.Selected = vm.Lines[0];
        await ServerAsync(s => s.ChangeBomLineAsync("FG-100", 20, "RM-PCB", 5, 2));

        vm.EditQty = "9";
        await vm.ChangeCommand.ExecuteAsync();
        Assert.True(vm.IsError);
        Assert.Contains("먼저 BOM 을 바꿨습니다", vm.Message);
        Assert.Equal(2, Assert.Single(vm.Lines).QtyPer);
    }

    [Fact]
    public async Task 작업자는_BOM을_바꿀_수_없다()
    {
        await ServerAsync(s => s.RegisterBomLineAsync("FG-100", 20, "RM-PCB", 5));
        await _server.LoginAsync("worker");
        var vm = await OpenAsync();
        (vm.Selected, vm.EditQty, vm.Step, vm.Child, vm.QtyPer) = (vm.Lines[0], "1", vm.Steps[0], vm.Materials[0], "1");
        Assert.False(vm.ChangeCommand.CanExecute(null) || vm.RemoveCommand.CanExecute(null) || vm.AddCommand.CanExecute(null));
    }

    [Fact]
    public async Task Lot_수량을_입력하면_부족한_원자재를_알려_준다()
    {
        var order = await _server.OtherTerminalAsync<WorkOrderService, WorkOrder>(s => s.CreateAsync("FG-100", 300));
        order = await _server.OtherTerminalAsync<WorkOrderService, WorkOrder>(s => s.ReleaseAsync(order));
        await _server.OtherTerminalAsync<WorkOrderService, WorkOrder>(s => s.StartAsync(order));
        var vm = _server.Client.GetRequiredService<LotsViewModel>();
        await vm.LoadAsync();
        vm.TargetOrder = vm.OpenOrders.Single();
        vm.Qty = "100";
        await vm.Forecasted;
        Assert.Contains("BOM 이 없는", vm.ForecastNote);

        await ServerAsync(s => s.RegisterBomLineAsync("FG-100", 20, "RM-PCB", 5));
        await ServerAsync(s => s.ReceiveAsync("RM-PCB", 300, null));
        vm.Qty = "60";
        await vm.Forecasted;
        Assert.Equal((300, 0), (vm.Forecast.Single().Need, vm.Forecast.Single().Short));
        Assert.Equal("", vm.ForecastNote);
        vm.Qty = "100";
        await vm.Forecasted;
        Assert.Equal(200, vm.Forecast.Single().Short);

        await vm.CreateCommand.ExecuteAsync();   // 부족해도 만들 수 있다
        Assert.False(vm.IsError, vm.Message);
        await vm.Forecasted;
        Assert.Empty(vm.Forecast);
        Assert.Single(vm.Lots);
    }
}
