using System.Data;
using System.Data.Common;
using Klinkby.Booqr.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Klinkby.Booqr.Infrastructure.Tests.Services;

public sealed class TransactionTests
{
    [Fact]
    public async Task GIVEN_CommitFails_WHEN_Commit_THEN_RollsBackAndRethrowsOriginalException()
    {
        InvalidOperationException failure = new("commit failed");
        await using FakeDbConnection connection = new(ConnectionState.Closed) { CommitFailure = failure };
        await using ServiceProvider services = new ServiceCollection()
            .AddKeyedSingleton(nameof(ConnectionProvider), (DbConnection)connection)
            .BuildServiceProvider();
        await using ConnectionProvider provider = new(services);
        await using Transaction sut = new(provider, NullLogger<Transaction>.Instance);
        CancellationToken cancellation = TestContext.Current.CancellationToken;

        await sut.Begin(cancellation);
        InvalidOperationException thrown =
            await Assert.ThrowsAsync<InvalidOperationException>(() => sut.Commit(cancellation).AsTask());

        Assert.Same(failure, thrown);
        FakeDbTransaction transaction = Assert.Single(connection.Transactions);
        Assert.True(transaction.RolledBack);

        // Cleanup cleared the transaction, so a new one can begin (a stale handle would trip Debug.Fail).
        await sut.Begin(cancellation);
        await sut.Rollback(cancellation);
        Assert.Equal(2, connection.Transactions.Count);
    }
}
