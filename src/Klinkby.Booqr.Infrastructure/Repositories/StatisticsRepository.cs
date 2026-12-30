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

    public async Task<OverviewStatistics> GetOverview(
        DateTime now,
        DateTime todayFrom,
        DateTime todayTo,
        DateTime next7To,
        DateTime last30From,
        DateTime freedTo,
        DateTime weeksFrom,
        DateTime weeksTo,
        DateTime horizonTo,
        string zone,
        CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        var parameters = new
        {
            now, todayFrom, todayTo, next7To, last30From, freedTo, weeksFrom, weeksTo, horizonTo, zone
        };

        // Run the seven queries one after another on the one connection, finishing each
        // before starting the next. Each business has only 3 database connections, so
        // parallel requests would compete for them. Never use Task.WhenAll here.

        // 1. Appointments today
        OverviewToday today = await connection.QuerySingleAsync<OverviewToday>(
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
              AND endtime > @todayFrom;
            """,
            parameters);

        // 2. Booked time, next 7 days
        IReadOnlyList<OverviewBookedTime> bookedTime = (await connection.QueryAsync<OverviewBookedTime>(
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
            ORDER BY employeeid;
            """,
            parameters)).AsList();

        // 3. Booked and free time per week (added up first, then joined to the 12 weeks)
        IReadOnlyList<OverviewWeek> weeks = (await connection.QueryAsync<OverviewWeek>(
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
            ORDER BY w.weekstart;
            """,
            parameters)).AsList();

        // 4. Next available time
        // The booking rules exist twice: here and in bookingAvailability.js (nextGridTimeMs).
        // If one changes, the other must follow.
        IReadOnlyList<OverviewNextAvailable> nextAvailable = (await connection.QueryAsync<OverviewNextAvailable>(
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
            ORDER BY s.name, s.id;
            """,
            parameters)).AsList();

        // 5. Reopened times, next 30 days (reads bookings only for the 20 rows it returns)
        IReadOnlyList<OverviewFreedSlot> freedSlots = (await connection.QueryAsync<OverviewFreedSlot>(
            $"""
            WITH free AS MATERIALIZED (
                SELECT employeeid, locationid, starttime, endtime
                FROM calendar
                WHERE deleted IS NULL AND bookingid IS NULL
                  AND starttime >= @now - interval '7 days' AND starttime < @freedTo AND endtime > @now),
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
            FROM top t JOIN bookings b ON b.id = t.bookingid
            ORDER BY t.starttime, t.employeeid, t.endtime;
            """,
            parameters)).AsList();

        // 6. Cancelled, last 30 days
        // The 1-minute reschedule rule also exists in the GetToday counter query. Keep the two the same.
        OverviewCancellations cancellations = await connection.QuerySingleAsync<OverviewCancellations>(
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
                                                           AND n.created <= b.deleted));
            """,
            parameters);

        // 7. New customers, last 30 days
        OverviewNewCustomers newCustomers = await connection.QuerySingleAsync<OverviewNewCustomers>(
            $"""
            SELECT count(*)::int AS signups,
                   (count(*) FILTER (WHERE EXISTS (SELECT 1 FROM bookings b WHERE b.customerid = u.id)))::int AS withbooking
            FROM (SELECT id, count(*) OVER (PARTITION BY created) AS samecreated
                  FROM users
                  WHERE created >= @last30From
                    AND created <= @now
                    AND role = 'Customer'
                    AND deleted IS NULL) u
            WHERE samecreated = 1;
            """,
            parameters);

        return new OverviewStatistics(today, bookedTime, weeks, nextAvailable, freedSlots, cancellations, newCustomers);
    }
}
