using Microsoft.Extensions.DependencyInjection;
using MiniMes.ApiClient;
using MiniMes.Core.Services;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Tests;

/// <summary>라인 > 설비 화면과, 설비를 고르는 목록 (EP22)</summary>
public sealed class FacilityTests : IDisposable
{
    private readonly TestServer _server = new();
    private MesApiClient Api => _server.Client.GetRequiredService<MesApiClient>();

    public void Dispose() => _server.Dispose();

    private async Task<T> OpenAsync<T>() where T : PageViewModel
    {
        var vm = _server.Client.GetRequiredService<T>();
        await vm.OpenAsync();
        return vm;
    }

    [Fact]
    public async Task 라인을_만들고_그_아래에_설비를_등록한다()
    {
        var vm = await OpenAsync<FacilitiesViewModel>();
        Assert.Equal(("A", 5), (vm.SelectedLine!.Code, vm.SelectedLine.Count));
        Assert.Equal(5, vm.Equipments.Count);

        (vm.LineCode, vm.LineName) = ("b", "2라인");
        await vm.AddLineCommand.ExecuteAsync();
        Assert.Equal(("B", "2라인", 0), (vm.SelectedLine!.Code, vm.SelectedLine.Name, vm.Equipments.Count));

        (vm.Code, vm.Name) = ("smt-02", "SMT 2호기");
        await vm.AddCommand.ExecuteAsync();
        Assert.Equal(("SMT-02", "B", false), (vm.Selected!.Code, vm.Selected.LineCode, vm.Selected.HasKey));
        Assert.Equal(1, vm.SelectedLine!.Count);

        (vm.Code, vm.Name) = ("SMT-01", "이미 A 에 있음");
        await vm.AddCommand.ExecuteAsync();
        Assert.Contains("이미 있는 설비", vm.Message);
        Assert.Equal("SMT-01", vm.Code);   // 거절되면 입력한 값을 지우지 않는다
    }

    [Fact]
    public async Task 설비를_옮기면_새_라인으로_따라가고_누가_먼저_옮겼으면_거절한다()
    {
        await Api.AddLineAsync("B", "2라인");
        await Api.AddLineAsync("C", "3라인");
        var vm = await OpenAsync<FacilitiesViewModel>();
        vm.Selected = vm.Equipments.Single(x => x.Code == "SMT-01");
        Assert.False(vm.ChangeCommand.CanExecute(null));   // 바꾼 것이 없다
        vm.EditLine = "B";
        await vm.ChangeCommand.ExecuteAsync();
        Assert.Equal("옮겼습니다: SMT-01 A → B 라인", vm.Message);
        Assert.Equal(("B", "SMT-01"), (vm.SelectedLine!.Code, vm.Selected!.Code));

        await _server.OtherTerminalAsync<FacilityService, EquipmentItem>(s => s.ChangeEquipmentAsync("SMT-01", "B", "SMT", "C"));
        vm.EditLine = "A";
        await vm.ChangeCommand.ExecuteAsync();
        Assert.Contains("먼저 C 라인으로", vm.Message);
        Assert.Empty(vm.Equipments);   // 최신 내용: B 라인에는 이제 없다
    }

    [Fact]
    public async Task 설비가_남아_있는_라인은_중지할_수_없고_모두_중지하면_된다()
    {
        var vm = await OpenAsync<FacilitiesViewModel>();
        await vm.ToggleLineCommand.ExecuteAsync();
        Assert.Contains("사용 중인 설비가 5대", vm.Message);

        foreach (var code in vm.Equipments.Select(x => x.Code).ToList())
        {
            vm.Selected = vm.Equipments.Single(x => x.Code == code);
            await vm.ToggleCommand.ExecuteAsync();
            Assert.Equal("다시 사용", vm.ToggleText);
        }
        await vm.ToggleLineCommand.ExecuteAsync();
        Assert.Equal(("A 라인 사용 중지", "다시 사용"), (vm.Message, vm.LineToggleText));
        Assert.Empty(vm.UsableLines);
        (vm.Code, vm.Name) = ("NEW-1", "새 설비");
        Assert.False(vm.AddCommand.CanExecute(null));   // 중지한 라인에는 등록할 수 없다
    }

    [Fact]
    public async Task POP과_공정_루트와_Lot_생성은_목록에서_고른다()
    {
        await Api.AddLineAsync("B", "2라인");
        await Api.SetEquipmentActiveAsync("EQ-9", false);
        var pop = await OpenAsync<PopViewModel>();
        Assert.Equal(["", "ASSY-01", "EQ-01", "INSP-01", "SMT-01"], pop.Equipments.Select(x => x.Code));
        Assert.Contains("A 라인", pop.Equipments[1].Label);
        pop.Equipment = "SMT-01";
        await pop.LoadAsync();
        Assert.Equal("SMT-01", pop.Equipment);   // 메뉴를 옮겨 다녀도 고른 값이 남는다

        var routes = await OpenAsync<RoutesViewModel>();
        (routes.RouteCode, routes.OpSeq, routes.OpCode, routes.OpName, routes.Equipment) = ("R-X", "10", "CUT", "절단", "EQ-01");
        await routes.SaveCommand.ExecuteAsync();
        Assert.Equal("EQ-01", routes.Steps.Single().EquipmentCode);

        var lots = await OpenAsync<LotsViewModel>();
        Assert.Equal(["A", "B"], lots.Lines.Select(x => x.Code));
        Assert.Equal("A", lots.LineCode);
        lots.LineCode = "B";
        await lots.LoadAsync();
        Assert.Equal("B", lots.LineCode);
    }

    [Fact]
    public async Task 작업자는_볼_수만_있다()
    {
        await _server.LoginAsync("worker");
        var vm = await OpenAsync<FacilitiesViewModel>();
        vm.Selected = vm.Equipments[0];
        (vm.LineCode, vm.LineName, vm.Code, vm.Name, vm.EditName, vm.EditLineName) = ("B", "B", "X-1", "X", "X", "X");
        Assert.All(new[] { vm.AddLineCommand, vm.RenameLineCommand, vm.ToggleLineCommand, vm.AddCommand, vm.ChangeCommand, vm.ToggleCommand },
            x => Assert.False(x.CanExecute(null)));
    }
}
