using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniMes.Core.Audit;

namespace MiniMes.Infrastructure.Persistence.Configurations;

internal class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("TB_AUDIT_LOG");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("LOG_ID");
        b.Property(x => x.At).HasColumnName("LOG_DT");
        b.Property(x => x.UserId).HasColumnName("USER_ID").HasMaxLength(30);   // (server) 도 있어 외래 키는 두지 않는다
        b.Property(x => x.Action).HasColumnName("ACTION").HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Target).HasColumnName("TARGET").HasMaxLength(100);
        b.Property(x => x.Detail).HasColumnName("DETAIL").HasMaxLength(AuditLog.MaxDetail);

        b.HasIndex(x => x.At);                       // 날짜로 조회
        b.HasIndex(x => new { x.UserId, x.At });     // 사람별로 조회
    }
}
