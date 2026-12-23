using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sacco.Domain.Tenancy;

namespace Sacco.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("tenants");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Code).HasMaxLength(20).IsRequired();
        builder.HasIndex(t => t.Code).IsUnique();
        builder.Property(t => t.LegalName).HasMaxLength(200).IsRequired();
        builder.Property(t => t.DisplayNameEn).HasMaxLength(100).IsRequired();
        builder.Property(t => t.DisplayNameAm).HasMaxLength(100).IsRequired();
        builder.Property(t => t.Status).HasConversion(new UpperSnakeEnumConverter<TenantStatus>()).HasMaxLength(20).IsRequired();
    }
}
