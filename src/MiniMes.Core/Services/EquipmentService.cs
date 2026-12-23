using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Common;
using MiniMes.Core.Equipments;

namespace MiniMes.Core.Services;

/// <summary>화면에 보여 줄 설비. 키는 넣지 않는다.</summary>
public record EquipmentInfo(string Code, string Name, bool Online, string? Fault, DateTime? FaultSince);

public record EquipmentOverview(IReadOnlyList<EquipmentInfo> Equipments, IReadOnlyList<EquipmentEvent> Events);

/// <summary>설비 등록과, 설비가 보낸 메시지 처리 (EP16)</summary>
public class EquipmentService(IEquipmentRepository equipments, IEquipmentConnections connections, LotService lots,
    IPasswordHasher hasher, AuditTrail audit, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public const int MaxEvents = 50;
    private static readonly TimeSpan Skew = TimeSpan.FromMinutes(1);    // 설비 시계가 이만큼 빠른 것은 봐준다
    private static readonly TimeSpan MaxDelay = TimeSpan.FromHours(24); // 이보다 늦게 온 신호는 시계 오류로 본다
    private static string? _dummyHash;

    private DateTime Now => clock.GetLocalNow().DateTime;

    public async Task<EquipmentOverview> GetAsync() => new(
        (await equipments.ListAsync()).Where(x => x.IsActive)
            .Select(x => new EquipmentInfo(x.Code, x.Name, connections.IsOnline(x.Code), x.Fault, x.FaultSince)).ToList(),
        await equipments.ListEventsAsync(MaxEvents));

    /// <summary>키가 맞으면 설비를, 아니면 null 을 돌려준다.</summary>
    public async Task<Equipment?> VerifyAsync(string? code, string? key)
    {
        var equipment = code == null ? null : await equipments.FindAsync(code);
        var hash = equipment?.KeyHash ?? (_dummyHash ??= hasher.Hash("dummy-key"));
        return key?.Length is > 0 and <= 128 && hasher.Verify(hash, key) && equipment is { IsActive: true } ? equipment : null;
    }

    /// <summary>연결한 뒤에 차단되거나 키가 바뀌지 않았는지 확인한다.</summary>
    public async Task<bool> IsValidAsync(string code, string? stamp) =>
        await equipments.FindAsync(code) is { IsActive: true } x && x.Stamp == stamp;

    /// <summary>
    /// 메시지 하나를 처리하고 null 을 돌려준다.
    /// 이미 받은 메시지면 아무것도 하지 않고 그때의 결과(거절했다면 그 이유)를 돌려준다.
    /// </summary>
    public async Task<string?> HandleAsync(string code, EquipmentMessage message)
    {
        if (await equipments.FindEventAsync(code, message.Id) is { } done) return done.Error;

        var at = LocalTime(message);
        if (at > Now + Skew || at < Now - MaxDelay)
            throw new DomainException($"설비의 시계를 확인하세요. (설비 시각 {at:yyyy-MM-dd HH:mm:ss})");

        // 아래의 저장(SaveChanges) 한 번에 실적과 함께 들어간다
        await equipments.AddAsync(Record(code, message, error: null));
        switch (message.Type)
        {
            case EquipmentEventType.Start:
                await CheckRouteAsync(code, LotOf(message));
                await lots.TrackInAsync(LotOf(message), code, message.Materials, at);
                break;
            case EquipmentEventType.Finish:
                await CheckRunningHereAsync(code, LotOf(message));
                await lots.TrackOutAsync(LotOf(message), message.Defects ?? [], at);
                break;
            case EquipmentEventType.Fault:
                (await FindAsync(code)).ReportFault(Cut(message.Detail) ?? "내용 없음", at);
                await unitOfWork.SaveChangesAsync();
                break;
            case EquipmentEventType.Clear:
                (await FindAsync(code)).ClearFault();
                await unitOfWork.SaveChangesAsync();
                break;
            default:
                throw new DomainException("알 수 없는 신호입니다.");
        }
        return null;
    }

    /// <summary>거절한 메시지도 남긴다. 설비가 보냈는데 왜 실적이 없는지 찾을 수 있어야 한다.</summary>
    public async Task<string?> RejectAsync(string code, EquipmentMessage message, string error)
    {
        if (await equipments.FindEventAsync(code, message.Id) is { } done) return done.Error;
        await equipments.AddAsync(Record(code, message, error));
        await unitOfWork.SaveChangesAsync();
        return error;
    }

    public async Task<Equipment> AddAsync(string code, string name, string key)
    {
        var id = code.Trim().ToUpperInvariant();
        if (id.Length is < 2 or > 20 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new DomainException("설비 코드는 영문·숫자·-_ 로 2~20자여야 합니다.");
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 50)
            throw new DomainException("설비 이름은 1~50자로 입력하세요.");
        if (await equipments.FindAsync(id) != null) throw new DomainException($"이미 있는 설비입니다: {id}");

        var equipment = new Equipment { Code = id, Name = name.Trim() };
        equipment.ChangeKey(hasher.Hash(CheckKey(key)));
        await equipments.AddAsync(equipment);
        await audit.WriteAsync(AuditAction.EquipmentAdded, id, equipment.Name);
        await unitOfWork.SaveChangesAsync();
        return equipment;
    }

    public async Task ChangeKeyAsync(string code, string key)
    {
        var equipment = await FindAsync(code);
        equipment.ChangeKey(hasher.Hash(CheckKey(key)));
        await audit.WriteAsync(AuditAction.EquipmentKeyChanged, equipment.Code);   // 키는 기록하지 않는다
        await unitOfWork.SaveChangesAsync();
    }

    public async Task DisableAsync(string code)
    {
        var equipment = await FindAsync(code);
        equipment.Disable();
        await audit.WriteAsync(AuditAction.EquipmentDisabled, equipment.Code);
        await unitOfWork.SaveChangesAsync();
    }

    /// <summary>공정 루트에 설비가 정해져 있으면 그 설비만 투입할 수 있다.</summary>
    private async Task CheckRouteAsync(string code, string lotId)
    {
        if ((await lots.ScanAsync(lotId)).Next?.EquipmentCode is { Length: > 0 } planned && planned != code)
            throw new DomainException($"다음 공정은 {planned} 에서 해야 합니다.");
    }

    private async Task CheckRunningHereAsync(string code, string lotId)
    {
        var lot = (await lots.ScanAsync(lotId)).Lot;
        if (lot.Histories.LastOrDefault() is not { TrackOutDt: null } run || run.EquipmentCode != code)
            throw new DomainException($"이 설비에서 진행 중인 Lot이 아닙니다: {lot.LotId}");
    }

    private EquipmentEvent Record(string code, EquipmentMessage m, string? error) => new()
    {
        EquipmentCode = code, MessageId = m.Id, Type = m.Type, At = LocalTime(m), ReceivedAt = Now,
        LotId = Cut(m.LotId, 30), Detail = Cut(m.Detail), Error = Cut(error),
    };

    private DateTime LocalTime(EquipmentMessage m) => TimeZoneInfo.ConvertTime(m.At, clock.LocalTimeZone).DateTime;

    private static string LotOf(EquipmentMessage m) =>
        string.IsNullOrWhiteSpace(m.LotId) ? throw new DomainException("Lot 번호가 없습니다.") : m.LotId;

    private static string? Cut(string? text, int max = 200) => text?.Length > max ? text[..max] : text;

    private async Task<Equipment> FindAsync(string code) =>
        await equipments.FindAsync(code.Trim().ToUpperInvariant()) ?? throw new DomainException($"없는 설비입니다: {code}");

    private static string CheckKey(string key) => key.Length is >= 16 and <= 128
        ? key
        : throw new DomainException("설비 키는 16자 이상 128자 이하여야 합니다.");
}
