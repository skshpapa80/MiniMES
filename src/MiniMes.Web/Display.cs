using MiniMes.Core.Audit;
using MiniMes.Core.Equipments;
using MiniMes.Core.Items;
using MiniMes.Core.Lots;
using MiniMes.Core.Services;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Web;

/// <summary>값을 화면에 보여 줄 글자로 바꾼다.</summary>
public static class Display
{
    public static string Percent(double? value, int digits = 0) =>
        value is { } v ? (v * 100).ToString("F" + digits) + "%" : "-";

    /// <summary>목록에서 고르거나 푼다.</summary>
    public static void Toggle(this HashSet<string> picked, string code)
    {
        if (!picked.Remove(code)) picked.Add(code);
    }

    public static string Time(DateTime? value) => value?.ToString("MM-dd HH:mm:ss") ?? "";

    public static string Text(this ItemType type) => type switch
    {
        ItemType.Raw => "원자재",
        ItemType.SemiFinished => "반제품",
        ItemType.Finished => "완제품",
        _ => "",
    };

    public static string Text(this WorkOrderState state) => state switch
    {
        WorkOrderState.Created => "생성",
        WorkOrderState.Released => "확정",
        WorkOrderState.InProgress => "진행",
        WorkOrderState.Completed => "완료",
        WorkOrderState.Closed => "마감",
        _ => "",
    };

    public static string Text(this LotStatus status) => status switch
    {
        LotStatus.Waiting => "대기",
        LotStatus.Running => "진행",
        LotStatus.Finished => "종료",
        _ => "",
    };

    public static string Text(this EquipmentEventType type) => type switch
    {
        EquipmentEventType.Start => "투입",
        EquipmentEventType.Finish => "완료",
        EquipmentEventType.Fault => "고장",
        EquipmentEventType.Clear => "고장 해제",
        _ => "",
    };

    public static string Text(this EquipmentState state) => state switch
    {
        EquipmentState.Down => "고장",
        EquipmentState.Running => "가동",
        EquipmentState.Idle => "대기",
        EquipmentState.Stopped => "계획 정지",
        EquipmentState.Off => "휴식",
        _ => "",
    };

    public static string Text(this DayOfWeek day) => "일월화수목금토"[(int)day].ToString();

    /// <summary>EP11 이전 이력은 작업자가 비어 있다.</summary>
    public static string User(string? userId) => userId switch
    {
        null => "-",
        AuditTrail.Server => "서버 관리 명령",
        _ when userId.StartsWith("eq:") => "설비 " + userId[3..],
        _ => userId,
    };

    public static string Text(this AuditAction action) => action switch
    {
        AuditAction.ItemRegistered => "품목 등록",
        AuditAction.StepRegistered => "공정 등록",
        AuditAction.OrderCreated => "작업지시 생성",
        AuditAction.OrderReleased => "확정",
        AuditAction.OrderStarted => "작업 시작",
        AuditAction.OrderCompleted => "완료",
        AuditAction.OrderClosed => "마감",
        AuditAction.ResultReported => "실적 등록",
        AuditAction.LotCreated => "Lot 생성",
        AuditAction.TrackIn => "공정 투입",
        AuditAction.TrackOut => "공정 완료",
        AuditAction.LoginSucceeded => "로그인",
        AuditAction.LoginFailed => "로그인 실패",
        AuditAction.UserAdded => "사용자 추가",
        AuditAction.PasswordChanged => "비밀번호 변경",
        AuditAction.UserDisabled => "사용자 차단",
        AuditAction.BomRegistered => "BOM 등록",
        AuditAction.MaterialReceived => "원자재 입고",
        AuditAction.DefectCodeRegistered => "불량 코드 등록",
        AuditAction.DefectCodeChanged => "불량 코드 변경",
        AuditAction.CalendarChanged => "근무 달력 변경",
        AuditAction.EquipmentAdded => "설비 등록",
        AuditAction.EquipmentKeyChanged => "설비 키 변경",
        AuditAction.EquipmentDisabled => "설비 차단",
        AuditAction.BomChanged => "BOM 변경",
        AuditAction.BomRemoved => "BOM 삭제",
        AuditAction.LabelIssued => "라벨 발행",
        AuditAction.LabelReissued => "라벨 재발행",
        AuditAction.LineAdded => "라인 등록",
        AuditAction.LineChanged => "라인 변경",
        AuditAction.EquipmentChanged => "설비 변경",
        AuditAction.EquipmentEnabled => "설비 다시 사용",
        _ => action.ToString(),
    };
}
