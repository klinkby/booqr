using System.Globalization;

namespace Klinkby.Booqr.Infrastructure.Repositories;

[QueryFields("customerid", "serviceid", "notes")]
internal sealed partial class BookingRepository(IConnectionProvider connectionProvider, TimeProvider timeProvider)
    : AuditRepository<Booking>(timeProvider), IBookingRepository
{
    private const string TableName = "bookings";

    #region IRepository

    public async IAsyncEnumerable<Booking> GetAll(IPageQuery pageQuery,
        [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        IAsyncEnumerable<Booking> query =
            connection.QueryUnbufferedAsync<Booking>($"{GetAllQuery}", pageQuery);
        await foreach (Booking item in query.WithCancellation(cancellation))
        {
            yield return item;
        }
    }

    public async Task<Booking?> GetById(int id, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return await connection.QuerySingleOrDefaultAsync<Booking>($"{GetByIdQuery}", new GetByIdParameters(id));
    }

    public async Task<int> Add(Booking newItem, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        var result = await connection.ExecuteScalarAsync($"{InsertQuery}", WithCreated(newItem));
        Debug.Assert(result is int or long);
        return Convert.ToInt32(result, CultureInfo.InvariantCulture);
    }

    public async Task<bool> Update(Booking item, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return 1 == await connection.ExecuteAsync($"{UpdateQuery}", WithModified(item));
    }

    public async Task<bool> Delete(int id, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return 1 == await connection.ExecuteAsync($"{DeleteQuery}", new DeleteParameters(id, new DateTimeOffset(Now)));
    }

    public async Task<bool> Undelete(int id, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return 1 == await connection.ExecuteAsync($"{UndeleteQuery}", new UndeleteParameters(id));
    }

    #endregion
}
