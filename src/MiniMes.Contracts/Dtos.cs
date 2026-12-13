using MiniMes.Core.Items;
using MiniMes.Core.Lots;
using MiniMes.Core.Routes;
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
    LotStatus Status, int CurrentOpSeq, IReadOnlyList<LotHistory> Histories);

public record LotInfoDto(LotDto Lot, Item Product, RouteStep? Current, RouteStep? Next);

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

public record TrackInRequest(string? Equipment);

public record TrackOutRequest(int Defect);
