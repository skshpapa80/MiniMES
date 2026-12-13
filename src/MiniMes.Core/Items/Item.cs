namespace MiniMes.Core.Items;

public enum ItemType
{
    Raw,          // 원자재
    SemiFinished, // 반제품
    Finished,     // 완제품
}

/// <summary>품목 마스터 (TB_ITEM_MST)</summary>
public class Item
{
    public required string ItemCode { get; init; }   // PK
    public required string ItemName { get; set; }
    public string? Spec { get; set; }
    public ItemType ItemType { get; set; }
    public string Unit { get; set; } = "EA";
    public string? RouteCode { get; set; }            // 생산 공정 루트
    public bool IsActive { get; set; } = true;
}
