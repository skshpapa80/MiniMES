using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniMes.Core.Equipments;

namespace MiniMes.Infrastructure.Persistence.Configurations;

internal class LineConfiguration : IEntityTypeConfiguration<Line>
{
    public void Configure(EntityTypeBuilder<Line> b)
    {
        b.ToTable("TB_LINE");
        b.HasKey(x => x.Code);
        b.Property(x => x.Code).HasColumnName("LINE_CD").HasMaxLength(3);
        b.Property(x => x.Name).HasColumnName("LINE_NM").HasMaxLength(50);
        b.Property(x => x.IsActive).HasColumnName("IS_ACTIVE");
    }
}

internal class EquipmentConfiguration : IEntityTypeConfiguration<Equipment>
{
    public void Configure(EntityTypeBuilder<Equipment> b)
    {
        b.ToTable("TB_EQUIPMENT");
        b.HasKey(x => x.Code);
        b.Property(x => x.Code).HasColumnName("EQP_CD").HasMaxLength(30);
        b.Property(x => x.Name).HasColumnName("EQP_NM").HasMaxLength(50);
        b.Property(x => x.LineCode).HasColumnName("LINE_CD").HasMaxLength(3);
        b.HasOne<Line>().WithMany().HasForeignKey(x => x.LineCode).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.KeyHash).HasColumnName("KEY_HASH").HasMaxLength(200);
        b.Property(x => x.Stamp).HasColumnName("STAMP").HasMaxLength(32);
        b.Property(x => x.IsActive).HasColumnName("IS_ACTIVE");
        b.Property(x => x.Fault).HasColumnName("FAULT").HasMaxLength(200);
        b.Property(x => x.FaultSince).HasColumnName("FAULT_DT");
    }
}

internal class EquipmentEventConfiguration : IEntityTypeConfiguration<EquipmentEvent>
{
    public void Configure(EntityTypeBuilder<EquipmentEvent> b)
    {
        b.ToTable("TB_EQUIPMENT_EVENT");
        b.HasKey(x => new { x.EquipmentCode, x.MessageId });   // 같은 메시지가 두 번 들어올 수 없다
        b.Property(x => x.EquipmentCode).HasColumnName("EQP_CD").HasMaxLength(30);
        b.Property(x => x.MessageId).HasColumnName("MESSAGE_ID");
        b.Property(x => x.Type).HasColumnName("EVENT_TYPE").HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.At).HasColumnName("EVENT_DT");
        b.Property(x => x.ReceivedAt).HasColumnName("RECEIVED_DT");
        b.Property(x => x.LotId).HasColumnName("LOT_ID").HasMaxLength(30);
        b.Property(x => x.Detail).HasColumnName("DETAIL").HasMaxLength(200);
        b.Property(x => x.Error).HasColumnName("ERROR").HasMaxLength(200);
        b.HasIndex(x => x.ReceivedAt);
    }
}
