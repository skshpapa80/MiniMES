namespace MiniMes.Core.Audit;

public enum AuditAction
{
    ItemRegistered,   // 품목 등록
    StepRegistered,   // 공정 등록
    OrderCreated,     // 작업지시 생성
    OrderReleased,    // 확정
    OrderStarted,     // 작업 시작
    OrderCompleted,   // 완료
    OrderClosed,      // 마감
    ResultReported,   // 실적 등록
    LotCreated,       // Lot 생성
    TrackIn,          // 공정 투입
    TrackOut,         // 공정 완료
    LoginSucceeded,   // 로그인
    LoginFailed,      // 로그인 실패
    UserAdded,        // 사용자 추가
    PasswordChanged,  // 비밀번호 변경
    UserDisabled,     // 사용자 차단
    BomRegistered,    // BOM 등록 (EP12)
    MaterialReceived, // 원자재 입고
    DefectCodeRegistered, // 불량 코드 등록 (EP13)
    DefectCodeChanged,    // 불량 코드 사용/중지
    CalendarChanged,      // 근무 달력 변경 (EP14)
    EquipmentAdded,       // 설비 등록 (EP16)
    EquipmentKeyChanged,  // 설비 키 변경
    EquipmentDisabled,    // 설비 차단
    BomChanged,           // BOM 수량 변경 (EP19)
    BomRemoved,           // BOM 삭제
    LabelIssued,          // 라벨 발행 (EP20)
    LabelReissued,        // 라벨 재발행
    LineAdded,            // 라인 등록 (EP22)
    LineChanged,          // 라인 이름, 사용 여부 변경
    EquipmentChanged,     // 설비 이름, 라인 변경
    EquipmentEnabled,     // 설비 다시 사용
}

/// <summary>감사 로그 (TB_AUDIT_LOG) — 누가 · 언제 · 무엇을 했는지. 한 번 쓰면 바꾸지 않는다.</summary>
public class AuditLog
{
    public const int MaxDetail = 300;

    /// <summary>설명이 길다고 작업이 실패하면 안 된다. 넘치면 줄이고 … 를 붙인다. (EP17)</summary>
    public static string? Shorten(string? detail) => detail?.Length > MaxDetail ? detail[..(MaxDetail - 1)] + "…" : detail;

    public long Id { get; init; }
    public required DateTime At { get; init; }
    public required string UserId { get; init; }
    public required AuditAction Action { get; init; }
    public required string Target { get; init; }   // 무엇을: 작업지시 번호, Lot 번호, 품목 코드 …
    public string? Detail { get; init; }
}
