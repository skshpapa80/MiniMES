using MiniMes.Core.Abstractions;
using MiniMes.Core.Common;

namespace MiniMes.Core.Equipments;

/// <summary>생산 라인 (TB_LINE). 설비의 상위. Code 는 Lot 번호에도 들어간다. (EP22)</summary>
public class Line
{
    public required string Code { get; init; }     // PK, 영문·숫자 1~3자, 대문자
    public required string Name { get; set; }
    public bool IsActive { get; set; } = true;
}

public static class EquipmentRules
{
    /// <summary>입력한 설비를 찾는다. 비우면 null, 등록하지 않았거나 중지한 설비면 거절한다. (EP22)</summary>
    public static async Task<Equipment?> FindUsableAsync(this IEquipmentRepository equipments, string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var id = code.Trim().ToUpperInvariant();
        var equipment = await equipments.FindAsync(id)
                        ?? throw new DomainException($"등록되지 않은 설비입니다: {id}. 설비 화면에서 먼저 등록하세요.");
        return equipment.IsActive ? equipment : throw new DomainException($"사용을 중지한 설비입니다: {id}");
    }
}
