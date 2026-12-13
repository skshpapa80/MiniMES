namespace MiniMes.Core.WorkOrders;

/// <summary>작업지시 번호: WO-날짜(yyMMdd)-일련번호 4자리. 예) WO-261129-0001</summary>
public static class WorkOrderNo
{
    public static string Prefix(DateTime date) => $"WO-{date:yyMMdd}-";

    public static string Create(DateTime date, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sequence, 9999);
        return $"{Prefix(date)}{sequence:D4}";
    }
}
