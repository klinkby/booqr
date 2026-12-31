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

    public async Task<TodayOverview> GetTodayOverview(DateTime now, DateTime todayFrom, DateTime todayTo,
        CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return await connection.QuerySingleAsync<TodayOverview>(
            $"""
             SELECT (count(*) FILTER (WHERE bookingid IS NOT NULL AND starttime >= @todayFrom))::int AS appointments,
                    (COALESCE(sum(EXTRACT(epoch FROM LEAST(endtime, @todayTo) - GREATEST(starttime, @todayFrom)))
                              FILTER (WHERE bookingid IS NOT NULL), 0) / 60)::int AS bookedminutes,
                    (COALESCE(sum(EXTRACT(epoch FROM LEAST(endtime, @todayTo) - GREATEST(starttime, @now)))
                              FILTER (WHERE bookingid IS NULL AND endtime > @now), 0) / 60)::int AS remainingfreeminutes
             FROM calendar
             WHERE deleted IS NULL
               AND starttime >= @todayFrom - interval '7 days'
               AND starttime < @todayTo
               AND endtime > @todayFrom
             """,
            new { now, todayFrom, todayTo });
    }

    public async Task<IReadOnlyList<BookedTimeOverview>> GetBookedTimeNext7Days(DateTime now, DateTime next7To,
        CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        IEnumerable<BookedTimeOverview> rows = await connection.QueryAsync<BookedTimeOverview>(
            $"""
             SELECT employeeid,
                    (COALESCE(sum(minutes) FILTER (WHERE bookingid IS NOT NULL), 0))::int AS bookedminutes,
                    sum(minutes)::int AS openedminutes
             FROM (SELECT employeeid, bookingid,
                          EXTRACT(epoch FROM LEAST(endtime, @next7To) - GREATEST(starttime, @now)) / 60 AS minutes
                   FROM calendar
                   WHERE deleted IS NULL
                     AND starttime >= @now - interval '7 days'
                     AND starttime < @next7To
                     AND endtime > @now) c
             GROUP BY employeeid
             ORDER BY employeeid
             """,
            new { now, next7To });
        return rows.AsList();
    }

    public async Task<IReadOnlyList<WeekTotals>> GetWeeklyOverview(DateTime weeksFrom, DateTime weeksTo, DateTime now, string zone,
        CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        IEnumerable<WeekTotals> rows = await connection.QueryAsync<WeekTotals>(
            $"""
             SELECT w.weekstart,
                    COALESCE(c.appointments, 0) AS appointments, COALESCE(c.upcoming, 0) AS upcoming,
                    COALESCE(c.bookedminutes, 0) AS bookedminutes, COALESCE(c.freeminutes, 0) AS freeminutes
             FROM generate_series(@weeksFrom, @weeksTo - interval '1 day', interval '1 week', @zone) AS w(weekstart)
             LEFT JOIN (SELECT date_trunc('week', starttime, @zone) AS weekstart,
                               count(bookingid)::int AS appointments,
                               (count(bookingid) FILTER (WHERE starttime >= @now))::int AS upcoming,
                               (COALESCE(sum(EXTRACT(epoch FROM endtime - starttime)) FILTER (WHERE bookingid IS NOT NULL), 0) / 60)::int AS bookedminutes,
                               (COALESCE(sum(EXTRACT(epoch FROM endtime - starttime)) FILTER (WHERE bookingid IS NULL), 0) / 60)::int AS freeminutes
                        FROM calendar
                        WHERE deleted IS NULL
                          AND starttime >= @weeksFrom AND starttime < @weeksTo
                        GROUP BY 1) c ON c.weekstart = w.weekstart
             ORDER BY w.weekstart
             """,
            new { weeksFrom, weeksTo, now, zone });
        return rows.AsList();
    }

    public async Task<IReadOnlyList<NextAvailableOverview>> GetNextAvailable(DateTime now, DateTime horizonTo,
        CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        // The slot rounding mirrors BookingAvailability.nextGridTimeMs in booqr-app:
        // round up to the next quarter of an hour, never into the past. If one changes, the other must follow.
        IEnumerable<NextAvailableOverview> rows = await connection.QueryAsync<NextAvailableOverview>(
            $"""
             WITH free AS MATERIALIZED (
                 SELECT c.employeeid, c.endtime,
                        date_bin('15 minutes',
                                 GREATEST(c.starttime, @now) + interval '15 minutes' - interval '1 microsecond',
                                 timestamptz 'epoch') AS slot
                 FROM calendar c
                 JOIN locations l ON l.id = c.locationid AND l.deleted IS NULL
                 WHERE c.deleted IS NULL
                   AND c.bookingid IS NULL
                   AND c.starttime >= @now - interval '7 days'
                   AND c.starttime <= @horizonTo
                   AND c.endtime > @now),
             staff AS (
                 SELECT es.serviceid, es.employeeid
                 FROM employeeservices es
                 JOIN users e ON e.id = es.employeeid
                 WHERE e.deleted IS NULL
                   AND e.role IN ('Employee', 'Admin'))
             SELECT s.id AS serviceid,
                    min(f.slot) AS nextstart
             FROM services s
             LEFT JOIN staff st ON st.serviceid = s.id
             LEFT JOIN free f ON f.employeeid = st.employeeid
                             AND s.duration > interval '0'
                             AND f.slot + s.duration <= f.endtime
             WHERE s.deleted IS NULL
             GROUP BY s.id, s.name
             ORDER BY s.name, s.id
             """,
            new { now, horizonTo });
        return rows.AsList();
    }

    public async Task<IReadOnlyList<FreedSlotOverview>> GetFreedSlots(DateTime now, DateTime freedTo,
        CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        // Deleted services are filtered after the limit, so bookings is read for at most 20 rows;
        // the list may then be shorter than 20.
        IEnumerable<FreedSlotOverview> rows = await connection.QueryAsync<FreedSlotOverview>(
            $"""
             WITH free AS MATERIALIZED (
                 SELECT c.employeeid, c.locationid, c.starttime, c.endtime
                 FROM calendar c
                 JOIN locations l ON l.id = c.locationid AND l.deleted IS NULL
                 WHERE c.deleted IS NULL AND c.bookingid IS NULL
                   AND c.starttime >= @now - interval '7 days' AND c.starttime < @freedTo AND c.endtime > @now),
             freed AS MATERIALIZED (
                 SELECT DISTINCT ON (starttime, employeeid, endtime) starttime, endtime, employeeid, locationid, bookingid
                 FROM calendar
                 WHERE starttime > @now AND starttime < @freedTo
                   AND deleted IS NOT NULL AND bookingid IS NOT NULL
                 ORDER BY starttime, employeeid, endtime, deleted DESC),
             top AS MATERIALIZED (
                 SELECT x.* FROM freed x
                 WHERE EXISTS (SELECT 1 FROM free v
                               WHERE v.employeeid = x.employeeid AND v.locationid = x.locationid
                                 AND v.starttime <= x.starttime AND v.endtime >= x.endtime)
                 ORDER BY x.starttime, x.employeeid, x.endtime
                 LIMIT 20)
             SELECT t.starttime, t.endtime, t.employeeid, t.locationid, b.serviceid
             FROM top t
             JOIN bookings b ON b.id = t.bookingid
             JOIN services s ON s.id = b.serviceid AND s.deleted IS NULL
             ORDER BY t.starttime, t.employeeid, t.endtime
             """,
            new { now, freedTo });
        return rows.AsList();
    }

    public async Task<CancellationOverview> GetCancellationsLast30Days(DateTime last30From, DateTime now,
        CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        // The 1-minute reschedule rule mirrors the counter query in GetToday. Keep the two the same.
        return await connection.QuerySingleAsync<CancellationOverview>(
            $"""
             SELECT count(*)::int AS total,
                    (count(*) FILTER (WHERE b.deleted IS NOT NULL))::int AS cancelled
             FROM calendar c
             JOIN bookings b ON b.id = c.bookingid
             WHERE c.starttime >= @last30From
               AND c.starttime < @now
               AND NOT (b.deleted IS NOT NULL AND EXISTS (SELECT 1
                                                          FROM bookings n
                                                          WHERE n.customerid = b.customerid
                                                            AND n.serviceid = b.serviceid
                                                            AND n.id <> b.id
                                                            AND n.created > b.created
                                                            AND n.created > b.deleted - interval '1 minute'
                                                            AND n.created <= b.deleted))
             """,
            new { last30From, now });
    }

    public async Task<NewCustomersOverview> GetNewCustomersLast30Days(DateTime last30From, DateTime now,
        CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return await connection.QuerySingleAsync<NewCustomersOverview>(
            $"""
             SELECT count(*)::int AS signups,
                    (count(*) FILTER (WHERE EXISTS (SELECT 1 FROM bookings b WHERE b.customerid = u.id AND b.deleted IS NULL)))::int AS withbooking
             FROM (SELECT id, count(*) OVER (PARTITION BY created) AS samecreated
                   FROM users
                   WHERE created >= @last30From
                     AND created <= @now
                     AND role = 'Customer'
                     AND deleted IS NULL) u
             WHERE samecreated = 1
             """,
            new { last30From, now });
    }
}
