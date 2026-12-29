using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MarketingAgent.Api.Infrastructure;

public sealed class StoreFactory : IDesignTimeDbContextFactory<Store>
{
    public Store CreateDbContext(string[] args)
    {
        SqliteProvider.Initialize();
        return new Store(new DbContextOptionsBuilder<Store>().UseSqlite("Data Source=marketingagent.sqlite").Options);
    }
}
