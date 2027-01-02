using Microsoft.Data.Sqlite;
using MiniMes.Core.Quality;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using MiniMes.Core.Abstractions;
using MiniMes.Core.Items;
using MiniMes.Core.Lots;
using MiniMes.Core.Routes;
using MiniMes.Core.WorkOrders;
using MiniMes.Infrastructure.Persistence;
using MiniMes.Infrastructure.Repositories;

namespace MiniMes.Infrastructure.Tests;

/// <summary>테스트마다 새 SQLite 메모리 DB 에 실제 마이그레이션을 적용한다.</summary>
public sealed class DatabaseTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 11, 29, 9, 0, 0);
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public DatabaseTests()
    {
        _connection.Open();   // 연결을 닫으면 메모리 DB 가 사라진다
        using var db = NewDb();
        db.Database.Migrate();
    }

    public void Dispose() => _connection.Dispose();

    private MesDbContext NewDb() =>
        new(new DbContextOptionsBuilder<MesDbContext>().UseSqlite(_connection).Options);

    private static WorkOrder NewOrder(string itemCode = "FG-100") =>
        new() { OrderNo = "WO-0001", ItemCode = itemCode, GoalQty = 100 };

    private static Lot NewLot(string line, int seq) => new()
    {
        LotId = LotIdGenerator.Create(Now, line, seq), OrderNo = "WO-0001", ItemCode = "FG-100", Qty = 50,
    };

    [Fact]
    public async Task 마이그레이션하면_기준정보가_들어_있다()
    {
        await using var db = NewDb();
        var items = await new EfItemRepository(db).ListAsync();
        var steps = await new EfRouteRepository(db).GetStepsAsync("R-FG100");

        Assert.Equal(3, items.Count);
        Assert.Equal(["SMT", "ASSY", "INSP"], steps.Select(x => x.OpCode));
    }

    [Fact]
    public void 엔티티와_마이그레이션이_일치한다()
    {
        using var db = NewDb();
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task 전부터_있던_원자재의_입고일은_등록한_날로_채운다()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new MesDbContext(new DbContextOptionsBuilder<MesDbContext>().UseSqlite(connection).Options);
        await db.GetService<IMigrator>().MigrateAsync("AddEquipment");   // 시즌 2 마지막 DB
        await db.Database.ExecuteSqlRawAsync(MaterialLotRow);

        await db.Database.MigrateAsync();

        var lot = await db.MaterialLots.SingleAsync();
        Assert.Equal((new DateOnly(2026, 12, 21), new DateTime(2026, 12, 21, 23, 59, 59), 60), (lot.ReceivedOn, lot.ReceivedAt, lot.RemainingQty));
    }

    internal const string MaterialLotRow = "INSERT INTO TB_MATERIAL_LOT (MAT_LOT_ID, ITEM_CD, RECEIVED_QTY, RECEIVED_DT, REMAIN_QTY) "
        + "VALUES ('M261221-0001', 'RM-PCB', 100, '2026-12-21 23:59:59', 60)";

    /// <summary>EP21 까지 쓰던 DB: 라인은 Lot 번호에만 있고, 등록하지 않은 설비로도 투입했다.</summary>
    internal const string OldLots = """
        INSERT INTO TB_WORK_ORDER (ORDER_NO, ITEM_CD, GOAL_QTY, STATE_FLAG, GOOD_QTY, DEFECT_QTY, VERSION) VALUES ('WO-1', 'FG-100', 100, 'InProgress', 0, 0, 0);
        INSERT INTO TB_LOT (LOT_ID, ORDER_NO, ITEM_CD, QTY, STATUS, CUR_OP_SEQ) VALUES
            ('L261221-A-0001', 'WO-1', 'FG-100', 10, 'Waiting', 10), ('L261221-B12-0001', 'WO-1', 'FG-100', 10, 'Waiting', 10),
            ('L261221-B12-0002', 'WO-1', 'FG-100', 10, 'Waiting', 0), ('ODD', 'WO-1', 'FG-100', 10, 'Waiting', 10);
        INSERT INTO TB_LOT_HISTORY (LOT_ID, OP_SEQ, STEP_CD, EQP_CD, TRACK_IN_DT, GOOD_QTY, DEFECT_QTY) VALUES
            ('L261221-A-0001', 10, 'SMT', 'A라인', '2026-12-21 09:00:00', 0, 0), ('L261221-B12-0001', 10, 'SMT', 'SMT-01', '2026-12-21 09:00:00', 0, 0),
            ('ODD', 10, 'SMT', NULL, '2026-12-21 09:00:00', 0, 0);
        INSERT INTO TB_EQUIPMENT (EQP_CD, EQP_NM, KEY_HASH, STAMP, IS_ACTIVE) VALUES ('SMT-01', 'SMT', 'hash', 'stamp', 1);
        """;

    internal static async Task CheckOldLotsAsync(MesDbContext db)
    {
        Assert.Equal([("A", "A 라인", true), ("B12", "B12 라인", true)], (await new EfLineRepository(db).ListAsync()).Select(x => (x.Code, x.Name, x.IsActive)));
        var lots = (await db.Lots.Include(x => x.Histories).AsNoTracking().ToListAsync()).SelectMany(x => x.Histories).ToDictionary(x => x.LotId);
        Assert.Equal(("A라인", "A"), (lots["L261221-A-0001"].EquipmentCode, lots["L261221-A-0001"].LineCode));   // 잘못 적은 설비도 지우지 않는다
        Assert.Equal("B12", lots["L261221-B12-0001"].LineCode);
        Assert.Null(lots["ODD"].LineCode);
        var equipment = await db.Equipments.SingleAsync();
        Assert.Equal((null, "hash", true), (equipment.LineCode, equipment.KeyHash, equipment.IsActive));   // 연결하던 설비는 그대로 연결된다
    }

    [Fact]
    public async Task 쓰던_라인을_등록하고_지난_이력에도_라인을_채운다()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new MesDbContext(new DbContextOptionsBuilder<MesDbContext>().UseSqlite(connection).Options);
        await db.GetService<IMigrator>().MigrateAsync("AddLabels");
        await db.Database.ExecuteSqlRawAsync(OldLots);
        await db.Database.MigrateAsync();
        await CheckOldLotsAsync(db);
    }

    [Fact]
    public async Task 새_품목을_저장하고_다시_읽는다()
    {
        await using (var db = NewDb())
        {
            await new EfItemRepository(db).AddAsync(
                new Item { ItemCode = "RM-CHIP", ItemName = "센서 칩", ItemType = ItemType.Raw });
            await new EfUnitOfWork(db).SaveChangesAsync();
        }

        await using var db2 = NewDb();
        Assert.Equal("센서 칩", (await new EfItemRepository(db2).FindAsync("RM-CHIP"))?.ItemName);
    }

    [Fact]
    public async Task 작업지시_상태는_문자열로_저장된다()
    {
        await using (var db = NewDb())
        {
            var wo = NewOrder();
            wo.Release();
            wo.Start(Now);
            await new EfWorkOrderRepository(db).AddAsync(wo);
            await new EfUnitOfWork(db).SaveChangesAsync();
        }

        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT STATE_FLAG FROM TB_WORK_ORDER WHERE ORDER_NO = 'WO-0001'";
        Assert.Equal("InProgress", cmd.ExecuteScalar());

        await using var db2 = NewDb();
        var found = Assert.Single(await new EfWorkOrderRepository(db2).ListByStateAsync(WorkOrderState.InProgress));
        Assert.Equal(Now, found.StartedAt);
    }

    [Fact]
    public async Task 없는_품목의_작업지시는_저장할_수_없다()
    {
        await using var db = NewDb();
        await new EfWorkOrderRepository(db).AddAsync(NewOrder("NO-ITEM"));
        await Assert.ThrowsAsync<DbUpdateException>(() => new EfUnitOfWork(db).SaveChangesAsync());
    }

    [Fact]
    public async Task 앱을_껐다_켜도_Lot_공정을_이어서_진행한다()
    {
        string lotId;
        await using (var db = NewDb())
        {
            var lot = NewLot("A", 1);
            lotId = lot.LotId;
            await new EfWorkOrderRepository(db).AddAsync(NewOrder());
            await new EfLotRepository(db).AddAsync(lot);
            await new EfUnitOfWork(db).SaveChangesAsync();
        }

        // 투입과 완료를 매번 새 DbContext 에서 처리
        foreach (var (seq, code, defect) in new[] { (10, "SMT", 0), (20, "ASSY", 2), (30, "INSP", 0) })
        {
            await using (var db = NewDb())
            {
                var lot = await new EfLotRepository(db).FindAsync(lotId);
                lot!.TrackIn(seq, code, "EQ-01", "worker", Now.AddMinutes(seq));
                await new EfUnitOfWork(db).SaveChangesAsync();
            }
            await using (var db = NewDb())
            {
                var lot = await new EfLotRepository(db).FindAsync(lotId);
                lot!.TrackOut(defect == 0 ? [] : [new("SOLDER", defect)], "worker", Now.AddMinutes(seq + 5), seq == 30);
                await new EfUnitOfWork(db).SaveChangesAsync();
            }
        }

        await using var db2 = NewDb();
        var saved = await new EfLotRepository(db2).FindAsync(lotId);
        Assert.Equal(LotStatus.Finished, saved!.Status);
        Assert.Equal(48, saved.Qty);
        Assert.Equal([10, 20, 30], saved.Histories.Select(x => x.OpSeq));
        Assert.All(saved.Histories, x => Assert.NotNull(x.TrackOutDt));
        Assert.Equal(2, saved.Histories[1].DefectQty);
    }

    [Fact]
    public async Task Lot_일련번호는_날짜와_라인별로_증가한다()
    {
        await using var db = NewDb();
        var lots = new EfLotRepository(db);
        Assert.Equal(1, await lots.NextSequenceAsync(Now, "a"));

        await new EfWorkOrderRepository(db).AddAsync(NewOrder());
        await lots.AddAsync(NewLot("A", 1));
        await lots.AddAsync(NewLot("A", 2));
        await new EfUnitOfWork(db).SaveChangesAsync();

        Assert.Equal(3, await lots.NextSequenceAsync(Now, "a"));
        Assert.Equal(1, await lots.NextSequenceAsync(Now, "b"));
        Assert.Equal(1, await lots.NextSequenceAsync(Now.AddDays(1), "a"));
    }

    [Fact]
    public void DI에_등록한_서비스를_꺼낼_수_있다()
    {
        using var provider = new ServiceCollection()
            .AddMiniMesInfrastructure("Data Source=:memory:")
            .BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        Assert.IsType<EfItemRepository>(scope.ServiceProvider.GetRequiredService<IItemRepository>());
        Assert.IsType<EfRouteRepository>(scope.ServiceProvider.GetRequiredService<IRouteRepository>());
        Assert.IsType<EfWorkOrderRepository>(scope.ServiceProvider.GetRequiredService<IWorkOrderRepository>());
        Assert.IsType<EfLotRepository>(scope.ServiceProvider.GetRequiredService<ILotRepository>());
        Assert.IsType<DuplicateAwareUnitOfWork>(scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
    }
}
