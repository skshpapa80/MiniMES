using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniMes.Core.Items;
using MiniMes.Core.Lots;
using MiniMes.Core.WorkOrders;

namespace MiniMes.Infrastructure.Persistence.Configurations;

internal class WorkOrderConfiguration : IEntityTypeConfiguration<WorkOrder>
{
    public void Configure(EntityTypeBuilder<WorkOrder> b)
    {
        b.ToTable("TB_WORK_ORDER");
        b.HasKey(x => x.OrderNo);
        b.Property(x => x.OrderNo).HasColumnName("ORDER_NO").HasMaxLength(30);
        b.Property(x => x.ItemCode).HasColumnName("ITEM_CD").HasMaxLength(30);
        b.Property(x => x.GoalQty).HasColumnName("GOAL_QTY");
        b.Property(x => x.State).HasColumnName("STATE_FLAG").HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.GoodQty).HasColumnName("GOOD_QTY");
        b.Property(x => x.DefectQty).HasColumnName("DEFECT_QTY");
        b.Property(x => x.StartedAt).HasColumnName("START_DT");
        b.Property(x => x.CompletedAt).HasColumnName("COMPLETE_DT");

        b.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemCode).OnDelete(DeleteBehavior.Restrict);

        // 읽은 뒤 다른 단말이 먼저 바꿨다면 저장을 거부한다.
        b.Property(x => x.State).IsConcurrencyToken();
        b.Property(x => x.GoodQty).IsConcurrencyToken();
        b.Property(x => x.DefectQty).IsConcurrencyToken();
        b.Property(x => x.Version).HasColumnName("VERSION").IsConcurrencyToken();
    }
}

internal class LotConfiguration : IEntityTypeConfiguration<Lot>
{
    public void Configure(EntityTypeBuilder<Lot> b)
    {
        b.ToTable("TB_LOT");
        b.HasKey(x => x.LotId);
        b.Property(x => x.LotId).HasColumnName("LOT_ID").HasMaxLength(30);
        b.Property(x => x.OrderNo).HasColumnName("ORDER_NO").HasMaxLength(30);
        b.Property(x => x.ItemCode).HasColumnName("ITEM_CD").HasMaxLength(30);
        b.Property(x => x.Qty).HasColumnName("QTY");
        b.Property(x => x.Status).HasColumnName("STATUS").HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.CurrentOpSeq).HasColumnName("CUR_OP_SEQ");

        b.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.OrderNo).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemCode).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Histories).WithOne().HasForeignKey(h => h.LotId).OnDelete(DeleteBehavior.Restrict);

        // Histories 는 읽기 전용이므로 EF 는 _histories 필드에 직접 채운다.
        b.Navigation(x => x.Histories).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasMany(x => x.Materials).WithOne().HasForeignKey(m => m.LotId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Materials).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasMany(x => x.Defects).WithOne().HasForeignKey(d => d.LotId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Defects).UsePropertyAccessMode(PropertyAccessMode.Field);

        b.Property(x => x.Status).IsConcurrencyToken();
        b.Property(x => x.CurrentOpSeq).IsConcurrencyToken();
        b.Property(x => x.Qty).IsConcurrencyToken();
    }
}

internal class LotHistoryConfiguration : IEntityTypeConfiguration<LotHistory>
{
    public void Configure(EntityTypeBuilder<LotHistory> b)
    {
        b.ToTable("TB_LOT_HISTORY");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.LotId, x.OpSeq }).IsUnique();   // 같은 공정 중복 투입 방지
        b.Property(x => x.Id).HasColumnName("HIST_ID");
        b.Property(x => x.LotId).HasColumnName("LOT_ID").HasMaxLength(30);
        b.Property(x => x.OpSeq).HasColumnName("OP_SEQ");
        b.Property(x => x.StepCode).HasColumnName("STEP_CD").HasMaxLength(20);
        b.Property(x => x.EquipmentCode).HasColumnName("EQP_CD").HasMaxLength(30);
        b.Property(x => x.LineCode).HasColumnName("LINE_CD").HasMaxLength(3);
        b.Property(x => x.TrackInDt).HasColumnName("TRACK_IN_DT");
        b.Property(x => x.TrackOutDt).HasColumnName("TRACK_OUT_DT");
        b.Property(x => x.GoodQty).HasColumnName("GOOD_QTY");
        b.Property(x => x.DefectQty).HasColumnName("DEFECT_QTY");
        b.Property(x => x.TrackInUser).HasColumnName("TRACK_IN_USER").HasMaxLength(30);
        b.Property(x => x.TrackOutUser).HasColumnName("TRACK_OUT_USER").HasMaxLength(30);
    }
}
