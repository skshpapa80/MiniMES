using MiniMes.Api;
using MiniMes.Contracts;
using MiniMes.Core.Services;
using MiniMes.Shared;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,   // 어디서 실행해도 설정 파일을 찾는다
});

var isCommand = Cli.IsCommand(args);
if (!isCommand) builder.AddServiceHost("MiniMesApi");
builder.AddDatabase();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<MasterDataService>();
builder.Services.AddScoped<FacilityService>();
builder.Services.AddScoped<WorkOrderService>();
builder.Services.AddScoped<LotService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<BoardService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<MaterialService>();
builder.Services.AddScoped<LabelService>();
builder.Services.AddScoped<QualityService>();
builder.Services.AddScoped<CalendarService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddSingleton<ScopedRunner>();
builder.Services.AddMesAuth();
builder.Services.AddLiveBoard();
builder.Services.AddEquipment();
builder.Services.AddHostedService<ReportWriter>();

builder.Services.ConfigureHttpJsonOptions(o => MesJson.Configure(o.SerializerOptions));
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);   // 형식 오류도 같은 방식으로 안내
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<MesExceptionHandler>();

var app = builder.Build();

if (isCommand) return await Cli.RunAsync(app.Services, args);

app.UseHttpsOutsideThisPc();
app.UseExceptionHandler();
app.UseMesAuth();
app.MapLogin();
app.MapMasterData();
app.MapFacilities();
app.MapWorkOrders();
app.MapLots();
app.MapDashboard();
app.MapAudit();
app.MapMaterials();
app.MapLabels();
app.MapQuality();
app.MapReports();
app.MapCalendar();
app.MapLiveBoard();
app.MapEquipment();
app.MapHealth();
app.Run();
return 0;
