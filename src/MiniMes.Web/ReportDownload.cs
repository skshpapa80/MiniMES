using MiniMes.ApiClient;

namespace MiniMes.Web;

public static class ReportDownload
{
    /// <summary>브라우저가 바로 여는 다운로드 주소. 토큰은 주소가 아니라 쿠키에서 꺼낸다. (EP18)</summary>
    public static void MapReportDownload(this IEndpointRouteBuilder app) =>
        app.MapGet("/report/excel", async (DateOnly date, HttpContext http, MesApiClient api) =>
        {
            api.Session.Restore(http.User);
            try
            {
                return Results.File(await api.GetDailyReportExcelAsync(date),
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"일일생산보고서_{date:yyyy-MM-dd}.xlsx");
            }
            catch (ApiException) when (!api.Session.IsLoggedIn)
            {
                return Results.LocalRedirect("/login?expired=true");
            }
            catch (ApiException ex)
            {
                return Results.Text(ex.Message, statusCode: StatusCodes.Status400BadRequest);
            }
        }).RequireAuthorization();
}
