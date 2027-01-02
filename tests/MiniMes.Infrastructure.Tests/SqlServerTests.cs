using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using MiniMes.Core.Audit;
using MiniMes.Core.Calendar;
using MiniMes.Core.Common;
using MiniMes.Core.Equipments;
using MiniMes.Core.Items;
using MiniMes.Core.Labels;
using MiniMes.Core.Lots;
using MiniMes.Core.Materials;
using MiniMes.Core.Users;
using MiniMes.Core.WorkOrders;
using MiniMes.Infrastructure.Persistence;
using MiniMes.Infrastructure.Repositories;
using MiniMes.Tests;

namespace MiniMes.Infrastructure.Tests;

/// <summary>진짜 SQL Server 엔진에서 확인한다. (EP17)</summary>
public sealed class SqlServerTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 23, 9, 0, 0, 123);
    private readonly string _connection =
        $@"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;Connect Timeout=60;Database=minimes-test-{Guid.NewGuid():N}";
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"minimes-test-{Guid.NewGuid():N}.db");

    private SqlServerMesDbContext NewDb() =>
        new(new DbContextOptionsBuilder<SqlServerMesDbContext>().UseSqlServer(_connection).Options);

    private MesDbContext NewSqlite() =>
        new(new DbContextOptionsBuilder<MesDbContext>().UseSqlite($"Data Source={_file};Pooling=False").Options);

    private async Task MigrateAsync()
    {
        await using var db = NewDb();
        await db.Database.MigrateAsync();
    }

    public void Dispose()
    {
        using var db = NewDb();
        db.Database.EnsureDeleted();
        foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(_file) + "*")) File.Delete(f);
    }

    private static Item NewItem(string code) => new() { ItemCode = code, ItemName = "시험", ItemType = ItemType.Raw };

    [LocalDbFact]
    public async Task 엔티티와_SQL_Server_마이그레이션이_일치한다()
    {
        await MigrateAsync();
        await using var db = NewDb();
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(3, await db.Items.CountAsync());
    }

    [LocalDbFact]
    public async Task 중복_키는_SQL_Server에서도_같은_예외가_된다()
    {
        await MigrateAsync();
        await using var db = NewDb();
        db.Items.Add(NewItem("FG-100"));
        await Assert.ThrowsAsync<DuplicateKeyException>(() => new DuplicateAwareUnitOfWork(new EfUnitOfWork(db)).SaveChangesAsync());
    }

    [LocalDbFact]
    public async Task 대소문자를_SQLite와_똑같이_구분한다()
    {
        await MigrateAsync();
        await using var db = NewDb();
        Assert.Null(await new EfItemRepository(db).FindAsync("fg-100"));
        db.Items.Add(NewItem("fg-100"));   // 다른 코드이므로 중복이 아니다
        await db.SaveChangesAsync();
        Assert.Equal(["FG-100", "RM-PCB", "SF-BRD", "fg-100"], (await new EfItemRepository(db).ListAsync()).Select(x => x.ItemCode));
    }

    [LocalDbFact]
    public async Task 교착_상태는_다시_시도할_수_있는_예외가_된다()
    {
        await MigrateAsync();
        await using (var db = NewDb())
        {
            db.Items.AddRange(NewItem("A"), NewItem("B"));
            await db.SaveChangesAsync();
        }

        var bothHold = new Barrier(2);
        async Task<Exception?> UpdateAsync(string first, string second)
        {
            await using var db = NewDb();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var unit = new DuplicateAwareUnitOfWork(new EfUnitOfWork(db));
            async Task RenameAsync(string code)
            {
                (await db.Items.SingleAsync(x => x.ItemCode == code)).ItemName += "+";
                await unit.SaveChangesAsync();
            }
            try
            {
                await RenameAsync(first);
                bothHold.SignalAndWait(TimeSpan.FromSeconds(30));   // 서로 하나씩 잡은 뒤에 상대의 것을 요청
                await RenameAsync(second);
                await transaction.CommitAsync();
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        var results = await Task.WhenAll(Task.Run(() => UpdateAsync("A", "B")), Task.Run(() => UpdateAsync("B", "A")));
        Assert.IsType<DbUpdateConcurrencyException>(Assert.Single(results, x => x != null));
    }

    [LocalDbFact]
    public async Task 전부터_있던_원자재의_입고일은_등록한_날로_채운다()
    {
        await using var db = NewDb();
        await db.GetService<IMigrator>().MigrateAsync("InitialSqlServer");
        await db.Database.ExecuteSqlRawAsync(DatabaseTests.MaterialLotRow);
        await db.Database.MigrateAsync();
        Assert.Equal(new DateOnly(2026, 12, 21), (await db.MaterialLots.SingleAsync()).ReceivedOn);
    }

    [LocalDbFact]
    public async Task 쓰던_라인을_등록하고_지난_이력에도_라인을_채운다()
    {
        await using var db = NewDb();
        await db.GetService<IMigrator>().MigrateAsync("AddLabels");
        await db.Database.ExecuteSqlRawAsync(DatabaseTests.OldLots.Replace("'A라인'", "N'A라인'"));
        await db.Database.MigrateAsync();
        await DatabaseTests.CheckOldLotsAsync(db);
    }

    // ------------------------------------------------------------ 데이터 옮기기

    private async Task FillSqliteAsync()
    {
        await using var db = NewSqlite();
        await db.Database.MigrateAsync();
        db.Items.Add(NewItem("RM-칩"));
        (await db.DefectCodes.SingleAsync(x => x.Code == "ETC")).IsActive = false;   // 기준정보를 고친 것도 옮겨져야 한다
        db.Users.Add(new User { UserId = "kim", UserName = "김관리", Role = UserRole.Manager });
        db.Equipments.Add(new Equipment { Code = "SMT-01", Name = "SMT 1호기", LineCode = "A" });
        db.EquipmentEvents.Add(new EquipmentEvent
        {
            EquipmentCode = "SMT-01", MessageId = Guid.NewGuid(), Type = EquipmentEventType.Fault,
            At = Now, ReceivedAt = Now.AddTicks(1234567), Detail = "부품 걸림",
        });
        db.SpecialDays.Add(new SpecialDay { Date = new DateOnly(2026, 12, 25), Name = "성탄절" });
        db.PlannedStops.Add(new PlannedStop { From = Now, To = Now.AddHours(1), Reason = "청소" });
        db.BomLines.Add(new BomLine { ParentCode = "FG-100", OpSeq = 10, ChildCode = "RM-PCB", QtyPer = 1 });
        for (var i = 1; i <= 3; i++)
            db.AuditLogs.Add(new AuditLog { At = Now, UserId = "kim", Action = AuditAction.LoginSucceeded, Target = "kim" });

        var material = MaterialLot.Receive("M1", "RM-PCB", 100, "공급사-7", Now, new DateOnly(2026, 12, 20));
        db.LabelIssues.Add(new LabelIssue { Code = "M1", IssueNo = 2, Reason = "찢어짐", IssuedAt = Now, IssuedBy = "kim" });
        var order = new WorkOrder { OrderNo = "WO-1", ItemCode = "FG-100", GoalQty = 100 };
        order.Release();
        order.Start(Now);
        var lot = new Lot { LotId = "L1", OrderNo = "WO-1", ItemCode = "FG-100", Qty = 50 };
        lot.TrackIn(10, "SMT", "SMT-01", "kim", Now, [new(material, 50)], "A");
        lot.TrackOut([new("SOLDER", 2)], "kim", Now.AddMinutes(5), false);
        db.AddRange(material, order, lot);
        await db.SaveChangesAsync();
        db.AuditLogs.Remove(await db.AuditLogs.SingleAsync(x => x.Id == 2));   // 번호가 빈 곳도 그대로 옮겨야 한다
        await db.SaveChangesAsync();
    }

    private static async Task<string> DumpAsync(MesDbContext db)
    {
        var lines = new List<string>();
        foreach (var type in db.Model.GetEntityTypes())
        {
            var rows = (IEnumerable<object>)typeof(SqlServerTests).GetMethod(nameof(RowsOf), System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Static)!.MakeGenericMethod(type.ClrType).Invoke(null, [db])!;
            lines.AddRange(rows.Select(row => type.GetTableName() + ": " + string.Join(", ", type.GetProperties()
                .OrderBy(p => p.Name).Select(p => $"{p.Name}={Text(p.PropertyInfo!.GetValue(row))}"))));
        }
        lines.Sort(StringComparer.Ordinal);
        await Task.CompletedTask;
        return string.Join("\n", lines);
    }

    private static string? Text(object? value) => value is DateTime d ? d.ToString("O")[..27] : value?.ToString();

    private static List<T> RowsOf<T>(MesDbContext db) where T : class => db.Set<T>().AsNoTracking().ToList();

    [LocalDbFact]
    public async Task SQLite의_모든_테이블을_값_하나_빠짐없이_옮긴다()
    {
        await FillSqliteAsync();
        await MigrateAsync();
        await using var source = NewSqlite();
        await using var target = NewDb();
        var before = await DumpAsync(source);
        Assert.All(source.Model.GetEntityTypes(), x => Assert.Contains(x.GetTableName() + ": ", before));   // 빈 테이블이 없어야 의미 있는 비교다

        var result = await SqliteImport.RunAsync(_file, target);
        Assert.Equal(before, await DumpAsync(target));
        Assert.Equal(before.Split('\n').Length, result.Sum(x => x.Rows));

        // 옮긴 뒤에도 번호가 이어진다
        await using var db = NewDb();
        db.AuditLogs.Add(new AuditLog { At = Now, UserId = "kim", Action = AuditAction.LoginSucceeded, Target = "kim" });
        await db.SaveChangesAsync();
        Assert.Equal(4, await db.AuditLogs.MaxAsync(x => x.Id));
    }

    [LocalDbFact]
    public async Task 사용_중인_DB에는_옮기지_않는다()
    {
        await FillSqliteAsync();
        await MigrateAsync();
        await using var target = NewDb();
        await SqliteImport.RunAsync(_file, target);
        Assert.Contains("이미 사용 중", (await Assert.ThrowsAsync<DomainException>(() => SqliteImport.RunAsync(_file, target))).Message);
        Assert.Equal(2, await target.AuditLogs.CountAsync());
    }

    [LocalDbFact]
    public async Task 옮기다_실패하면_아무것도_바뀌지_않는다()
    {
        await FillSqliteAsync();
        await using (var c = new SqliteConnection($"Data Source={_file};Pooling=False;Foreign Keys=False"))
        {
            await c.OpenAsync();
            await using var command = c.CreateCommand();
            command.CommandText = "UPDATE TB_LOT_DEFECT SET LOT_ID = 'NO-LOT'";   // 가리키는 Lot 이 없는 기록
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }
        await MigrateAsync();
        await using var target = NewDb();
        await Assert.ThrowsAsync<SqlException>(() => SqliteImport.RunAsync(_file, target));

        await using var db = NewDb();
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(3, await db.Items.CountAsync());   // 기준정보도 처음 그대로
    }

    [LocalDbFact]
    public async Task 버전이_다른_SQLite_파일은_옮기지_않는다()
    {
        await using (var old = NewSqlite())
            await old.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync("AddWorkCalendar");
        await MigrateAsync();
        await using var target = NewDb();
        Assert.Contains("버전이 다릅니다", (await Assert.ThrowsAsync<DomainException>(() => SqliteImport.RunAsync(_file, target))).Message);
    }
}
