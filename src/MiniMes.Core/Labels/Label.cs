namespace MiniMes.Core.Labels;

/// <summary>라벨 발행 기록 (TB_LABEL_ISSUE) — PK: Code + IssueNo. 한 번 쓰면 바꾸지 않는다. (EP20)</summary>
public class LabelIssue
{
    public const int MaxReason = 100;

    public required string Code { get; init; }      // 제품 Lot 또는 원자재 Lot 번호
    public required int IssueNo { get; init; }      // 몇 번째 발행인지 (1 = 처음)
    public string? Reason { get; init; }            // 다시 발행한 이유
    public required DateTime IssuedAt { get; init; }
    public required string IssuedBy { get; init; }
}

/// <summary>사람이 읽는 한 줄</summary>
public record LabelField(string Name, string Value);

/// <summary>
/// 라벨 한 장의 내용. QR 에는 Code 만 넣는다.
/// 종이는 나중에 고칠 수 없으므로, 공정이 진행되어도 바뀌지 않는 값만 적는다.
/// </summary>
public record Label(
    string Code, string Kind, string ItemCode, string ItemName, IReadOnlyList<LabelField> Fields, int Issued)
{
    public bool IsReissue => Issued > 1;   // Issued = 지금까지 발행한 횟수
}
