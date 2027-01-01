using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniMes.Core.Labels;

namespace MiniMes.Infrastructure.Persistence.Configurations;

internal class LabelIssueConfiguration : IEntityTypeConfiguration<LabelIssue>
{
    public void Configure(EntityTypeBuilder<LabelIssue> b)
    {
        b.ToTable("TB_LABEL_ISSUE");
        b.HasKey(x => new { x.Code, x.IssueNo });   // 같은 번호의 "첫 발행" 은 하나뿐이다
        b.Property(x => x.Code).HasColumnName("LABEL_CD").HasMaxLength(30);   // 제품 Lot 과 원자재 Lot 이 섞여 외래 키는 없다
        b.Property(x => x.IssueNo).HasColumnName("ISSUE_NO").ValueGeneratedNever();
        b.Property(x => x.Reason).HasColumnName("REASON").HasMaxLength(LabelIssue.MaxReason);
        b.Property(x => x.IssuedAt).HasColumnName("ISSUED_DT");
        b.Property(x => x.IssuedBy).HasColumnName("ISSUED_BY").HasMaxLength(30);
    }
}
