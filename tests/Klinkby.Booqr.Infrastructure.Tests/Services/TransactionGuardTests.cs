using System.Data;
using System.Data.Common;
using System.Diagnostics;
using Klinkby.Booqr.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Klinkby.Booqr.Infrastructure.Tests.Services;

/// <summary>Serialises tests that swap the process-wide trace listeners.</summary>
[CollectionDefinition(nameof(TraceListenerGroup), DisableParallelization = true)]
public sealed class TraceListenerGroup;

/// <summary>
///     Transaction misuse guards call <see cref="Debug.Fail(string)" />, which aborts the process in Debug builds.
///     These tests remove the trace listeners (which Debug.Fail routes through) so the guards' Release behaviour can be asserted.
/// </summary>
[Collection(nameof(TraceListenerGroup))]
public sealed class TransactionGuardTests : IAsyncDisposable
{
    private readonly FakeDbConnection _connection = new(ConnectionState.Closed);
    private readonly ServiceProvider _services;
    private readonly ConnectionProvider _provider;
    private readonly TraceListener[] _listeners;

    public TransactionGuardTests()
    {
        _listeners = [.. Trace.Listeners.Cast<TraceListener>()];
        Trace.Listeners.Clear();
        _services = new ServiceCollection()
            .AddKeyedSingleton(nameof(ConnectionProvider), (DbConnection)_connection)
            .BuildServiceProvider();
        _provider = new ConnectionProvider(_services);
    }

    public async ValueTask DisposeAsync()
    {
        Trace.Listeners.AddRange(_listeners);
        await _provider.DisposeAsync();
        await _services.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task GIVEN_NoTransaction_WHEN_Commit_THEN_Throws()
    {
        await using Transaction sut = new(_provider, NullLogger<Transaction>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.Commit(TestContext.Current.CancellationToken).AsTask());
    }

    [Fact]
    public async Task GIVEN_NoTransaction_WHEN_Rollback_THEN_Throws()
    {
        await using Transaction sut = new(_provider, NullLogger<Transaction>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.Rollback(TestContext.Current.CancellationToken).AsTask());
    }

    [Fact]
    public async Task GIVEN_TransactionStarted_WHEN_BeginAgain_THEN_StartsNewTransaction()
    {
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        await using Transaction sut = new(_provider, NullLogger<Transaction>.Instance);
        await sut.Begin(cancellation);

        await sut.Begin(cancellation);

        Assert.Equal(2, _connection.Transactions.Count);
        await sut.Rollback(cancellation);
        Assert.True(_connection.Transactions[1].RolledBack);
    }
}
