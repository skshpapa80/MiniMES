using Microsoft.AspNetCore.Authentication;
using MiniMes.ApiClient;
using MiniMes.Shared;
using MiniMes.Web;
using MiniMes.Web.Components;

// 배포 폴더에는 wwwroot 가 함께 있다. 어디서 실행해도 그 폴더를 기준으로 삼는다.
var published = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot"));
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = published ? AppContext.BaseDirectory : null,
});
builder.WebHost.UseStaticWebAssets();
builder.AddServiceHost("MiniMesWeb");

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddWebLogin();
var api = new Uri(builder.Configuration["ApiUrl"] ?? "http://localhost:5080");
builder.Services.AddSingleton(new LiveOptions(api));
builder.Services.AddTransient<LiveUpdates>();   // 화면마다 하나
builder.Services.AddHttpClient<MesApiClient>(http =>
{
    http.BaseAddress = api;
    http.Timeout = TimeSpan.FromSeconds(15);
});

var app = builder.Build();

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsOutsideThisPc();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
// 쿠키가 SameSite=Strict 라서 다른 사이트가 대신 로그아웃시킬 수 없다
app.MapPost("/logout", async (HttpContext http) =>
{
    await http.SignOutAsync();
    return Results.LocalRedirect("/login");
});
app.MapReportDownload();
app.Run();
