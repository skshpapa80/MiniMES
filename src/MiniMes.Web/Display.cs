using MiniMes.Core.Lots;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Web;

/// <summary>값을 화면에 보여 줄 글자로 바꾼다.</summary>
public static class Display
{
    public static string Percent(double? value, int digits = 0) =>
        value is { } v ? (v * 100).ToString("F" + digits) + "%" : "-";

    public static string Time(DateTime? value) => value?.ToString("MM-dd HH:mm:ss") ?? "";

    public static string Text(this WorkOrderState state) => state switch
    {
        WorkOrderState.Created => "생성",
        WorkOrderState.Released => "확정",
        WorkOrderState.InProgress => "진행",
        WorkOrderState.Completed => "완료",
        WorkOrderState.Closed => "마감",
        _ => "",
    };

    public static string Text(this LotStatus status) => status switch
    {
        LotStatus.Waiting => "대기",
        LotStatus.Running => "진행",
        LotStatus.Finished => "종료",
        _ => "",
    };
}
