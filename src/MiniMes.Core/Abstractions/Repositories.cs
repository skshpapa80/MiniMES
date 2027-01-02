using MiniMes.Core.Audit;
using MiniMes.Core.Calendar;
using MiniMes.Core.Equipments;
using MiniMes.Core.Items;
using MiniMes.Core.Labels;
using MiniMes.Core.Lots;
using MiniMes.Core.Materials;
using MiniMes.Core.Quality;
using MiniMes.Core.Routes;
using MiniMes.Core.Users;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Core.Abstractions;

// Core 는 "무엇이 필요한지" 만 정의한다.
// 실제 DB 접근(EF Core, SQLite)은 Infrastructure 프로젝트가 구현한다. (EP03)

public interface IItemRepository
{
    Task<Item?> FindAsync(string itemCode, CancellationToken ct = default);
    Task<IReadOnlyList<Item>> ListAsync(CancellationToken ct = default);
    Task AddAsync(Item item, CancellationToken ct = default);
}

public interface IRouteRepository
{
    Task<IReadOnlyList<string>> ListCodesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<RouteStep>> GetStepsAsync(string routeCode, CancellationToken ct = default);
    Task AddAsync(RouteStep step, CancellationToken ct = default);
}

public interface IWorkOrderRepository
{
    Task<WorkOrder?> FindAsync(string orderNo, CancellationToken ct = default);
    Task<IReadOnlyList<WorkOrder>> ListAsync(CancellationToken ct = default);
    Task<int> NextSequenceAsync(DateTime date, CancellationToken ct = default);
    Task<IReadOnlyList<WorkOrder>> ListByStateAsync(WorkOrderState state, CancellationToken ct = default);
    Task AddAsync(WorkOrder order, CancellationToken ct = default);
}

public interface ILotRepository
{
    Task<Lot?> FindAsync(string lotId, CancellationToken ct = default);
    Task<IReadOnlyList<Lot>> ListAsync(CancellationToken ct = default);
    /// <summary>기간과 겹치는 공정 이력이 있는 Lot</summary>
    Task<IReadOnlyList<Lot>> ListByPeriodAsync(DateTime from, DateTime to, CancellationToken ct = default);
    /// <summary>아직 끝나지 않은 Lot (앞으로 쓸 원자재 계산용)</summary>
    Task<IReadOnlyList<Lot>> ListUnfinishedAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Lot>> ListByOrderAsync(string orderNo, CancellationToken ct = default);
    /// <summary>이 원자재 Lot 이 들어간 제품 Lot (정방향 추적)</summary>
    Task<IReadOnlyList<Lot>> ListByMaterialAsync(string materialLotId, CancellationToken ct = default);
    Task<int> NextSequenceAsync(DateTime date, string lineCode, CancellationToken ct = default);
    Task AddAsync(Lot lot, CancellationToken ct = default);
}

public interface IBomRepository
{
    Task<IReadOnlyList<BomLine>> ListAsync(string parentCode, CancellationToken ct = default);
    Task<BomLine?> FindAsync(string parentCode, int opSeq, string childCode, CancellationToken ct = default);
    Task AddAsync(BomLine line, CancellationToken ct = default);
    void Remove(BomLine line);
}

public interface IMaterialLotRepository
{
    Task<MaterialLot?> FindAsync(string materialLotId, CancellationToken ct = default);
    Task<IReadOnlyList<MaterialLot>> ListAsync(string? itemCode, CancellationToken ct = default);
    /// <summary>원자재별로 남은 수량의 합</summary>
    Task<IReadOnlyDictionary<string, long>> GetStockAsync(CancellationToken ct = default);
    Task<int> NextSequenceAsync(DateTime date, CancellationToken ct = default);
    Task AddAsync(MaterialLot lot, CancellationToken ct = default);
}

public interface ILabelRepository
{
    /// <summary>이 번호의 라벨을 지금까지 발행한 횟수</summary>
    Task<int> CountAsync(string code, CancellationToken ct = default);
    Task AddAsync(LabelIssue issue, CancellationToken ct = default);
}

public interface IDefectCodeRepository
{
    Task<DefectCode?> FindAsync(string code, CancellationToken ct = default);
    Task<IReadOnlyList<DefectCode>> ListAsync(CancellationToken ct = default);
    Task AddAsync(DefectCode code, CancellationToken ct = default);
}

public interface ICalendarRepository
{
    /// <summary>계산용 달력 (읽기 전용)</summary>
    Task<WorkCalendar> GetAsync(CancellationToken ct = default);
    Task<WorkPattern?> FindPatternAsync(DayOfWeek day, CancellationToken ct = default);
    Task<WorkBreak?> FindBreakAsync(int id, CancellationToken ct = default);
    Task<SpecialDay?> FindSpecialDayAsync(DateOnly date, CancellationToken ct = default);
    Task<PlannedStop?> FindStopAsync(int id, CancellationToken ct = default);
    Task AddAsync(WorkBreak item, CancellationToken ct = default);
    Task AddAsync(SpecialDay day, CancellationToken ct = default);
    Task AddAsync(PlannedStop stop, CancellationToken ct = default);
    void Remove(WorkBreak item);
    void Remove(SpecialDay day);
    void Remove(PlannedStop stop);
}

public interface ILineRepository
{
    Task<Line?> FindAsync(string code, CancellationToken ct = default);
    Task<IReadOnlyList<Line>> ListAsync(CancellationToken ct = default);
    Task AddAsync(Line line, CancellationToken ct = default);
}

public interface IEquipmentRepository
{
    Task<Equipment?> FindAsync(string code, CancellationToken ct = default);
    Task<IReadOnlyList<Equipment>> ListAsync(CancellationToken ct = default);
    Task<EquipmentEvent?> FindEventAsync(string code, Guid messageId, CancellationToken ct = default);
    Task<IReadOnlyList<EquipmentEvent>> ListEventsAsync(int max, CancellationToken ct = default);
    /// <summary>기간 안에 일어난 고장과 고장 해제. 거절한 신호는 뺀다.</summary>
    Task<IReadOnlyList<EquipmentEvent>> ListFaultEventsAsync(DateTime from, DateTime to, CancellationToken ct = default);
    Task AddAsync(Equipment equipment, CancellationToken ct = default);
    Task AddAsync(EquipmentEvent item, CancellationToken ct = default);
}

/// <summary>지금 연결되어 있는 설비</summary>
public interface IEquipmentConnections
{
    bool IsOnline(string code);
}

public interface IUserRepository
{
    Task<User?> FindAsync(string userId, CancellationToken ct = default);
    Task AddAsync(User user, CancellationToken ct = default);
}

public interface IAuditRepository
{
    /// <summary>기록을 등록만 한다. 저장은 변경과 함께 SaveChangesAsync 에서.</summary>
    Task AddAsync(AuditLog log, CancellationToken ct = default);
    Task<IReadOnlyList<AuditLog>> ListAsync(DateTime from, DateTime to, string? userId, int max, AuditAction? action = null, CancellationToken ct = default);
}

/// <summary>지금 요청한 사람. 로그인 없이 실행되면 null.</summary>
public interface ICurrentUser
{
    string? UserId { get; }
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken ct = default);
}
