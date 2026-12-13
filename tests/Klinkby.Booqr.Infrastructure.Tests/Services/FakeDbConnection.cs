using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace Klinkby.Booqr.Infrastructure.Tests.Services;

/// <summary>
///     In-memory <see cref="DbConnection" /> that records open/close calls and lets a test drive the
///     <see cref="ConnectionState" /> (e.g. <see cref="ConnectionState.Broken" />) without a database.
/// </summary>
internal sealed class FakeDbConnection(ConnectionState initialState) : DbConnection
{
    private ConnectionState _state = initialState;

    public List<string> Calls { get; } = [];

    public List<FakeDbTransaction> Transactions { get; } = [];

    public Exception? CommitFailure { get; init; }

    [AllowNull]
    public override string ConnectionString { get; set; } = string.Empty;

    public override string Database => string.Empty;

    public override string DataSource => string.Empty;

    public override string ServerVersion => string.Empty;

    public override ConnectionState State => _state;

    public override void ChangeDatabase(string databaseName) => throw new NotSupportedException("Not supported by the fake.");

    public override void Open()
    {
        Calls.Add("Open");
        _state = ConnectionState.Open;
    }

    public override void Close()
    {
        Calls.Add("Close");
        _state = ConnectionState.Closed;
    }

    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
    {
        FakeDbTransaction transaction = new(this, isolationLevel);
        Transactions.Add(transaction);
        return transaction;
    }

    protected override DbCommand CreateDbCommand() => throw new NotSupportedException("Not supported by the fake.");
}

/// <summary>
///     In-memory <see cref="DbTransaction" /> whose commit can be made to fail via
///     <see cref="FakeDbConnection.CommitFailure" />.
/// </summary>
internal sealed class FakeDbTransaction(FakeDbConnection connection, IsolationLevel isolationLevel) : DbTransaction
{
    public bool RolledBack { get; private set; }

    protected override System.Data.Common.DbConnection? DbConnection => connection;

    public override IsolationLevel IsolationLevel => isolationLevel;

    public override void Commit()
    {
        if (connection.CommitFailure is { } failure)
        {
            throw failure;
        }
    }

    public override void Rollback() => RolledBack = true;
}
