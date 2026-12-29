using Microsoft.Extensions.DependencyInjection;
using MiniMes.ApiClient;
using MiniMes.Core.Services;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Tests;

public sealed class LoginTests : IDisposable
{
    private readonly TestServer _server = new();
    private readonly MainViewModel _main;
    private readonly LoginViewModel _login;

    public LoginTests()
    {
        _main = _server.Client.GetRequiredService<MainViewModel>();
        _login = _server.Client.GetRequiredService<LoginViewModel>();
        _server.Client.GetRequiredService<MesApiClient>().Session.SignOut();
    }

    public void Dispose() => _server.Dispose();

    private async Task LoginAsync(string id)
    {
        _login.UserId = id;
        await _login.LoginAsync(_server.Password);
    }

    [Fact]
    public async Task 로그인하면_메뉴가_열리고_로그아웃하면_닫힌다()
    {
        Assert.False(_main.IsLoggedIn);
        Assert.Same(_login, _main.CurrentPage);
        await LoginAsync(" MANAGER ");
        Assert.True(_main.IsLoggedIn);
        Assert.Equal("김관리 (관리자)", _main.UserText);
        Assert.IsType<ItemsViewModel>(_main.CurrentPage);

        await _main.LogoutCommand.ExecuteAsync();
        Assert.Same(_login, _main.CurrentPage);
        Assert.Equal("", _login.Message);
    }

    [Fact]
    public async Task 비밀번호가_틀리면_안내하고_들어가지_못한다()
    {
        _login.UserId = "manager";
        await _login.LoginAsync("wrong-password");
        Assert.True(_login.IsError);
        Assert.Contains("올바르지 않습니다", _login.Message);
        Assert.False(_main.IsLoggedIn);
    }

    private T Page<T>() where T : PageViewModel => _main.Pages.OfType<T>().Single();

    [Fact]
    public async Task 작업자는_등록_버튼이_꺼진다()
    {
        await LoginAsync("worker");
        Page<ItemsViewModel>().Code = Page<ItemsViewModel>().Name = "X";
        Assert.False(Page<ItemsViewModel>().SaveCommand.CanExecute(null));
        await _main.LogoutCommand.ExecuteAsync();
        await LoginAsync("manager");
        Page<ItemsViewModel>().Code = Page<ItemsViewModel>().Name = "X";
        Assert.True(Page<ItemsViewModel>().SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task 다음_사람은_앞사람이_치던_값과_메시지를_보지_않는다()
    {
        await LoginAsync("manager");
        var items = Page<ItemsViewModel>();
        (items.Code, items.Name, items.Search) = ("fg-100", "중복", "fg");
        await items.SaveCommand.ExecuteAsync();
        Assert.True(items.IsError);
        Page<PopViewModel>().Equipment = "SMT-01";
        Page<WorkOrdersViewModel>().GoalQty = "100";

        await _main.LogoutCommand.ExecuteAsync();
        await LoginAsync("worker");

        items = Page<ItemsViewModel>();
        Assert.Same(items, _main.CurrentPage);
        Assert.Equal(("", "", "", ""), (items.Code, items.Name, items.Search, items.Message));
        Assert.Equal("", Page<PopViewModel>().Equipment);
        Assert.Equal("", Page<WorkOrdersViewModel>().GoalQty);
    }

    [Fact]
    public async Task 같은_사람이_메뉴를_옮겨_다니면_치던_값이_남는다()
    {
        await LoginAsync("manager");
        Page<ItemsViewModel>().Code = "FG-2";
        _main.CurrentPage = Page<RoutesViewModel>();
        _main.CurrentPage = _main.Pages[0];
        Assert.Equal("FG-2", ((ItemsViewModel)_main.CurrentPage).Code);
    }

    [Fact]
    public async Task 계정이_차단되면_로그인_화면으로_돌아간다()
    {
        await LoginAsync("manager");
        await _server.OtherTerminalAsync<UserService, int>(async s => { await s.DisableAsync("manager"); return 0; });
        await _main.CurrentPage.OpenAsync();
        Assert.Same(_login, _main.CurrentPage);
        Assert.Contains("다시 로그인", _login.Message);
        await LoginAsync("manager");
        Assert.False(_main.IsLoggedIn);
    }
}
