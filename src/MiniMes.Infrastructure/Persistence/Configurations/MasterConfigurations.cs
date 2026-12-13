using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniMes.Core.Items;
using MiniMes.Core.Routes;

namespace MiniMes.Infrastructure.Persistence.Configurations;

internal class ItemConfiguration : IEntityTypeConfiguration<Item>
{
    public void Configure(EntityTypeBuilder<Item> b)
    {
        b.ToTable("TB_ITEM_MST");
        b.HasKey(x => x.ItemCode);
        b.Property(x => x.ItemCode).HasColumnName("ITEM_CD").HasMaxLength(30);
        b.Property(x => x.ItemName).HasColumnName("ITEM_NM").HasMaxLength(100);
        b.Property(x => x.Spec).HasColumnName("SPEC").HasMaxLength(200);
        b.Property(x => x.ItemType).HasColumnName("ITEM_TYPE").HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Unit).HasColumnName("UNIT").HasMaxLength(10);
        b.Property(x => x.RouteCode).HasColumnName("ROUTE_CD").HasMaxLength(30);
        b.Property(x => x.IsActive).HasColumnName("IS_ACTIVE");
    }
}

internal class RouteStepConfiguration : IEntityTypeConfiguration<RouteStep>
{
    public void Configure(EntityTypeBuilder<RouteStep> b)
    {
        b.ToTable("TB_ROUTE_MST");
        b.HasKey(x => new { x.RouteCode, x.OpSeq });   // 복합 키
        b.Property(x => x.RouteCode).HasColumnName("ROUTE_CD").HasMaxLength(30);
        b.Property(x => x.OpSeq).HasColumnName("OP_SEQ");
        b.Property(x => x.OpCode).HasColumnName("OP_CD").HasMaxLength(20);
        b.Property(x => x.OpName).HasColumnName("OP_NM").HasMaxLength(100);
        b.Property(x => x.EquipmentCode).HasColumnName("EQP_CD").HasMaxLength(30);
        b.Property(x => x.IsInspection).HasColumnName("IS_INSPECTION");
        b.Property(x => x.StdSeconds).HasColumnName("STD_SEC");
    }
}
