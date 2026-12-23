using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sacco.Domain.Common;
using Sacco.Domain.Organisation;
using Sacco.Domain.Tenancy;

namespace Sacco.Infrastructure.Persistence.Configurations;

internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.ToTable("branches");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.Code).HasMaxLength(20).IsRequired();
        builder.HasIndex(b => new { b.TenantId, b.Code }).IsUnique();
        builder.Property(b => b.NameEn).HasMaxLength(100).IsRequired();
        builder.Property(b => b.NameAm).HasMaxLength(100).IsRequired();
        builder.Property(b => b.Status).HasConversion(new UpperSnakeEnumConverter<RecordStatus>()).HasMaxLength(20).IsRequired();
        builder.Property(b => b.Version).IsConcurrencyToken();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(b => b.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
