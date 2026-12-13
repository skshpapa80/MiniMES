using MiniMes.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniMes.Core.Items;
using MiniMes.Infrastructure.Persistence;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Tests;

/// <summary>화면 없이 ViewModel 만 실행한다. DB 는 테스트마다 새 SQLite 메모리 DB.</summary>
public sealed class ViewModelTests : IDisposable
{
    private readonly TestServer _server;
    private ServiceProvider _services => _server.Client;

    public ViewModelTests()
    {
        _server = new TestServer();
    }

    public void Dispose() => _server.Dispose();

    private async Task<ItemsViewModel> OpenItemsAsync()
    {
        var vm = _services.GetRequiredService<ItemsViewModel>();
        await vm.LoadAsync();
        return vm;
    }

    private async Task<RoutesViewModel> OpenRoutesAsync()
    {
        var vm = _services.GetRequiredService<RoutesViewModel>();
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task 품목_화면을_열면_기준정보가_보인다()
    {
        var vm = await OpenItemsAsync();
        Assert.Equal(["FG-100", "RM-PCB", "SF-BRD"], vm.Items.Select(x => x.ItemCode));
        Assert.Equal(["", "R-FG100"], vm.RouteCodes);
    }

    [Fact]
    public async Task 검색어로_코드와_이름을_찾는다()
    {
        var vm = await OpenItemsAsync();
        vm.Search = "fg";
        Assert.Equal("FG-100", Assert.Single(vm.Items).ItemCode);
        vm.Search = "보드";
        Assert.Equal("SF-BRD", Assert.Single(vm.Items).ItemCode);
    }

    [Fact]
    public async Task 필수값이_없으면_저장_버튼이_꺼진다()
    {
        var vm = await OpenItemsAsync();
        Assert.False(vm.SaveCommand.CanExecute(null));
        vm.Code = "RM-CHIP";
        vm.Name = "센서 칩";
        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task 품목을_저장하면_목록에_나타나고_입력칸이_비워진다()
    {
        var vm = await OpenItemsAsync();
        vm.Search = "fg";
        vm.Code = " fg-200 ";
        vm.Name = "온도 모듈";
        vm.Type = ItemType.Finished;
        vm.RouteCode = "R-FG100";
        await vm.SaveCommand.ExecuteAsync();

        Assert.False(vm.IsError, vm.Message);
        Assert.Equal(4, vm.Items.Count);
        Assert.Equal("FG-200", vm.Selected?.ItemCode);
        Assert.Equal("R-FG100", vm.Selected?.RouteCode);
        Assert.Equal("", vm.Code);
    }

    [Fact]
    public async Task 중복_품목은_오류를_보여주고_입력값을_유지한다()
    {
        var vm = await OpenItemsAsync();
        vm.Code = "fg-100";
        vm.Name = "중복";
        await vm.SaveCommand.ExecuteAsync();

        Assert.True(vm.IsError);
        Assert.Contains("이미 등록된", vm.Message);
        Assert.Equal("fg-100", vm.Code);
        Assert.Equal(3, vm.Items.Count);

        // 오류 뒤에도 고쳐서 바로 저장할 수 있다
        vm.Code = "fg-300";
        await vm.SaveCommand.ExecuteAsync();
        Assert.False(vm.IsError, vm.Message);
        Assert.Equal(4, vm.Items.Count);
    }

    [Fact]
    public async Task 공정을_끼워_넣으면_순서대로_보인다()
    {
        var vm = await OpenRoutesAsync();
        vm.OpSeq = "15";
        vm.OpCode = "aoi";
        vm.OpName = "외관 검사";
        vm.IsInspection = true;
        await vm.SaveCommand.ExecuteAsync();

        Assert.False(vm.IsError, vm.Message);
        Assert.Equal([10, 15, 20, 30], vm.Steps.Select(x => x.OpSeq));
        Assert.Equal("AOI", vm.Steps[1].OpCode);
    }

    [Fact]
    public async Task 새_루트를_등록하면_품목_화면에서_고를_수_있다()
    {
        var routes = await OpenRoutesAsync();
        routes.RouteCode = "r-new";
        routes.OpSeq = "10";
        routes.OpCode = "CUT";
        routes.OpName = "절단";
        await routes.SaveCommand.ExecuteAsync();
        Assert.Equal("R-NEW", routes.SelectedRoute);

        var items = await OpenItemsAsync();
        Assert.Contains("R-NEW", items.RouteCodes);
    }

    [Fact]
    public async Task 루트를_고르면_공정_목록이_바로_바뀐다()
    {
        var vm = await OpenRoutesAsync();
        vm.RouteCode = "r-new";
        vm.OpSeq = "10";
        vm.OpCode = "CUT";
        vm.OpName = "절단";
        await vm.SaveCommand.ExecuteAsync();
        Assert.Equal(["CUT"], vm.Steps.Select(x => x.OpCode));

        vm.SelectedRoute = "R-FG100";
        await vm.StepsLoaded;
        Assert.Equal(["SMT", "ASSY", "INSP"], vm.Steps.Select(x => x.OpCode));
        Assert.Equal("R-FG100", vm.RouteCode);

        // 빠르게 여러 번 바꿔도 마지막에 고른 루트만 보인다
        vm.SelectedRoute = "R-NEW";
        vm.SelectedRoute = "R-FG100";
        vm.SelectedRoute = "R-NEW";
        await vm.StepsLoaded;
        Assert.Equal(["CUT"], vm.Steps.Select(x => x.OpCode));
    }

    [Theory]
    [InlineData("10", "이미 10번")]
    [InlineData("abc", "숫자로")]
    [InlineData("0", "1 이상")]
    public async Task 잘못된_공정_순서는_저장되지_않는다(string seq, string expected)
    {
        var vm = await OpenRoutesAsync();
        vm.OpSeq = seq;
        vm.OpCode = "X";
        vm.OpName = "X";
        await vm.SaveCommand.ExecuteAsync();

        Assert.True(vm.IsError);
        Assert.Contains(expected, vm.Message);
        Assert.Equal(3, vm.Steps.Count);
    }
}
