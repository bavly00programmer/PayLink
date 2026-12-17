using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;

public sealed class FeesAndCommissionsDbContextFactory : IDesignTimeDbContextFactory<FeesAndCommissionsDbContext>
{
    public FeesAndCommissionsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<FeesAndCommissionsDbContext>()
            .UseSqlServer("Server=localhost,1433;Database=PayLink;Integrated Security=True;TrustServerCertificate=True")
            .Options;
        return new FeesAndCommissionsDbContext(options);
    }
}
