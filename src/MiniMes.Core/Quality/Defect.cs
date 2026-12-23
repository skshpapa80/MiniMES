using MiniMes.Core.Common;

namespace MiniMes.Core.Quality;

/// <summary>불량 코드 (TB_DEFECT_CODE) — 불량이 왜 났는지 고르는 목록</summary>
public class DefectCode
{
    public required string Code { get; init; }      // PK: SOLDER
    public required string Name { get; set; }       // 납땜 불량
    public bool IsActive { get; set; } = true;      // 지우지 않고 사용 중지 (이력이 이 코드를 가리킨다)
}

/// <summary>공정 완료 때 입력한 불량 한 줄 (TB_LOT_DEFECT)</summary>
public class LotDefect
{
    public long Id { get; init; }
    public required string LotId { get; init; }
    public required int OpSeq { get; init; }
    public required string DefectCode { get; init; }
    public required int Qty { get; init; }
}

/// <summary>화면이 보내는 불량 코드별 수량</summary>
public record DefectCount(string Code, int Qty);

public static class DefectRules
{
    /// <summary>코드별 수량을 검사하고 합계를 돌려준다. 같은 코드 두 번, 0 이하 수량은 거부.</summary>
    public static int Total(IReadOnlyList<DefectCount> defects, int lotQty)
    {
        if (defects.Any(x => x.Qty <= 0)) throw new DomainException("불량 수량은 1 이상으로 입력하세요.");
        if (defects.Select(x => x.Code).Distinct().Count() != defects.Count)
            throw new DomainException("같은 불량 코드를 두 번 입력했습니다.");
        var total = defects.Sum(x => x.Qty);
        return total <= lotQty ? total : throw new DomainException($"불량 합계({total})가 Lot 수량({lotQty})보다 많습니다.");
    }
}
