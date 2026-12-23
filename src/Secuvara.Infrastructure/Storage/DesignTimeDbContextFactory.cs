using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Secuvara.Infrastructure.Storage;

/// <summary>Used by <c>dotnet ef</c> to create migrations.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<SecuvaraDbContext>
{
    public SecuvaraDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SecuvaraDbContext>().UseSqlite("Data Source=:memory:").Options);
}
