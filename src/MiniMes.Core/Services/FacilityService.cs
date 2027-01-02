using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Common;
using MiniMes.Core.Equipments;

namespace MiniMes.Core.Services;

/// <summary>목록에서 고를 설비. LineCode 는 지금 속한 라인, HasKey 는 MES 에 직접 연결할 수 있는 설비.</summary>
public record EquipmentItem(string Code, string Name, string? LineCode, bool IsActive, bool HasKey)
{
    public string Label => LineCode == null ? $"{Code} {Name}".Trim() : $"{Code} {Name} · {LineCode} 라인";
}

/// <summary>사용을 중지한 것도 함께 있다. 고르는 목록에서는 화면이 뺀다.</summary>
public record FacilityData(IReadOnlyList<Line> Lines, IReadOnlyList<EquipmentItem> Equipments);

/// <summary>라인과 설비 등록 (EP22). 설비는 반드시 라인 아래에 등록한다.</summary>
public class FacilityService(ILineRepository lines, IEquipmentRepository equipments,
    IPasswordHasher hasher, AuditTrail audit, IUnitOfWork unitOfWork)
{
    public async Task<FacilityData> GetAsync() => new(await lines.ListAsync(),
        (await equipments.ListAsync()).Select(ToItem).ToList());

    public async Task<Line> AddLineAsync(string code, string name)
    {
        var id = code.Trim().ToUpperInvariant();
        if (id.Length is < 1 or > 3 || !id.All(char.IsAsciiLetterOrDigit))
            throw new DomainException("라인 코드는 영문·숫자 1~3자로 입력하세요.");
        var line = new Line { Code = id, Name = NameOf(name) };
        if (await lines.FindAsync(id) != null) throw new DomainException($"이미 있는 라인입니다: {id}");

        await lines.AddAsync(line);
        await SaveAsync(AuditAction.LineAdded, id, line.Name);
        return line;
    }

    public async Task<Line> RenameLineAsync(string code, string name)
    {
        var line = await FindLineAsync(code);
        var old = line.Name;
        line.Name = NameOf(name);
        await SaveAsync(AuditAction.LineChanged, line.Code, $"이름 {old} → {line.Name}");
        return line;
    }

    public async Task<Line> SetLineActiveAsync(string code, bool active)
    {
        var line = await FindLineAsync(code);
        var used = (await equipments.ListAsync()).Count(x => x.IsActive && x.LineCode == line.Code);
        if (!active && used > 0)
            throw new DomainException($"사용 중인 설비가 {used}대 있습니다. 먼저 다른 라인으로 옮기거나 중지하세요.");
        line.IsActive = active;
        await SaveAsync(AuditAction.LineChanged, line.Code, active ? "사용" : "사용 중지");
        return line;
    }

    /// <summary>키는 MES 에 직접 신호를 보내는 설비만 필요하다. 화면에서는 키 없이 등록한다.</summary>
    public async Task<EquipmentItem> AddEquipmentAsync(string code, string name, string lineCode, string? key = null)
    {
        var id = code.Trim().ToUpperInvariant();
        if (id.Length is < 2 or > 20 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new DomainException("설비 코드는 영문·숫자·-_ 로 2~20자여야 합니다.");
        var equipment = new Equipment { Code = id, Name = NameOf(name), LineCode = (await FindUsableLineAsync(lineCode)).Code };
        if (key != null) equipment.ChangeKey(hasher.Hash(CheckKey(key)));
        if (await equipments.FindAsync(id) != null) throw new DomainException($"이미 있는 설비입니다: {id}");

        await equipments.AddAsync(equipment);
        await SaveAsync(AuditAction.EquipmentAdded, id, $"{equipment.LineCode} 라인, {equipment.Name}");
        return ToItem(equipment);
    }

    /// <summary>이름과 라인을 바꾼다. 이미 남은 이력은 옛 라인에 그대로 있다. seenLine = 화면에서 보고 있던 라인.</summary>
    public async Task<EquipmentItem> ChangeEquipmentAsync(string code, string? seenLine, string name, string lineCode)
    {
        var equipment = await FindEquipmentAsync(code);
        if (equipment.LineCode != seenLine)
            throw new DomainException($"다른 단말에서 먼저 {equipment.LineCode} 라인으로 옮겼습니다. 다시 확인하세요.");
        var (oldName, oldLine) = (equipment.Name, equipment.LineCode);
        equipment.Name = NameOf(name);
        if (lineCode != oldLine) equipment.LineCode = (await FindUsableLineAsync(lineCode)).Code;

        await SaveAsync(AuditAction.EquipmentChanged, equipment.Code,
            $"{oldLine ?? "-"} 라인 {oldName} → {equipment.LineCode} 라인 {equipment.Name}");
        return ToItem(equipment);
    }

    public async Task<EquipmentItem> SetEquipmentActiveAsync(string code, bool active)
    {
        var equipment = await FindEquipmentAsync(code);
        if (active)
        {
            if (equipment.LineCode != null) await FindUsableLineAsync(equipment.LineCode);
            equipment.Enable();
        }
        else equipment.Disable();
        await SaveAsync(active ? AuditAction.EquipmentEnabled : AuditAction.EquipmentDisabled, equipment.Code);
        return ToItem(equipment);
    }

    public async Task ChangeKeyAsync(string code, string key)
    {
        var equipment = await FindEquipmentAsync(code);
        equipment.ChangeKey(hasher.Hash(CheckKey(key)));
        await SaveAsync(AuditAction.EquipmentKeyChanged, equipment.Code);   // 키는 기록하지 않는다
    }

    private async Task SaveAsync(AuditAction action, string target, string? detail = null)
    {
        await audit.WriteAsync(action, target, detail);
        await unitOfWork.SaveChangesAsync();
    }

    private static EquipmentItem ToItem(Equipment x) => new(x.Code, x.Name, x.LineCode, x.IsActive, x.HasKey);

    private async Task<Line> FindLineAsync(string code) =>
        await lines.FindAsync(code.Trim().ToUpperInvariant()) ?? throw new DomainException($"없는 라인입니다: {code}");

    private async Task<Line> FindUsableLineAsync(string code) =>
        await FindLineAsync(code) is { IsActive: true } line ? line : throw new DomainException($"사용을 중지한 라인입니다: {code}");

    private async Task<Equipment> FindEquipmentAsync(string code) =>
        await equipments.FindAsync(code.Trim().ToUpperInvariant()) ?? throw new DomainException($"없는 설비입니다: {code}");

    private static string NameOf(string name) =>
        name.Trim() is { Length: >= 1 and <= 50 } text ? text : throw new DomainException("이름은 1~50자로 입력하세요.");

    private static string CheckKey(string key) => key.Length is >= 16 and <= 128
        ? key
        : throw new DomainException("설비 키는 16자 이상 128자 이하여야 합니다.");
}
