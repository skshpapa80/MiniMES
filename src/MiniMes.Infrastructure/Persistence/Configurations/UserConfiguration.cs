using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniMes.Core.Users;

namespace MiniMes.Infrastructure.Persistence.Configurations;

internal class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("TB_USER");
        b.HasKey(x => x.UserId);
        b.Property(x => x.UserId).HasColumnName("USER_ID").HasMaxLength(30);
        b.Property(x => x.UserName).HasColumnName("USER_NM").HasMaxLength(50);
        b.Property(x => x.Role).HasColumnName("ROLE").HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.PasswordHash).HasColumnName("PWD_HASH").HasMaxLength(200);
        b.Property(x => x.Stamp).HasColumnName("STAMP").HasMaxLength(32).IsConcurrencyToken();
        b.Property(x => x.IsActive).HasColumnName("IS_ACTIVE");
        b.Property(x => x.FailedCount).HasColumnName("FAIL_CNT").IsConcurrencyToken();   // 동시 시도도 모두 센다
        b.Property(x => x.LockedUntil).HasColumnName("LOCKED_UNTIL").IsConcurrencyToken();
    }
}
