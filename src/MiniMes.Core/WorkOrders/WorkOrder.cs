using MiniMes.Core.Common;

namespace MiniMes.Core.WorkOrders;

public enum WorkOrderState
{
    Created,    // 생성
    Released,   // 확정 (현장 지시)
    InProgress, // 진행
    Completed,  // 완료
    Closed,     // 마감
}

/// <summary>작업 지시 (TB_WORK_ORDER)</summary>
public class WorkOrder
{
    public required string OrderNo { get; init; }    // PK
    public required string ItemCode { get; init; }
    public required int GoalQty { get; init; }
    public WorkOrderState State { get; private set; } = WorkOrderState.Created;
    public int GoodQty { get; private set; }
    public int DefectQty { get; private set; }
    public int Version { get; private set; }         // 동시 변경 감지용
    public DateTime? StartedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }

    public void Release() => Move(WorkOrderState.Created, WorkOrderState.Released);

    public void Start(DateTime now)
    {
        Move(WorkOrderState.Released, WorkOrderState.InProgress);
        StartedAt = now;
    }

    public void ReportResult(int good, int defect)
    {
        if (State != WorkOrderState.InProgress)
            throw new DomainException($"진행 중인 작업지시만 실적을 보고할 수 있습니다. (현재: {State})");
        if (good < 0 || defect < 0)
            throw new DomainException("수량은 0 이상이어야 합니다.");
        GoodQty += good;
        DefectQty += defect;
    }

    public void Complete(DateTime now)
    {
        Move(WorkOrderState.InProgress, WorkOrderState.Completed);
        CompletedAt = now;
    }

    /// <summary>상태는 그대로지만 이 작업지시를 근거로 다른 데이터를 만들었음을 남긴다.</summary>
    public void Touch() => Version++;

    public void Close() => Move(WorkOrderState.Completed, WorkOrderState.Closed);

    public double AchievementRate => GoalQty == 0 ? 0 : (double)GoodQty / GoalQty;

    // 지금 상태에서 할 수 있는 일 (화면은 이 값으로 버튼을 켜고 끈다)
    public bool CanRelease => State == WorkOrderState.Created;
    public bool CanStart => State == WorkOrderState.Released;
    public bool CanReport => State == WorkOrderState.InProgress;
    public bool CanComplete => State == WorkOrderState.InProgress;
    public bool CanClose => State == WorkOrderState.Completed;

    private void Move(WorkOrderState from, WorkOrderState to)
    {
        if (State != from)
            throw new DomainException($"{State} 상태에서는 {to}(으)로 바꿀 수 없습니다.");
        State = to;
    }
}
