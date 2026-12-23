using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniMes.Core.Calendar;

namespace MiniMes.Infrastructure.Persistence.Configurations;

internal class WorkPatternConfiguration : IEntityTypeConfiguration<WorkPattern>
{
    public void Configure(EntityTypeBuilder<WorkPattern> b)
    {
        b.ToTable("TB_WORK_PATTERN");
        b.HasKey(x => x.Day);
        b.Property(x => x.Day).HasColumnName("DAY_OF_WEEK").ValueGeneratedNever();   // 0 = 일요일
        b.Property(x => x.IsWorking).HasColumnName("WORK_YN");
        b.Property(x => x.Start).HasColumnName("START_TM");
        b.Property(x => x.End).HasColumnName("END_TM");
    }
}

internal class WorkBreakConfiguration : IEntityTypeConfiguration<WorkBreak>
{
    public void Configure(EntityTypeBuilder<WorkBreak> b)
    {
        b.ToTable("TB_WORK_BREAK");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("BREAK_ID");
        b.Property(x => x.Name).HasColumnName("BREAK_NM").HasMaxLength(50);
        b.Property(x => x.Start).HasColumnName("START_TM");
        b.Property(x => x.End).HasColumnName("END_TM");
    }
}

internal class SpecialDayConfiguration : IEntityTypeConfiguration<SpecialDay>
{
    public void Configure(EntityTypeBuilder<SpecialDay> b)
    {
        b.ToTable("TB_SPECIAL_DAY");
        b.HasKey(x => x.Date);
        b.Property(x => x.Date).HasColumnName("WORK_DT");
        b.Property(x => x.Name).HasColumnName("DAY_NM").HasMaxLength(50);
        b.Property(x => x.Start).HasColumnName("START_TM");
        b.Property(x => x.End).HasColumnName("END_TM");
    }
}

internal class PlannedStopConfiguration : IEntityTypeConfiguration<PlannedStop>
{
    public void Configure(EntityTypeBuilder<PlannedStop> b)
    {
        b.ToTable("TB_PLANNED_STOP");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("STOP_ID");
        b.Property(x => x.From).HasColumnName("FROM_DT");
        b.Property(x => x.To).HasColumnName("TO_DT");
        b.Property(x => x.Equipment).HasColumnName("EQP_CD").HasMaxLength(30);
        b.Property(x => x.Reason).HasColumnName("REASON").HasMaxLength(50);
    }
}
