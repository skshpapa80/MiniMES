using MiniMes.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniMes.Core.Common;
using MiniMes.Core.Services;
using MiniMes.Core.WorkOrders;
using MiniMes.Infrastructure.Persistence;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Tests;

public sealed class WorkOrderTests : IDisposable
{
    private readonly TestServer _server;
    private ServiceProvider _services => _server.Client;

    public WorkOrderTests()
    {
        _server = new TestServer(new FixedClock());
    }

    public void Dispose() => _server.Dispose();

    /// <summary>항상 2026-11-30 09:00 인 시계.</summary>
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private async Task<WorkOrdersViewModel> OpenAsync()
    {
        var vm = _services.GetRequiredService<WorkOrdersViewModel>();
        await vm.LoadAsync();
        return vm;
    }

    private async Task<WorkOrdersViewModel> OpenWithOrderAsync(string goal = "100")
    {
        var vm = await OpenAsync();
        vm.TargetItem = vm.Items.Single(x => x.ItemCode == "FG-100");
        vm.GoalQty = goal;
        await vm.CreateCommand.ExecuteAsync();
        Assert.False(vm.IsError, vm.Message);
        return vm;
    }

    /// <summary>다른 단말이 같은 DB 를 사용하는 상황.</summary>
    private Task<T> OtherTerminalAsync<T>(Func<WorkOrderService, Task<T>> work) => _server.OtherTerminalAsync(work);

    private static string EnabledButtons(WorkOrdersViewModel vm) => string.Join(",", new[]
    {
        (vm.ReleaseCommand, "확정"), (vm.StartCommand, "시작"), (vm.ReportCommand, "실적"),
        (vm.CompleteCommand, "완료"), (vm.CloseCommand, "마감"),
    }.Where(x => x.Item1.CanExecute(null)).Select(x => x.Item2));

    [Fact]
    public async Task 생성하면_번호가_매겨지고_선택된다()
    {
        var vm = await OpenWithOrderAsync();
        Assert.Equal("WO-261130-0001", vm.Selected?.OrderNo);
        Assert.Equal(WorkOrderState.Created, vm.Selected?.State);

        vm.GoalQty = "30";
        await vm.CreateCommand.ExecuteAsync();
        Assert.Equal("WO-261130-0002", vm.Selected?.OrderNo);
        Assert.Equal(2, vm.Orders.Count);
    }

    [Fact]
    public async Task 공정_루트가_없는_품목은_생산할_수_없다()
    {
        var vm = await OpenAsync();
        Assert.Equal(["FG-100"], vm.Items.Select(x => x.ItemCode));
        await Assert.ThrowsAsync<DomainException>(() => OtherTerminalAsync(s => s.CreateAsync("RM-PCB", 10)));
    }

    [Theory]
    [InlineData("0", "1 이상")]
    [InlineData("-5", "1 이상")]
    [InlineData("많이", "숫자로")]
    public async Task 잘못된_목표_수량은_거부한다(string goal, string expected)
    {
        var vm = await OpenAsync();
        vm.TargetItem = vm.Items[0];
        vm.GoalQty = goal;
        await vm.CreateCommand.ExecuteAsync();
        Assert.True(vm.IsError);
        Assert.Contains(expected, vm.Message);
        Assert.Empty(vm.Orders);
    }

    [Fact]
    public async Task 상태에_따라_켜지는_버튼이_달라진다()
    {
        var vm = await OpenWithOrderAsync();
        Assert.Equal("확정", EnabledButtons(vm));
        await vm.ReleaseCommand.ExecuteAsync();
        Assert.Equal("시작", EnabledButtons(vm));
        await vm.StartCommand.ExecuteAsync();
        Assert.Equal("실적,완료", EnabledButtons(vm));
        await vm.CompleteCommand.ExecuteAsync();
        Assert.Equal("마감", EnabledButtons(vm));
        await vm.CloseCommand.ExecuteAsync();
        Assert.Equal("", EnabledButtons(vm));
        Assert.Equal(WorkOrderState.Closed, vm.Selected?.State);

        vm.Selected = null;
        Assert.Equal("", EnabledButtons(vm));
    }

    [Fact]
    public async Task 실적을_등록하면_누적되고_달성률이_오른다()
    {
        var vm = await OpenWithOrderAsync();
        await vm.ReleaseCommand.ExecuteAsync();
        await vm.StartCommand.ExecuteAsync();
        vm.GoodQty = "40";
        vm.DefectQty = "2";
        await vm.ReportCommand.ExecuteAsync();
        vm.GoodQty = "30";
        await vm.ReportCommand.ExecuteAsync();

        Assert.False(vm.IsError, vm.Message);
        Assert.Equal(70, vm.Selected?.GoodQty);
        Assert.Equal(2, vm.Selected?.DefectQty);
        Assert.Equal(0.7, vm.Selected!.AchievementRate, 3);
        Assert.Equal("", vm.GoodQty);
    }

    [Theory]
    [InlineData("", "", "입력하세요")]
    [InlineData("-1", "", "0 이상")]
    [InlineData("a", "", "숫자로")]
    public async Task 잘못된_실적은_거부하고_입력값을_유지한다(string good, string defect, string expected)
    {
        var vm = await OpenWithOrderAsync();
        await vm.ReleaseCommand.ExecuteAsync();
        await vm.StartCommand.ExecuteAsync();
        vm.GoodQty = good;
        vm.DefectQty = defect;
        await vm.ReportCommand.ExecuteAsync();

        Assert.True(vm.IsError);
        Assert.Contains(expected, vm.Message);
        Assert.Equal(good, vm.GoodQty);
        Assert.Equal(0, vm.Selected?.GoodQty);
    }

    [Fact]
    public async Task 상태로_걸러_볼_수_있다()
    {
        var vm = await OpenWithOrderAsync();
        await vm.CreateCommand.ExecuteAsync();   // 목표 수량이 비어 실행되지 않음
        vm.GoalQty = "30";
        await vm.CreateCommand.ExecuteAsync();
        await vm.ReleaseCommand.ExecuteAsync();

        vm.Filter = vm.Filters.Single(x => x.State == WorkOrderState.Released);
        Assert.Equal(["WO-261130-0002"], vm.Orders.Select(x => x.OrderNo));
        vm.Filter = vm.Filters[0];
        Assert.Equal(2, vm.Orders.Count);
    }

    [Fact]
    public async Task 다른_단말이_먼저_확정했으면_안내하고_최신_상태를_보여_준다()
    {
        var vm = await OpenWithOrderAsync();
        var seen = vm.Selected!;
        await OtherTerminalAsync(s => s.ReleaseAsync(new(seen.OrderNo, seen.State)));

        await vm.ReleaseCommand.ExecuteAsync();   // 화면에는 아직 '생성'으로 보이는 상태

        Assert.True(vm.IsError);
        Assert.Contains("다른 단말에서 먼저", vm.Message);
        Assert.Equal(WorkOrderState.Released, vm.Selected?.State);
        Assert.Equal("시작", EnabledButtons(vm));
    }

    [Fact]
    public void ViewModel에_Item_이라는_속성을_두지_않는다()
    {
        // WPF 바인딩이 Item 을 인덱서로 오해해 NullReferenceException 이 난다
        Assert.DoesNotContain(typeof(PageViewModel).Assembly.GetTypes()
            .Where(x => x.IsAssignableTo(typeof(PageViewModel)))
            .SelectMany(x => x.GetProperties()), x => x.Name == "Item");
    }

    [Fact]
    public async Task 동시에_등록한_실적은_덮어쓰지_않는다()
    {
        var vm = await OpenWithOrderAsync();
        await vm.ReleaseCommand.ExecuteAsync();
        await vm.StartCommand.ExecuteAsync();

        await using var scope1 = _server.Server.CreateAsyncScope();
        await using var scope2 = _server.Server.CreateAsyncScope();
        var db1 = scope1.ServiceProvider.GetRequiredService<MesDbContext>();
        var db2 = scope2.ServiceProvider.GetRequiredService<MesDbContext>();
        var order1 = await db1.WorkOrders.SingleAsync();
        var order2 = await db2.WorkOrders.SingleAsync();   // 둘 다 같은 값을 읽음

        order1.ReportResult(10, 0);
        await db1.SaveChangesAsync();
        order2.ReportResult(20, 0);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db2.SaveChangesAsync());

        await vm.LoadAsync();
        Assert.Equal(10, vm.Selected?.GoodQty);
    }
}
