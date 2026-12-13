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

    [Fact]
    public async Task 작업자는_등록_버튼이_꺼진다()
    {
        await LoginAsync("worker");
        var items = _server.Client.GetRequiredService<ItemsViewModel>();
        items.Code = items.Name = "X";
        Assert.False(items.SaveCommand.CanExecute(null));
        await _main.LogoutCommand.ExecuteAsync();
        await LoginAsync("manager");
        Assert.True(items.SaveCommand.CanExecute(null));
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
