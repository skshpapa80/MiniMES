using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniMes.Core.Quality;

namespace MiniMes.Infrastructure.Persistence.Configurations;

internal class DefectCodeConfiguration : IEntityTypeConfiguration<DefectCode>
{
    public void Configure(EntityTypeBuilder<DefectCode> b)
    {
        b.ToTable("TB_DEFECT_CODE");
        b.HasKey(x => x.Code);
        b.Property(x => x.Code).HasColumnName("DEFECT_CD").HasMaxLength(20);
        b.Property(x => x.Name).HasColumnName("DEFECT_NM").HasMaxLength(50);
        b.Property(x => x.IsActive).HasColumnName("USE_YN");
    }
}

internal class LotDefectConfiguration : IEntityTypeConfiguration<LotDefect>
{
    public void Configure(EntityTypeBuilder<LotDefect> b)
    {
        b.ToTable("TB_LOT_DEFECT");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("LOT_DEFECT_ID");
        b.Property(x => x.LotId).HasColumnName("LOT_ID").HasMaxLength(30);
        b.Property(x => x.OpSeq).HasColumnName("OP_SEQ");
        b.Property(x => x.DefectCode).HasColumnName("DEFECT_CD").HasMaxLength(20);
        b.Property(x => x.Qty).HasColumnName("QTY");

        // 기록이 가리키는 불량 코드는 지울 수 없다 (사용 중지만)
        b.HasOne<DefectCode>().WithMany().HasForeignKey(x => x.DefectCode).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.LotId, x.OpSeq, x.DefectCode }).IsUnique();
        b.HasIndex(x => x.DefectCode);
    }
}
