using System.Data.Common;
using Klinkby.Booqr.Infrastructure.Services;
using Microsoft.Extensions.Configuration;

namespace Klinkby.Booqr.Infrastructure.Tests.Services;

public sealed class TenantDataSourceServiceCollectionExtensionsTests
{
    [Fact]
    public async Task GIVEN_NoTenantResolved_WHEN_ResolvingScopedConnection_THEN_Throws()
    {
        ServiceCollection services = new();
        services.AddTenantDataSources(new ConfigurationBuilder().Build());
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredKeyedService<DbConnection>(nameof(ConnectionProvider)));

        Assert.Contains("no tenant was resolved", ex.Message, StringComparison.Ordinal);
    }
}
