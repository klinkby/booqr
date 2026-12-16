using System.Globalization;

namespace Klinkby.Booqr.Infrastructure.Repositories;

[QueryFields("employeeid", "starttime", "endtime", "locationid", "bookingid")]
internal sealed partial class CalendarRepository(IConnectionProvider connectionProvider, TimeProvider timeProvider)
    : AuditRepository<CalendarEvent>(timeProvider), ICalendarRepository
{
    private const string TableName = "calendar";

    public async IAsyncEnumerable<CalendarEvent> GetRange(
        DateTime fromTime, DateTime toTime,
        IPageQuery pageQuery,
        bool available, bool booked,
        [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        IAsyncEnumerable<CalendarEvent> query = connection.QueryUnbufferedAsync<CalendarEvent>(
            $"""
             SELECT id,{CommaSeparated},created,modified
             FROM {TableName}
             WHERE ( starttime BETWEEN @fromTime AND @toTime OR endtime BETWEEN @fromTime AND @toTime )
               AND bookingid IS NULL
               AND ((@available AND bookingid is NULL) OR (@booked AND bookingid IS NOT NULL))
               AND deleted IS NULL
             ORDER BY starttime, id
             LIMIT @Num OFFSET @Start
             """, new { fromTime, toTime, pageQuery.Start, pageQuery.Num, available, booked });
        await foreach (CalendarEvent item in query.WithCancellation(cancellation))
        {
            yield return item;
        }
    }

    public async Task<CalendarEvent?> GetByBookingId(int bookingId, CancellationToken cancellation = default)
    {

        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return await connection.QuerySingleOrDefaultAsync<CalendarEvent>(
            $"""
              SELECT id,{CommaSeparated},created,modified,deleted
              FROM {TableName}
              WHERE deleted IS NULL AND bookingid=@Id
              """, new GetByIdParameters(bookingId));
    }

    public async Task<bool> HasFutureEvents(int employeeId, DateTime from, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return await connection.ExecuteScalarAsync<bool>(
            $"SELECT EXISTS(SELECT 1 FROM {TableName} WHERE employeeid=@employeeId AND deleted IS NULL AND endtime > @from)",
            new { employeeId, from });
    }

    public async Task<bool> HasFutureEntries(int userId, DateTime from, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return await connection.ExecuteScalarAsync<bool>(
            $"""
             SELECT EXISTS(SELECT 1
                           FROM {TableName}
                           WHERE employeeid = @userId AND deleted IS NULL AND endtime > @from)
                 OR EXISTS(SELECT 1
                           FROM bookings b
                           JOIN {TableName} c ON c.bookingid = b.id
                           WHERE b.customerid = @userId AND b.deleted IS NULL
                             AND c.deleted IS NULL AND c.endtime > @from)
             """,
            new { userId, from });
    }

    #region IRepository

    public async IAsyncEnumerable<CalendarEvent> GetAll(IPageQuery pageQuery,
        [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        IAsyncEnumerable<CalendarEvent> query =
            connection.QueryUnbufferedAsync<CalendarEvent>($"{GetAllQuery}", pageQuery);
        await foreach (CalendarEvent item in query.WithCancellation(cancellation))
        {
            yield return item;
        }
    }

    public async Task<CalendarEvent?> GetById(int id, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return await connection.QuerySingleOrDefaultAsync<CalendarEvent>($"{GetByIdQuery}", new GetByIdParameters(id));
    }

    public async Task<int> Add(CalendarEvent newItem, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        var result = await connection.ExecuteScalarAsync($"{InsertQuery}", WithCreated(newItem));
        Debug.Assert(result is int or long);
        return Convert.ToInt32(result, CultureInfo.InvariantCulture);
    }

    public async Task<bool> Update(CalendarEvent item, CancellationToken cancellation = default)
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
