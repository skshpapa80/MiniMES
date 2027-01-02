using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MiniMes.Contracts;
using MiniMes.Core.Audit;
using MiniMes.Core.Calendar;
using MiniMes.Core.Equipments;
using MiniMes.Core.Materials;
using MiniMes.Core.Quality;
using MiniMes.Core.Items;
using MiniMes.Core.Labels;
using MiniMes.Core.Routes;
using MiniMes.Core.Services;

namespace MiniMes.ApiClient;

/// <summary>서버가 거절했거나 서버와 통신할 수 없다. Message 는 화면에 그대로 보여 준다.</summary>
public sealed class ApiException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Mini-MES Web API 호출. WPF 와 Blazor 가 함께 사용한다.</summary>
public class MesApiClient(HttpClient http, ApiSession? session = null)
{
    private const string LoginUrl = "api/login";

    public ApiSession Session { get; } = session ?? new ApiSession();

    // 로그인
    public async Task<LoginResponse> LoginAsync(string userId, string password)
    {
        var login = await PostAsync<LoginResponse>(LoginUrl, new LoginRequest(userId, password));
        Session.SignIn(login);
        return login;
    }

    // 기준정보
    public Task<IReadOnlyList<Item>> GetItemsAsync() => GetAsync<IReadOnlyList<Item>>("api/items");
    public Task<IReadOnlyList<Item>> GetProducibleItemsAsync() => GetAsync<IReadOnlyList<Item>>("api/items/producible");
    public Task<Item> RegisterItemAsync(string code, string name, ItemType type, string? spec, string unit, string? routeCode) =>
        PostAsync<Item>("api/items", new RegisterItemRequest(code, name, type, spec, unit, routeCode));
    public Task<IReadOnlyList<string>> GetRouteCodesAsync() => GetAsync<IReadOnlyList<string>>("api/routes");
    public Task<IReadOnlyList<RouteStep>> GetStepsAsync(string routeCode) =>
        GetAsync<IReadOnlyList<RouteStep>>($"api/routes/steps?routeCode={Uri.EscapeDataString(routeCode)}");
    public Task<RouteStep> RegisterStepAsync(
        string routeCode, int opSeq, string opCode, string opName, string? equipment, bool isInspection, double stdSeconds) =>
        PostAsync<RouteStep>("api/routes/steps",
            new RegisterStepRequest(routeCode, opSeq, opCode, opName, equipment, isInspection, stdSeconds));

    // 작업지시
    public Task<IReadOnlyList<WorkOrderDto>> GetOrdersAsync() => GetAsync<IReadOnlyList<WorkOrderDto>>("api/orders");
    public Task<IReadOnlyList<WorkOrderDto>> GetOpenOrdersAsync() => GetAsync<IReadOnlyList<WorkOrderDto>>("api/orders/open");
    public Task<WorkOrderDto> CreateOrderAsync(string itemCode, int goalQty) =>
        PostAsync<WorkOrderDto>("api/orders", new CreateOrderRequest(itemCode, goalQty));
    public Task<WorkOrderDto> ReleaseAsync(WorkOrderDto seen) => ChangeAsync(seen, "release");
    public Task<WorkOrderDto> StartAsync(WorkOrderDto seen) => ChangeAsync(seen, "start");
    public Task<WorkOrderDto> CompleteAsync(WorkOrderDto seen) => ChangeAsync(seen, "complete");
    public Task<WorkOrderDto> CloseAsync(WorkOrderDto seen) => ChangeAsync(seen, "close");
    public Task<WorkOrderDto> ReportAsync(WorkOrderDto seen, int good, int defect) =>
        PostAsync<WorkOrderDto>($"api/orders/{Uri.EscapeDataString(seen.OrderNo)}/report",
            new ReportRequest(seen.State, good, defect));

    // Lot
    public Task<IReadOnlyList<LotDto>> GetLotsAsync() => GetAsync<IReadOnlyList<LotDto>>("api/lots");
    public Task<LotDto> CreateLotAsync(string orderNo, string lineCode, int qty) =>
        PostAsync<LotDto>("api/lots", new CreateLotRequest(orderNo, lineCode, qty));
    public Task<LotInfoDto> ScanAsync(string barcode) =>
        GetAsync<LotInfoDto>($"api/lots/scan?barcode={Uri.EscapeDataString(barcode)}");
    public Task<LotInfoDto> TrackInAsync(string lotId, string? equipment, IReadOnlyList<string>? materials = null) =>
        PostAsync<LotInfoDto>($"api/lots/{Uri.EscapeDataString(lotId)}/track-in", new TrackInRequest(equipment, materials));
    /// <summary>공정 완료. 불량이 없으면 defects 를 비워 둔다.</summary>
    public Task<LotInfoDto> TrackOutAsync(string lotId, params DefectCount[] defects) =>
        PostAsync<LotInfoDto>($"api/lots/{Uri.EscapeDataString(lotId)}/track-out", new TrackOutRequest(defects));

    // 불량 코드 · 품질 분석 (EP13)
    public Task<IReadOnlyList<DefectCode>> GetDefectCodesAsync() => GetAsync<IReadOnlyList<DefectCode>>("api/defect-codes");

    public Task<DefectCode> RegisterDefectCodeAsync(string code, string name) =>
        PostAsync<DefectCode>("api/defect-codes", new RegisterDefectCodeRequest(code, name));

    public Task<DefectCode> SetDefectCodeActiveAsync(string code, bool active) =>
        PostAsync<DefectCode>($"api/defect-codes/{Uri.EscapeDataString(code)}/active", new SetActiveRequest(active));

    /// <summary>from ~ to (to 날짜 포함) 사이에 완료한 공정의 불량 분석</summary>
    public Task<QualityReport> GetQualityAsync(DateTime from, DateTime to) =>
        GetAsync<QualityReport>($"api/quality?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");

    // 일일 생산 보고서 (EP18)
    public Task<DailyReport> GetDailyReportAsync(DateOnly date) =>
        GetAsync<DailyReport>($"api/reports/daily?date={date:yyyy-MM-dd}");
    public Task<byte[]> GetDailyReportExcelAsync(DateOnly date) =>
        SendAsync<byte[]>(HttpMethod.Get, $"api/reports/daily/excel?date={date:yyyy-MM-dd}", null, c => c.ReadAsByteArrayAsync()!);

    // 근무 달력 (EP14)
    public Task<CalendarData> GetCalendarAsync(DateOnly from, DateOnly to) =>
        GetAsync<CalendarData>($"api/calendar?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");
    public Task<WorkPattern> SetPatternAsync(DayOfWeek day, bool isWorking, TimeOnly start, TimeOnly end) =>
        PostAsync<WorkPattern>("api/calendar/patterns", new SetPatternRequest(day, isWorking, start, end));
    public Task<WorkBreak> AddBreakAsync(string name, TimeOnly start, TimeOnly end) =>
        PostAsync<WorkBreak>("api/calendar/breaks", new AddBreakRequest(name, start, end));
    public Task<WorkBreak> RemoveBreakAsync(int id) => DeleteAsync<WorkBreak>($"api/calendar/breaks/{id}");
    public Task<SpecialDay> SetSpecialDayAsync(DateOnly date, string name, TimeOnly? start = null, TimeOnly? end = null) =>
        PostAsync<SpecialDay>("api/calendar/days", new SetSpecialDayRequest(date, name, start, end));
    public Task<SpecialDay> RemoveSpecialDayAsync(DateOnly date) => DeleteAsync<SpecialDay>($"api/calendar/days/{date:yyyy-MM-dd}");
    public Task<PlannedStop> AddStopAsync(DateTime from, DateTime to, string? equipment, string reason) =>
        PostAsync<PlannedStop>("api/calendar/stops", new AddStopRequest(from, to, equipment, reason));
    public Task<PlannedStop> RemoveStopAsync(int id) => DeleteAsync<PlannedStop>($"api/calendar/stops/{id}");

    // 대시보드
    public Task<DashboardData> GetDashboardAsync(DateTime date) =>
        GetAsync<DashboardData>($"api/dashboard?date={date:yyyy-MM-dd}");

    // BOM · 원자재 (EP12)
    public Task<IReadOnlyList<BomLine>> GetBomAsync(string itemCode) =>
        GetAsync<IReadOnlyList<BomLine>>($"api/items/{Uri.EscapeDataString(itemCode)}/bom");

    public Task<BomLine> RegisterBomLineAsync(string itemCode, int opSeq, string childCode, int qtyPer) =>
        PostAsync<BomLine>($"api/items/{Uri.EscapeDataString(itemCode)}/bom", new RegisterBomRequest(opSeq, childCode, qtyPer));

    public Task<BomLine> ChangeBomLineAsync(BomLine seen, int qtyPer) =>
        PostAsync<BomLine>($"api/items/{Uri.EscapeDataString(seen.ParentCode)}/bom/change",
            new ChangeBomRequest(seen.OpSeq, seen.ChildCode, seen.QtyPer, qtyPer));

    public Task<BomLine> RemoveBomLineAsync(BomLine seen) =>
        DeleteAsync<BomLine>($"api/items/{Uri.EscapeDataString(seen.ParentCode)}/bom"
            + $"?opSeq={seen.OpSeq}&child={Uri.EscapeDataString(seen.ChildCode)}&seen={seen.QtyPer}");

    /// <summary>제품 qty 개를 만들 때 필요한 원자재와 부족한 수량 (EP19)</summary>
    public Task<IReadOnlyList<MaterialForecast>> ForecastAsync(string itemCode, int qty) =>
        GetAsync<IReadOnlyList<MaterialForecast>>($"api/items/{Uri.EscapeDataString(itemCode)}/forecast?qty={qty}");

    public Task<IReadOnlyList<MaterialLotDto>> GetMaterialLotsAsync(string? itemCode = null) =>
        GetAsync<IReadOnlyList<MaterialLotDto>>("api/materials"
            + (string.IsNullOrWhiteSpace(itemCode) ? "" : $"?item={Uri.EscapeDataString(itemCode.Trim())}"));

    public Task<MaterialLotDto> ReceiveMaterialAsync(string itemCode, int qty, string? supplierLot, DateOnly? receivedOn = null) =>
        PostAsync<MaterialLotDto>("api/materials", new ReceiveMaterialRequest(itemCode, qty, supplierLot, receivedOn));

    public Task<MaterialTraceDto> TraceMaterialAsync(string materialLotId) =>
        GetAsync<MaterialTraceDto>($"api/materials/{Uri.EscapeDataString(materialLotId.Trim())}/trace");

    // 라벨 (EP20)
    public Task<IReadOnlyList<Label>> GetLabelsAsync(params IEnumerable<string> codes) =>
        GetAsync<IReadOnlyList<Label>>("api/labels?" + string.Join("&", codes.Select(x => "code=" + Uri.EscapeDataString(x))));

    /// <summary>발행을 기록하고 인쇄할 내용을 받는다.</summary>
    public Task<IReadOnlyList<Label>> IssueLabelsAsync(IReadOnlyList<string> codes, string? reason = null) =>
        PostAsync<IReadOnlyList<Label>>("api/labels", new IssueLabelsRequest(codes, reason));

    // 현황판 (EP15)
    public Task<BoardData> GetBoardAsync() => GetAsync<BoardData>("api/board");

    // 설비 (EP16)
    public Task<EquipmentOverview> GetEquipmentAsync() => GetAsync<EquipmentOverview>("api/equipment");

    // 라인 · 설비 등록 (EP22)
    public Task<FacilityData> GetFacilitiesAsync() => GetAsync<FacilityData>("api/facilities");
    public Task<Line> AddLineAsync(string code, string name) => PostAsync<Line>("api/lines", new AddLineRequest(code, name));
    public Task<Line> RenameLineAsync(string code, string name) =>
        PostAsync<Line>($"api/lines/{Uri.EscapeDataString(code)}/name", new RenameRequest(name));
    public Task<Line> SetLineActiveAsync(string code, bool active) =>
        PostAsync<Line>($"api/lines/{Uri.EscapeDataString(code)}/active", new SetActiveRequest(active));
    public Task<EquipmentItem> AddEquipmentAsync(string code, string name, string lineCode) =>
        PostAsync<EquipmentItem>("api/equipment", new AddEquipmentRequest(code, name, lineCode));
    public Task<EquipmentItem> ChangeEquipmentAsync(EquipmentItem seen, string name, string lineCode) =>
        PostAsync<EquipmentItem>($"api/equipment/{Uri.EscapeDataString(seen.Code)}/change", new ChangeEquipmentRequest(seen.LineCode, name, lineCode));
    public Task<EquipmentItem> SetEquipmentActiveAsync(string code, bool active) =>
        PostAsync<EquipmentItem>($"api/equipment/{Uri.EscapeDataString(code)}/active", new SetActiveRequest(active));

    // 감사 로그 (관리자)
    public Task<IReadOnlyList<AuditLog>> GetAuditAsync(DateTime date, string? userId = null) =>
        GetAsync<IReadOnlyList<AuditLog>>($"api/audit?date={date:yyyy-MM-dd}"
            + (string.IsNullOrWhiteSpace(userId) ? "" : $"&user={Uri.EscapeDataString(userId.Trim())}"));

    private Task<WorkOrderDto> ChangeAsync(WorkOrderDto seen, string action) =>
        PostAsync<WorkOrderDto>($"api/orders/{Uri.EscapeDataString(seen.OrderNo)}/{action}",
            new ChangeOrderRequest(seen.State));

    private Task<T> GetAsync<T>(string url) => SendAsync<T>(HttpMethod.Get, url, null);

    private Task<T> PostAsync<T>(string url, object body) => SendAsync<T>(HttpMethod.Post, url, body);

    private Task<T> DeleteAsync<T>(string url) => SendAsync<T>(HttpMethod.Delete, url, null);

    private async Task<T> SendAsync<T>(HttpMethod method, string url, object? body,
        Func<HttpContent, Task<T?>>? read = null)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            if (body != null) request.Content = JsonContent.Create(body, body.GetType(), options: MesJson.Options);
            if (Session.Token is { } token) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var response = await http.SendAsync(request);
            if (response.IsSuccessStatusCode)
                return await (read?.Invoke(response.Content) ?? response.Content.ReadFromJsonAsync<T>(MesJson.Options))
                       ?? throw new ApiException("서버 응답이 비어 있습니다.");

            var detail = await ReadDetailAsync(response);
            if (response.StatusCode == HttpStatusCode.Unauthorized && url != LoginUrl) Session.SignOut();
            throw new ApiException(detail ?? response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "로그인이 필요합니다. 다시 로그인하세요.",
                HttpStatusCode.Forbidden => "이 작업을 할 권한이 없습니다.",
                _ => $"서버 오류 ({(int)response.StatusCode})",
            });
        }
        catch (HttpRequestException ex)
        {
            throw new ApiException("서버에 연결할 수 없습니다. 서버가 켜져 있는지 확인하세요.", ex);
        }
        catch (TaskCanceledException ex)
        {
            throw new ApiException("서버 응답이 없습니다. 저장되었을 수 있으니 목록을 먼저 확인하세요.", ex);
        }
        catch (JsonException ex)
        {
            throw new ApiException("서버 응답을 해석할 수 없습니다.", ex);
        }
    }

    private record Problem(string? Detail = null);

    private static async Task<string?> ReadDetailAsync(HttpResponseMessage response)
    {
        if (response.Content.Headers.ContentType?.MediaType?.EndsWith("json") != true) return null;
        return (await response.Content.ReadFromJsonAsync<Problem>(MesJson.Options))?.Detail;
    }
}
