namespace MiniMes.Core.Lots;

/// <summary>
/// 규칙 기반 Lot 번호: L + 날짜(yyMMdd) + 라인코드 + 일련번호 4자리
/// 예) L261128-A-0001
/// </summary>
public static class LotIdGenerator
{
    public static string Create(DateTime date, string lineCode, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sequence, 9999);
        return $"L{date:yyMMdd}-{lineCode.ToUpperInvariant()}-{sequence:D4}";
    }
}
