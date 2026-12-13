namespace MiniMes.Core.WorkOrders;

/// <summary>사용자가 화면에서 보고 있던 작업지시 번호와 상태.</summary>
public record OrderSnapshot(string OrderNo, WorkOrderState State)
{
    public static implicit operator OrderSnapshot(WorkOrder order) => new(order.OrderNo, order.State);
}
