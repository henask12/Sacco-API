using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Sacco.Infrastructure.Persistence;

/// <summary>For <c>dotnet ef</c>: migrations run as sacco_owner (SACCO_OWNER_CONNECTION); adding a migration needs no database.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<SaccoDbContext>
{
    /// <inheritdoc />
    public SaccoDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("SACCO_OWNER_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=sacco_dev;Username=sacco_owner";
        return new SaccoDbContext(new DbContextOptionsBuilder<SaccoDbContext>().UseSacco(connection).Options, new TenantContext());
    }
}
