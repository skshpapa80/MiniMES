using Microsoft.EntityFrameworkCore;
using MiniMes.Api;
using MiniMes.Contracts;
using MiniMes.Core.Services;
using MiniMes.Infrastructure;
using MiniMes.Infrastructure.Persistence;
using MiniMes.Shared;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,   // 어디서 실행해도 설정 파일을 찾는다
});

builder.Services.AddMiniMesInfrastructure(GetConnectionString(builder.Configuration));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<MasterDataService>();
builder.Services.AddScoped<WorkOrderService>();
builder.Services.AddScoped<LotService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<BoardService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<MaterialService>();
builder.Services.AddScoped<QualityService>();
builder.Services.AddScoped<CalendarService>();
builder.Services.AddSingleton<ScopedRunner>();
builder.Services.AddMesAuth();
builder.Services.AddLiveBoard();
builder.Services.AddEquipment();

builder.Services.ConfigureHttpJsonOptions(o => MesJson.Configure(o.SerializerOptions));
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);   // 형식 오류도 같은 방식으로 안내
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<MesExceptionHandler>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<MesDbContext>().Database.Migrate();

if (Cli.IsCommand(args)) return await Cli.RunAsync(app.Services, args);

app.UseHttpsOutsideThisPc();
app.UseExceptionHandler();
app.UseMesAuth();
app.MapLogin();
app.MapMasterData();
app.MapWorkOrders();
app.MapLots();
app.MapDashboard();
app.MapAudit();
app.MapMaterials();
app.MapQuality();
app.MapCalendar();
app.MapLiveBoard();
app.MapEquipment();
app.Run();
return 0;

// 기본 위치는 1단계 앱과 같은 %LocalAppData%\MiniMes\minimes.db
static string GetConnectionString(IConfiguration config)
{
    if (config.GetConnectionString("Mes") is { } connection) return connection;
    var path = Path.GetFullPath(Environment.GetEnvironmentVariable("MINIMES_DB") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiniMes", "minimes.db"));
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    return $"Data Source={path}";
}
