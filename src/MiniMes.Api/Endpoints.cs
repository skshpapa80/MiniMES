using MiniMes.Contracts;
using MiniMes.Core.Labels;
using MiniMes.Core.Lots;
using MiniMes.Core.Materials;
using MiniMes.Core.Quality;
using MiniMes.Core.Services;
using MiniMes.Core.WorkOrders;
using MiniMes.Infrastructure.Persistence;

namespace MiniMes.Api;

// 엔드포인트는 요청을 Core 서비스에 전달하고 결과를 DTO 로 바꾸기만 한다. 규칙은 모두 Core 에 있다.
public static class Endpoints
{
    /// <summary>감시 프로그램과 설치 스크립트가 확인하는 주소. 로그인 없이 부르므로 상태만 알려 준다. (EP17)</summary>
    public static void MapHealth(this IEndpointRouteBuilder app) =>
        app.MapGet("/health", async (MesDbContext db, CancellationToken ct) =>
            await Database.IsUpAsync(db, ct) ? Results.Text("ok") : Results.StatusCode(503)).AllowAnonymous();

    public static void MapMasterData(this IEndpointRouteBuilder app)
    {
        var items = app.MapGroup("/api/items");
        items.MapGet("/", (MasterDataService s) => s.GetItemsAsync());
        items.MapGet("/producible", (WorkOrderService s) => s.GetProducibleItemsAsync());
        items.MapPost("/", (RegisterItemRequest r, MasterDataService s) =>
            s.RegisterItemAsync(r.Code, r.Name, r.Type, r.Spec, r.Unit, r.RouteCode)).RequireAuthorization(Auth.ManagerOnly);

        var routes = app.MapGroup("/api/routes");
        routes.MapGet("/", (MasterDataService s) => s.GetRouteCodesAsync());
        routes.MapGet("/steps", (string routeCode, MasterDataService s) => s.GetStepsAsync(routeCode));
        routes.MapPost("/steps", (RegisterStepRequest r, MasterDataService s) =>
            s.RegisterStepAsync(r.RouteCode, r.OpSeq, r.OpCode, r.OpName, r.Equipment, r.IsInspection, r.StdSeconds)).RequireAuthorization(Auth.ManagerOnly);
    }

    /// <summary>라인과 설비 등록 (EP22). 목록은 작업자도 본다. POP 에서 설비를 골라야 한다.</summary>
    public static void MapFacilities(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/facilities", (FacilityService s) => s.GetAsync());

        var lines = app.MapGroup("/api/lines").RequireAuthorization(Auth.ManagerOnly);
        lines.MapPost("/", (AddLineRequest r, FacilityService s) => s.AddLineAsync(r.Code, r.Name));
        lines.MapPost("/{code}/name", (string code, RenameRequest r, FacilityService s) => s.RenameLineAsync(code, r.Name));
        lines.MapPost("/{code}/active", (string code, SetActiveRequest r, FacilityService s) => s.SetLineActiveAsync(code, r.Active));

        // 키를 받는 주소는 없다. MES 에 직접 연결할 설비의 키는 서버 PC 의 관리 명령으로만 정한다.
        var equipment = app.MapGroup("/api/equipment").RequireAuthorization(Auth.ManagerOnly);
        equipment.MapPost("/", (AddEquipmentRequest r, FacilityService s) => s.AddEquipmentAsync(r.Code, r.Name, r.LineCode));
        equipment.MapPost("/{code}/change", (string code, ChangeEquipmentRequest r, FacilityService s) =>
            s.ChangeEquipmentAsync(code, r.SeenLine, r.Name, r.LineCode));
        equipment.MapPost("/{code}/active", (string code, SetActiveRequest r, FacilityService s) => s.SetEquipmentActiveAsync(code, r.Active));
    }

    public static void MapWorkOrders(this IEndpointRouteBuilder app)
    {
        var orders = app.MapGroup("/api/orders");
        orders.MapGet("/", async (WorkOrderService s) => (await s.GetOrdersAsync()).Select(x => x.ToDto()));
        orders.MapGet("/open", async (LotService s) => (await s.GetOpenOrdersAsync()).Select(x => x.ToDto()));
        orders.MapPost("/", async (CreateOrderRequest r, ScopedRunner run) =>
            (await run.RunWithRetryAsync<WorkOrderService, WorkOrder>(s => s.CreateAsync(r.ItemCode, r.GoalQty))).ToDto()).RequireAuthorization(Auth.ManagerOnly);

        orders.MapPost("/{orderNo}/release", async (string orderNo, ChangeOrderRequest r, WorkOrderService s) =>
            (await s.ReleaseAsync(new(orderNo, r.SeenState))).ToDto()).RequireAuthorization(Auth.ManagerOnly);
        orders.MapPost("/{orderNo}/start", async (string orderNo, ChangeOrderRequest r, WorkOrderService s) =>
            (await s.StartAsync(new(orderNo, r.SeenState))).ToDto()).RequireAuthorization(Auth.ManagerOnly);
        orders.MapPost("/{orderNo}/complete", async (string orderNo, ChangeOrderRequest r, WorkOrderService s) =>
            (await s.CompleteAsync(new(orderNo, r.SeenState))).ToDto()).RequireAuthorization(Auth.ManagerOnly);
        orders.MapPost("/{orderNo}/close", async (string orderNo, ChangeOrderRequest r, WorkOrderService s) =>
            (await s.CloseAsync(new(orderNo, r.SeenState))).ToDto()).RequireAuthorization(Auth.ManagerOnly);
        orders.MapPost("/{orderNo}/report", async (string orderNo, ReportRequest r, WorkOrderService s) =>
            (await s.ReportAsync(new(orderNo, r.SeenState), r.Good, r.Defect)).ToDto()).RequireAuthorization(Auth.ManagerOnly);
    }

    public static void MapLots(this IEndpointRouteBuilder app)
    {
        var lots = app.MapGroup("/api/lots");
        lots.MapGet("/", async (LotService s) => (await s.GetLotsAsync()).Select(x => x.ToDto()));
        lots.MapGet("/scan", async (string barcode, LotService s) => (await s.ScanAsync(barcode)).ToDto());
        lots.MapPost("/", async (CreateLotRequest r, ScopedRunner run) =>
            (await run.RunWithRetryAsync<LotService, Lot>(s => s.CreateAsync(r.OrderNo, r.LineCode, r.Qty))).ToDto()).RequireAuthorization(Auth.ManagerOnly);
        lots.MapPost("/{lotId}/track-in", async (string lotId, TrackInRequest r, ScopedRunner run) =>
            (await run.RunWithRetryAsync<LotService, LotInfo>(s => s.TrackInAsync(lotId, r.Equipment, r.Materials))).ToDto());
        lots.MapPost("/{lotId}/track-out", async (string lotId, TrackOutRequest r, ScopedRunner run) =>
            (await run.RunWithRetryAsync<LotService, LotInfo>(s => s.TrackOutAsync(lotId, r.Defects))).ToDto());
    }

    public static void MapMaterials(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/items/{code}/bom", (string code, MaterialService s) => s.GetBomAsync(code));
        app.MapPost("/api/items/{code}/bom", (string code, RegisterBomRequest r, MaterialService s) =>
            s.RegisterBomLineAsync(code, r.OpSeq, r.ChildCode, r.QtyPer)).RequireAuthorization(Auth.ManagerOnly);
        app.MapPost("/api/items/{code}/bom/change", (string code, ChangeBomRequest r, MaterialService s) =>
            s.ChangeBomLineAsync(code, r.OpSeq, r.ChildCode, r.SeenQtyPer, r.QtyPer)).RequireAuthorization(Auth.ManagerOnly);
        app.MapDelete("/api/items/{code}/bom", (string code, int opSeq, string child, int seen, MaterialService s) =>
            s.RemoveBomLineAsync(code, opSeq, child, seen)).RequireAuthorization(Auth.ManagerOnly);
        app.MapGet("/api/items/{code}/forecast", (string code, int qty, MaterialService s) => s.ForecastAsync(code, qty));

        var materials = app.MapGroup("/api/materials");
        materials.MapGet("/", async (string? item, MaterialService s) =>
            (await s.GetMaterialLotsAsync(item)).Select(x => x.ToDto()));
        materials.MapPost("/", async (ReceiveMaterialRequest r, ScopedRunner run) =>
            (await run.RunWithRetryAsync<MaterialService, MaterialLot>(s => s.ReceiveAsync(r.ItemCode, r.Qty, r.SupplierLot, r.ReceivedOn))).ToDto())
            .RequireAuthorization(Auth.ManagerOnly);
        materials.MapGet("/{id}/trace", async (string id, MaterialService s) =>
        {
            var (lot, usages) = await s.TraceAsync(id);
            return new MaterialTraceDto(lot.ToDto(), usages);
        });
    }

    /// <summary>라벨이 찢어지면 현장에서 바로 다시 뽑아야 하므로 작업자도 쓸 수 있다. 누가 왜 뽑았는지는 남는다. (EP20)</summary>
    public static void MapLabels(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/labels", (string[] code, LabelService s) => s.GetAsync(code));
        app.MapPost("/api/labels", (IssueLabelsRequest r, ScopedRunner run) =>
            run.RunWithRetryAsync<LabelService, IReadOnlyList<Label>>(s => s.IssueAsync(r.Codes, r.Reason)));
    }

    public static void MapQuality(this IEndpointRouteBuilder app)
    {
        var codes = app.MapGroup("/api/defect-codes");
        codes.MapGet("/", (QualityService s) => s.GetCodesAsync());
        codes.MapPost("/", (RegisterDefectCodeRequest r, QualityService s) =>
            s.RegisterCodeAsync(r.Code, r.Name)).RequireAuthorization(Auth.ManagerOnly);
        codes.MapPost("/{code}/active", (string code, SetActiveRequest r, QualityService s) =>
            s.SetActiveAsync(code, r.Active)).RequireAuthorization(Auth.ManagerOnly);

        // to 는 그날까지 포함
        app.MapGet("/api/quality", (DateOnly from, DateOnly to, QualityService s) =>
            s.GetReportAsync(from.ToDateTime(TimeOnly.MinValue), to.AddDays(1).ToDateTime(TimeOnly.MinValue)));
    }

    public static void MapReports(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/reports/daily", (DateOnly date, ReportService s) => s.GetAsync(date));
        app.MapGet("/api/reports/daily/excel", async (DateOnly date, ReportService s) =>
            Results.File(ReportWorkbook.Create(await s.GetAsync(date)), ReportWorkbook.ContentType, ReportWorkbook.FileName(date)));
    }

    public static void MapCalendar(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/calendar", (DateOnly from, DateOnly to, CalendarService s) => s.GetAsync(from, to));

        var edit = app.MapGroup("/api/calendar").RequireAuthorization(Auth.ManagerOnly);
        edit.MapPost("/patterns", (SetPatternRequest r, CalendarService s) => s.SetPatternAsync(r.Day, r.IsWorking, r.Start, r.End));
        edit.MapPost("/breaks", (AddBreakRequest r, CalendarService s) => s.AddBreakAsync(r.Name, r.Start, r.End));
        edit.MapDelete("/breaks/{id:int}", (int id, CalendarService s) => s.RemoveBreakAsync(id));
        edit.MapPost("/days", (SetSpecialDayRequest r, CalendarService s) => s.SetSpecialDayAsync(r.Date, r.Name, r.Start, r.End));
        edit.MapDelete("/days/{date}", (DateOnly date, CalendarService s) => s.RemoveSpecialDayAsync(date));
        edit.MapPost("/stops", (AddStopRequest r, CalendarService s) => s.AddStopAsync(r.From, r.To, r.Equipment, r.Reason));
        edit.MapDelete("/stops/{id:int}", (int id, CalendarService s) => s.RemoveStopAsync(id));
    }

    public static void MapDashboard(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dashboard", (DateOnly date, DashboardService s) => s.GetAsync(date.ToDateTime(TimeOnly.MinValue)));
        app.MapGet("/api/board", (BoardService s) => s.GetAsync());
        app.MapGet("/api/equipment", (EquipmentService s) => s.GetAsync());
    }

    // 조회만 있다. 기록을 고치거나 지우는 주소는 만들지 않는다.
    public static void MapAudit(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/audit", (DateOnly date, string? user, AuditService s) =>
            s.GetAsync(date.ToDateTime(TimeOnly.MinValue), user)).RequireAuthorization(Auth.ManagerOnly);

    private static WorkOrderDto ToDto(this WorkOrder x) => new(
        x.OrderNo, x.ItemCode, x.GoalQty, x.State, x.GoodQty, x.DefectQty, x.AchievementRate,
        x.CanRelease, x.CanStart, x.CanReport, x.CanComplete, x.CanClose);

    private static LotDto ToDto(this Lot x) => new(
        x.LotId, x.OrderNo, x.ItemCode, x.Qty, x.Status, x.CurrentOpSeq, x.Histories, x.Materials, x.Defects);

    private static LotInfoDto ToDto(this LotInfo x) => new(x.Lot.ToDto(), x.Product, x.Current, x.Next, x.Needs);

    private static MaterialLotDto ToDto(this MaterialLot x) => new(
        x.MaterialLotId, x.ItemCode, x.SupplierLot, x.ReceivedQty, x.RemainingQty,
        x.ReceivedOn, x.ReceivedAt);
}
