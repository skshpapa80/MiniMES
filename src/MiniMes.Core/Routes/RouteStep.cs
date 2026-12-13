namespace MiniMes.Core.Routes;

/// <summary>공정 루트 마스터 (TB_ROUTE_MST) — PK: RouteCode + OpSeq</summary>
public class RouteStep
{
    public required string RouteCode { get; init; }
    public required int OpSeq { get; init; }          // 10, 20, 30 ... 공정 순서
    public required string OpCode { get; set; }       // 공정 코드 (SMT, ASSY, INSP)
    public required string OpName { get; set; }
    public string? EquipmentCode { get; set; }        // 작업장 설비
    public bool IsInspection { get; set; }            // 검사 공정 여부
    public double StdSeconds { get; set; }            // 1개당 표준 작업 시간(초), 0 = 미정
}

public static class RouteExtensions
{
    /// <summary>현재 공정 다음 순서의 공정 (마지막이면 null).</summary>
    public static RouteStep? NextOf(this IEnumerable<RouteStep> steps, int currentOpSeq) =>
        steps.Where(s => s.OpSeq > currentOpSeq).OrderBy(s => s.OpSeq).FirstOrDefault();
}
