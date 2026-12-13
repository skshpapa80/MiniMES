using System.Net;
using System.Net.Http;
using Microsoft.Extensions.DependencyInjection;
using MiniMes.ApiClient;
using MiniMes.Core.Users;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Tests;

public class ConnectionTests
{
    private sealed class FakeServer : HttpMessageHandler
    {
        public Func<HttpResponseMessage> Reply { get; set; } = () => throw new HttpRequestException("refused");
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(Reply());
    }

    private static (ServiceProvider, FakeServer) Start()
    {
        var server = new FakeServer();
        var http = new HttpClient(server) { BaseAddress = new Uri("http://localhost") };
        var services = new ServiceCollection().AddMiniMesWpf(http).BuildServiceProvider();
        services.GetRequiredService<MesApiClient>().Session.SignIn("token", "관리자", UserRole.Manager);
        return (services, server);
    }

    [Fact]
    public async Task 서버가_꺼져_있으면_모든_화면이_안내한다()
    {
        var (services, _) = Start();
        foreach (var page in services.GetRequiredService<MainViewModel>().Pages.Where(x => x is not PopViewModel))
        {
            await page.OpenAsync();
            Assert.True(page.IsError, page.Title);
            Assert.Contains("서버에 연결할 수 없습니다", page.Message);
        }
    }

    [Fact]
    public async Task 저장에_실패하면_입력값이_남는다()
    {
        var (services, _) = Start();
        var vm = services.GetRequiredService<ItemsViewModel>();
        vm.Code = "FG-900";
        vm.Name = "테스트";
        await vm.SaveCommand.ExecuteAsync();
        Assert.True(vm.IsError);
        Assert.Equal("FG-900", vm.Code);
        Assert.True(vm.SaveCommand.CanExecute(null));   // 다시 시도할 수 있다
    }

    [Theory]
    [InlineData("<html>not json</html>", "text/html")]
    [InlineData("{ broken", "application/json")]
    public async Task 엉뚱한_서버가_응답해도_안내한다(string body, string type)
    {
        var (services, server) = Start();
        server.Reply = () => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(body, System.Text.Encoding.UTF8, type) };
        var vm = services.GetRequiredService<ItemsViewModel>();
        await vm.OpenAsync();
        Assert.True(vm.IsError);
        Assert.Contains("해석할 수 없습니다", vm.Message);
    }

    [Fact]
    public async Task 응답이_늦으면_저장_여부를_확인하라고_안내한다()
    {
        var (services, server) = Start();
        server.Reply = () => throw new TaskCanceledException();
        var vm = services.GetRequiredService<ItemsViewModel>();
        vm.Code = "A";
        vm.Name = "A";
        await vm.SaveCommand.ExecuteAsync();
        Assert.Contains("목록을 먼저 확인", vm.Message);
    }

    [Fact]
    public async Task 대시보드는_다시_연결되면_안내를_지운다()
    {
        var (services, server) = Start();
        var vm = services.GetRequiredService<DashboardViewModel>();
        await vm.OpenAsync();
        Assert.True(vm.IsError);

        using var real = new TestServer();
        var json = await real.CreateHttpClient().GetStringAsync($"api/dashboard?date={vm.Date:yyyy-MM-dd}");
        server.Reply = () => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        await vm.OpenAsync();
        Assert.False(vm.IsError);
        Assert.Equal("", vm.Message);
        Assert.NotNull(vm.Data);
    }
}
