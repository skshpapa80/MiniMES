using Microsoft.EntityFrameworkCore;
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

namespace MiniMes.Infrastructure.Persistence;

public class MesDbContext : DbContext
{
    public MesDbContext(DbContextOptions<MesDbContext> options) : base(options) { }

    protected MesDbContext(DbContextOptions options) : base(options) { }   // SQL Server 용 (EP17)

    public DbSet<Item> Items => Set<Item>();
    public DbSet<RouteStep> RouteSteps => Set<RouteStep>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<Lot> Lots => Set<Lot>();
    public DbSet<User> Users => Set<User>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<BomLine> BomLines => Set<BomLine>();
    public DbSet<MaterialLot> MaterialLots => Set<MaterialLot>();
    public DbSet<LabelIssue> LabelIssues => Set<LabelIssue>();
    public DbSet<DefectCode> DefectCodes => Set<DefectCode>();
    public DbSet<WorkPattern> WorkPatterns => Set<WorkPattern>();
    public DbSet<WorkBreak> WorkBreaks => Set<WorkBreak>();
    public DbSet<SpecialDay> SpecialDays => Set<SpecialDay>();
    public DbSet<PlannedStop> PlannedStops => Set<PlannedStop>();
    public DbSet<Line> Lines => Set<Line>();
    public DbSet<Equipment> Equipments => Set<Equipment>();
    public DbSet<EquipmentEvent> EquipmentEvents => Set<EquipmentEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MesDbContext).Assembly);
        SeedData.Apply(modelBuilder);
    }
}
