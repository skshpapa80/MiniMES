using MiniMes.Core.Items;
using MiniMes.Core.Lots;
using MiniMes.Core.Materials;
using MiniMes.Core.Quality;
using MiniMes.Core.Routes;
using MiniMes.Core.Services;
using MiniMes.Core.Users;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Contracts;

// 서버와 화면이 주고받는 데이터.
// 품목·공정 루트·대시보드처럼 값만 있는 모델은 Core 의 것을 그대로 쓰고,
// 상태 규칙이 있는 작업지시와 Lot 은 읽기 전용 DTO 로 보낸다.

public record WorkOrderDto(
    string OrderNo, string ItemCode, int GoalQty, WorkOrderState State,
    int GoodQty, int DefectQty, double AchievementRate,
    bool CanRelease, bool CanStart, bool CanReport, bool CanComplete, bool CanClose);

public record LotDto(
    string LotId, string OrderNo, string ItemCode, int Qty,
    LotStatus Status, int CurrentOpSeq, IReadOnlyList<LotHistory> Histories, IReadOnlyList<LotMaterial> Materials,
    IReadOnlyList<LotDefect> Defects);

public record LotInfoDto(LotDto Lot, Item Product, RouteStep? Current, RouteStep? Next, IReadOnlyList<MaterialNeed> Needs);

public record MaterialLotDto(
    string MaterialLotId, string ItemCode, string? SupplierLot, int ReceivedQty, int RemainingQty,
    DateOnly ReceivedOn, DateTime ReceivedAt);

/// <summary>원자재 Lot 과, 그 Lot 이 들어간 제품 Lot 목록 (정방향 추적)</summary>
public record MaterialTraceDto(MaterialLotDto Material, IReadOnlyList<MaterialUsage> Usages);

public record LoginRequest(string UserId, string Password);

public record LoginResponse(string AccessToken, string UserId, string UserName, UserRole Role);

public record RegisterItemRequest(
    string Code, string Name, ItemType Type, string? Spec, string Unit, string? RouteCode);

public record RegisterStepRequest(
    string RouteCode, int OpSeq, string OpCode, string OpName,
    string? Equipment, bool IsInspection, double StdSeconds);

public record CreateOrderRequest(string ItemCode, int GoalQty);

/// <summary>SeenState = 사용자가 화면에서 보고 있던 상태</summary>
public record ChangeOrderRequest(WorkOrderState SeenState);

public record ReportRequest(WorkOrderState SeenState, int Good, int Defect);

public record CreateLotRequest(string OrderNo, string LineCode, int Qty);

public record TrackInRequest(string? Equipment, IReadOnlyList<string>? Materials = null);

public record RegisterBomRequest(int OpSeq, string ChildCode, int QtyPer);

/// <summary>SeenQtyPer = 사용자가 화면에서 보고 있던 수량</summary>
public record ChangeBomRequest(int OpSeq, string ChildCode, int SeenQtyPer, int QtyPer);

/// <summary>ReceivedOn 이 null 이면 오늘</summary>
public record ReceiveMaterialRequest(string ItemCode, int Qty, string? SupplierLot, DateOnly? ReceivedOn = null);

/// <summary>Reason = 이미 발행한 라벨을 다시 발행하는 사유</summary>
public record IssueLabelsRequest(IReadOnlyList<string> Codes, string? Reason);

/// <summary>불량은 코드별 수량. 불량이 없으면 빈 목록.</summary>
public record TrackOutRequest(IReadOnlyList<DefectCount> Defects);

public record RegisterDefectCodeRequest(string Code, string Name);

public record SetActiveRequest(bool Active);

public record AddLineRequest(string Code, string Name);

public record RenameRequest(string Name);

public record AddEquipmentRequest(string Code, string Name, string LineCode);

/// <summary>SeenLine = 사용자가 화면에서 보고 있던 라인. 라인을 정한 적이 없으면 null.</summary>
public record ChangeEquipmentRequest(string? SeenLine, string Name, string LineCode);

public record SetPatternRequest(DayOfWeek Day, bool IsWorking, TimeOnly Start, TimeOnly End);

public record AddBreakRequest(string Name, TimeOnly Start, TimeOnly End);

/// <summary>시각이 둘 다 null 이면 휴일</summary>
public record SetSpecialDayRequest(DateOnly Date, string Name, TimeOnly? Start, TimeOnly? End);

public record AddStopRequest(DateTime From, DateTime To, string? Equipment, string Reason);
