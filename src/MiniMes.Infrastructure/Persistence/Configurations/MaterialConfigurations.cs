using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniMes.Core.Items;
using MiniMes.Core.Materials;

namespace MiniMes.Infrastructure.Persistence.Configurations;

internal class BomLineConfiguration : IEntityTypeConfiguration<BomLine>
{
    public void Configure(EntityTypeBuilder<BomLine> b)
    {
        b.ToTable("TB_BOM");
        b.HasKey(x => new { x.ParentCode, x.OpSeq, x.ChildCode });
        b.Property(x => x.ParentCode).HasColumnName("PARENT_ITEM_CD").HasMaxLength(30);
        b.Property(x => x.OpSeq).HasColumnName("OP_SEQ");
        b.Property(x => x.ChildCode).HasColumnName("CHILD_ITEM_CD").HasMaxLength(30);
        b.Property(x => x.QtyPer).HasColumnName("QTY_PER")
            .IsConcurrencyToken();   // 두 사람이 같은 줄을 동시에 고쳐도 한쪽만 저장되도록 (EP19)

        b.HasOne<Item>().WithMany().HasForeignKey(x => x.ParentCode).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Item>().WithMany().HasForeignKey(x => x.ChildCode).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class MaterialLotConfiguration : IEntityTypeConfiguration<MaterialLot>
{
    public void Configure(EntityTypeBuilder<MaterialLot> b)
    {
        b.ToTable("TB_MATERIAL_LOT");
        b.HasKey(x => x.MaterialLotId);
        b.Property(x => x.MaterialLotId).HasColumnName("MAT_LOT_ID").HasMaxLength(30);
        b.Property(x => x.ItemCode).HasColumnName("ITEM_CD").HasMaxLength(30);
        b.Property(x => x.SupplierLot).HasColumnName("SUPPLIER_LOT").HasMaxLength(50);
        b.Property(x => x.ReceivedQty).HasColumnName("RECEIVED_QTY");
        b.Property(x => x.ReceivedOn).HasColumnName("RECEIVED_DATE");   // 입고일 (EP20)
        b.Property(x => x.ReceivedAt).HasColumnName("RECEIVED_DT");     // 등록 시각
        b.Property(x => x.RemainingQty).HasColumnName("REMAIN_QTY")
            .IsConcurrencyToken();   // 두 라인이 같은 원자재 Lot 을 동시에 써도 잔량이 맞도록

        b.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemCode).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.ItemCode);
    }
}

internal class LotMaterialConfiguration : IEntityTypeConfiguration<LotMaterial>
{
    public void Configure(EntityTypeBuilder<LotMaterial> b)
    {
        b.ToTable("TB_LOT_MATERIAL");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("LOT_MAT_ID");
        b.Property(x => x.LotId).HasColumnName("LOT_ID").HasMaxLength(30);
        b.Property(x => x.OpSeq).HasColumnName("OP_SEQ");
        b.Property(x => x.MaterialLotId).HasColumnName("MAT_LOT_ID").HasMaxLength(30);
        b.Property(x => x.ItemCode).HasColumnName("ITEM_CD").HasMaxLength(30);
        b.Property(x => x.Qty).HasColumnName("QTY");

        b.HasOne<MaterialLot>().WithMany().HasForeignKey(x => x.MaterialLotId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.MaterialLotId);                  // 정방향 추적: 원자재 → 제품
        b.HasIndex(x => new { x.LotId, x.OpSeq, x.MaterialLotId }).IsUnique();
    }
}
