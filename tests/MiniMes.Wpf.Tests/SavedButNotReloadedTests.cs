using System.Net.Http;
using Microsoft.Extensions.DependencyInjection;
using MiniMes.ApiClient;
using MiniMes.Contracts;
using MiniMes.Core.Lots;
using MiniMes.Core.WorkOrders;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Tests;

/// <summary>저장은 되었는데 바로 뒤의 조회가 실패하면, 실패로 보여 사용자가 다시 누르게 된다.</summary>
public sealed class SavedButNotReloadedTests : IDisposable
{
    private const string NotReloaded = "다시 읽지 못했습니다";

    private readonly ReadBreaker _network = new();
    private readonly TestServer _server;
    private readonly MesApiClient _api;

    public SavedButNotReloadedTests()
    {
        _server = new TestServer(network: _network);
        _api = _server.Client.GetRequiredService<MesApiClient>();
    }

    public void Dispose() => _server.Dispose();

    /// <summary>끊으면 조회(GET)만 실패한다. 저장은 서버까지 간다.</summary>
    private sealed class ReadBreaker : DelegatingHandler
    {
        public bool Broken { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Broken && request.Method == HttpMethod.Get ? throw new HttpRequestException("refused") : base.SendAsync(request, ct);
    }

    private async Task<T> OpenAsync<T>() where T : PageViewModel
    {
        var vm = _server.Client.GetRequiredService<T>();
        await vm.LoadAsync();
        return vm;
    }

    private async Task<WorkOrderDto> StartedOrderAsync() =>
        await _api.StartAsync(await _api.ReleaseAsync(await _api.CreateOrderAsync("FG-100", 100)));

    private static void AssertSaved(PageViewModel vm, string expected)
    {
        Assert.False(vm.IsError, vm.Message);
        Assert.Contains(expected, vm.Message);
        Assert.Contains(NotReloaded, vm.Message);
    }

    [Fact]
    public async Task 품목()
    {
        var vm = await OpenAsync<ItemsViewModel>();
        (vm.Code, vm.Name) = ("fg-200", "온도 모듈");
        _network.Broken = true;
        await vm.SaveCommand.ExecuteAsync();

        AssertSaved(vm, "저장했습니다: FG-200");
        Assert.Equal(("", ""), (vm.Code, vm.Name));
        Assert.False(vm.SaveCommand.CanExecute(null));   // 다시 누를 수 없다
    }

    [Fact]
    public async Task 공정()
    {
        var vm = await OpenAsync<RoutesViewModel>();
        (vm.OpSeq, vm.OpCode, vm.OpName) = ("15", "AOI", "외관 검사");
        _network.Broken = true;
        await vm.SaveCommand.ExecuteAsync();

        AssertSaved(vm, "저장했습니다: R-FG100 15번 공정");
        Assert.Equal("", vm.OpSeq);
        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task 작업지시_만들기()
    {
        var vm = await OpenAsync<WorkOrdersViewModel>();
        (vm.TargetItem, vm.GoalQty) = (vm.Items.Single(), "100");
        _network.Broken = true;
        await vm.CreateCommand.ExecuteAsync();

        AssertSaved(vm, "작업지시를 만들었습니다: WO-");
        Assert.False(vm.CreateCommand.CanExecute(null));
    }

    [Fact]
    public async Task 작업지시_상태_바꾸기()
    {
        await _api.CreateOrderAsync("FG-100", 100);
        var vm = await OpenAsync<WorkOrdersViewModel>();
        vm.Selected = vm.Orders.Single();
        _network.Broken = true;
        await vm.ReleaseCommand.ExecuteAsync();

        AssertSaved(vm, "확정: WO-");
        _network.Broken = false;
        Assert.Equal(WorkOrderState.Released, (await _api.GetOrdersAsync()).Single().State);
    }

    [Fact]
    public async Task Lot_만들기()
    {
        await StartedOrderAsync();
        var vm = await OpenAsync<LotsViewModel>();
        (vm.TargetOrder, vm.Qty) = (vm.OpenOrders.Single(), "50");
        _network.Broken = true;
        await vm.CreateCommand.ExecuteAsync();

        AssertSaved(vm, "Lot을 만들었습니다: L");
        Assert.False(vm.CreateCommand.CanExecute(null));
    }

    [Fact]
    public async Task POP은_저장의_답으로_화면을_바꾸므로_조회가_필요_없다()
    {
        var lot = await _api.CreateLotAsync((await StartedOrderAsync()).OrderNo, "A", 10);
        var vm = await OpenAsync<PopViewModel>();
        vm.Barcode = lot.LotId;
        await vm.ScanCommand.ExecuteAsync();
        _network.Broken = true;
        await vm.TrackInCommand.ExecuteAsync();

        Assert.False(vm.IsError, vm.Message);
        Assert.Equal($"SMT 실장 투입: {lot.LotId}", vm.Message);
        Assert.Equal(LotStatus.Running, vm.Info?.Lot.Status);
        Assert.False(vm.TrackInCommand.CanExecute(null));
    }

    [Fact]
    public async Task 거절된_저장은_그대로_오류로_보인다()
    {
        var vm = await OpenAsync<ItemsViewModel>();
        (vm.Code, vm.Name) = ("fg-100", "중복");
        _network.Broken = true;
        await vm.SaveCommand.ExecuteAsync();

        Assert.True(vm.IsError);
        Assert.Contains("이미 등록된", vm.Message);
        Assert.Equal("fg-100", vm.Code);
    }
}
