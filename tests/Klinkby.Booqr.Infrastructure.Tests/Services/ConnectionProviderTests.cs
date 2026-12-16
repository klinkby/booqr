using System.Data;
using System.Data.Common;
using Klinkby.Booqr.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Klinkby.Booqr.Infrastructure.Tests.Services;

public sealed class ConnectionProviderTests
{
    [Fact]
    public async Task GIVEN_BrokenConnection_WHEN_GetConnection_THEN_ClosesAndReopensSameInstance()
    {
        await using FakeDbConnection connection = new(ConnectionState.Broken);
        await using ServiceProvider services = CreateServices(connection);
        await using ConnectionProvider sut = new(services);

        DbConnection actual = await sut.GetConnection(TestContext.Current.CancellationToken);

        Assert.Same(connection, actual);
        Assert.Equal(ConnectionState.Open, actual.State);
        string[] expectedCalls = ["Close", "Open"];
        Assert.Equal(expectedCalls, connection.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task GIVEN_OpenConnection_WHEN_Disposed_THEN_ConnectionIsClosed()
    {
        await using FakeDbConnection connection = new(ConnectionState.Closed);
        await using ServiceProvider services = CreateServices(connection);
        ConnectionProvider sut = new(services);
        DbConnection opened = await sut.GetConnection(TestContext.Current.CancellationToken);
        Assert.Equal(ConnectionState.Open, opened.State);

        await sut.DisposeAsync();

        Assert.Equal(ConnectionState.Closed, connection.State);
        Assert.Contains("Close", connection.Calls, StringComparer.Ordinal);
    }

    private static ServiceProvider CreateServices(DbConnection connection) =>
        new ServiceCollection()
            .AddKeyedSingleton(nameof(ConnectionProvider), connection)
            .BuildServiceProvider();
}
