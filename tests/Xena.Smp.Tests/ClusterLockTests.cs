using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xena.Smp.Data;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class ClusterLockTests
{
    [TestMethod]
    public async Task Acquire_WaitsLongerThanTheCommandTimeout()
    {
        await using var database = await TestDatabase.CreateAsync(initialize: false);
        var connectionString = new NpgsqlConnectionStringBuilder(database.ConnectionString) { CommandTimeout = 1 }.ConnectionString;
        await using var services = new ServiceCollection().AddSmpData(connectionString).BuildServiceProvider();
        var factory = services.GetRequiredService<IDbContextFactory<SmpDbContext>>();
        const long key = 0x58534D50FF;
        var first = await SmpClusterLock.AcquireAsync(factory, key);
        Assert.IsNull(await SmpClusterLock.TryAcquireAsync(factory, key));
        var second = SmpClusterLock.AcquireAsync(factory, key);
        await Task.Delay(2500);
        Assert.IsFalse(second.IsCompleted);
        await first.DisposeAsync();
        await using var taken = await second;
    }
}
