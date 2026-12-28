namespace Klinkby.Booqr.Infrastructure.Repositories;

internal sealed class StatisticsRepository(IConnectionProvider connectionProvider) : IStatisticsRepository
{
    public async Task<TodayStatistics> GetToday(DateTime todayFrom, DateTime todayTo,
        CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return await connection.QuerySingleAsync<TodayStatistics>(
            $"""
             SELECT
               (SELECT count(*)::int FROM bookings b
                 WHERE b.created >= @todayFrom AND b.created < @todayTo AND b.deleted IS NULL
                   AND NOT EXISTS (SELECT 1 FROM bookings o
                                    WHERE o.customerid = b.customerid AND o.serviceid = b.serviceid
                                      AND o.created < @todayFrom
                                      AND o.deleted >= b.created AND o.deleted < b.created + interval '1 minute')) AS bookings,
               (SELECT count(*)::int FROM users
                 WHERE created >= @todayFrom AND created < @todayTo AND deleted IS NULL) AS contacts
             """,
            new { todayFrom, todayTo });
    }
}
