using MiniMes.Core.Quality;

namespace MiniMes.Core.Equipments;

/// <summary>설비 (TB_EQUIPMENT). MES 에 직접 신호를 보내는 설비만 키가 있고, 키는 해시만 저장한다.</summary>
public class Equipment
{
    public required string Code { get; init; }      // PK, 대문자
    public required string Name { get; set; }
    public string? LineCode { get; set; }           // 지금 속한 라인 (EP22). 그 전에 등록한 설비는 비어 있다
    public string KeyHash { get; private set; } = "";
    public string Stamp { get; private set; } = ""; // 바뀌면 이미 연결된 설비도 다시 인증해야 한다
    public bool IsActive { get; private set; } = true;
    public string? Fault { get; private set; }      // 고장 내용, 정상이면 null
    public DateTime? FaultSince { get; private set; }

    public bool HasKey => KeyHash != "";            // 키가 없으면 MES 에 직접 연결할 수 없다

    public void ChangeKey(string hash)
    {
        KeyHash = hash;
        Stamp = Guid.NewGuid().ToString("N");
    }

    public void Disable() => IsActive = false;

    public void Enable() => IsActive = true;

    public void ReportFault(string detail, DateTime at) => (Fault, FaultSince) = (detail, at);

    public void ClearFault() => (Fault, FaultSince) = (null, null);
}

public enum EquipmentEventType
{
    Start,   // Lot 투입
    Finish,  // Lot 완료
    Fault,   // 고장
    Clear,   // 고장 해제
}

/// <summary>설비가 보내는 메시지. Id 는 메시지마다 다르고, 다시 보낼 때는 같다. At 은 설비에서 일어난 시각.</summary>
public record EquipmentMessage(Guid Id, EquipmentEventType Type, DateTimeOffset At, string? LotId = null,
    IReadOnlyList<DefectCount>? Defects = null, IReadOnlyList<string>? Materials = null, string? Detail = null)
{
    public static string TopicOf(string code) => $"equipment/{code}/event";
}

/// <summary>받은 메시지 (TB_EQUIPMENT_EVENT) — PK: 설비 + 메시지 Id. 거절한 것도 이유와 함께 남긴다.</summary>
public class EquipmentEvent
{
    public required string EquipmentCode { get; init; }
    public required Guid MessageId { get; init; }
    public required EquipmentEventType Type { get; init; }
    public required DateTime At { get; init; }          // 설비에서 일어난 시각
    public required DateTime ReceivedAt { get; init; }  // 서버가 받은 시각
    public string? LotId { get; init; }
    public string? Detail { get; init; }
    public string? Error { get; init; }                 // 거절한 이유, 처리했으면 null
}
