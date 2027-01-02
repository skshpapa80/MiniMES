using System.Net.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Connections;
using MiniMes.Api;
using MiniMes.ApiClient;
using MiniMes.Core.Services;
using MiniMes.Core.Users;
using MiniMes.Wpf.Labels;

namespace MiniMes.Wpf.Tests;

/// <summary>실제 API 서버를 메모리에서 띄우고, 화면(ViewModel)을 HTTP 로 연결한다.</summary>
public sealed class TestServer : IDisposable
{
    private readonly SqliteConnection _keepAlive;
    private readonly WebApplicationFactory<Program> _factory;

    public TestServer(TimeProvider? clock = null, Action<IServiceCollection>? server = null, DelegatingHandler? network = null)
    {
        var connection = $"Data Source=api-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        _keepAlive = new SqliteConnection(connection);
        _keepAlive.Open();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Mes", connection);
            b.ConfigureTestServices(s =>
            {
                if (clock != null) s.AddSingleton(clock);
                s.AddDataProtection().UseEphemeralDataProtectionProvider();
                server?.Invoke(s);
            });
        });

        var client = new ServiceCollection().AddMiniMesWpf(network == null ? _factory.CreateClient() : _factory.CreateDefaultClient(network));
        if (clock != null) client.AddSingleton(clock);
        client.AddSingleton<ILabelPrinter>(Printer);
        client.AddSingleton(new LiveOptions(_factory.Server.BaseAddress, o =>
        {
            o.Transports = HttpTransportType.LongPolling;   // 메모리 서버에는 진짜 소켓이 없다
            o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
        }) { RetryDelay = TimeSpan.FromMilliseconds(100) });
        Client = client.BuildServiceProvider(validateScopes: true);

        // 화면 테스트는 관리자로 로그인한 상태에서 시작한다
        var password = Guid.NewGuid().ToString();
        OtherTerminalAsync<UserService, User>(s => s.AddAsync("manager", "김관리", UserRole.Manager, password)).GetAwaiter().GetResult();
        OtherTerminalAsync<UserService, User>(s => s.AddAsync("worker", "이작업", UserRole.Operator, password)).GetAwaiter().GetResult();
        Password = password;
        Client.GetRequiredService<MesApiClient>().LoginAsync("manager", password).GetAwaiter().GetResult();

        // 라인 A 는 처음부터 있다. 테스트에서 쓰는 설비를 등록해 둔다 (EP22)
        foreach (var code in new[] { "EQ-01", "EQ-9", "SMT-01", "ASSY-01", "INSP-01" })
            OtherTerminalAsync<FacilityService, EquipmentItem>(s => s.AddEquipmentAsync(code, code + " 호기", "A")).GetAwaiter().GetResult();
    }

    /// <summary>화면 쪽 서비스 (ViewModel)</summary>
    public ServiceProvider Client { get; }

    public string Password { get; }

    public FakeLabelPrinter Printer { get; } = new();

    public Task LoginAsync(string userId = "manager") => Client.GetRequiredService<MesApiClient>().LoginAsync(userId, Password);

    public HttpClient CreateHttpClient()
    {
        var http = _factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", Client.GetRequiredService<MesApiClient>().Session.Token);
        return http;
    }

    /// <summary>서버 쪽 서비스</summary>
    public IServiceProvider Server => _factory.Services;

    /// <summary>다른 단말이 같은 서버를 사용하는 상황.</summary>
    public Task<T> OtherTerminalAsync<TService, T>(Func<TService, Task<T>> work) where TService : notnull =>
        Server.GetRequiredService<ScopedRunner>().RunAsync(work);

    public void Dispose()
    {
        Client.Dispose();
        _factory.Dispose();
        _keepAlive.Dispose();
    }
}
