using System.Data.Common;
using System.Globalization;
using Dapper;
using Klinkby.Booqr.Infrastructure.Repositories;
using Klinkby.Booqr.Infrastructure.Services;
using Npgsql;

namespace Klinkby.Booqr.Infrastructure.Tests.Repositories;

/// <summary>
///     The overview queries against hand-made data. Instants are UTC literals in 2026/2027, far from the
///     fixture's clock day, so rows committed by other tests never fall inside the queried ranges.
/// </summary>
[Collection(nameof(ServiceProviderFixture))]
public sealed class OverviewStatisticsRepositoryTests(ServiceProviderFixture serviceProvider)
{
    private const string Zone = "Europe/Copenhagen";

    private static readonly DateTime Before = Utc("2026-01-01T00:00Z");

    // Wednesday 13 January 2027, 11:00 Danish time
    private static readonly DateTime Now = Utc("2027-01-13T10:00Z");
    private static readonly DateTime TodayFrom = Utc("2027-01-12T23:00Z");
    private static readonly DateTime TodayTo = Utc("2027-01-13T23:00Z");
    private static readonly DateTime Next7To = Utc("2027-01-19T23:00Z");
    private static readonly DateTime Last30From = Utc("2026-12-14T23:00Z");
    private static readonly DateTime FreedTo = Utc("2027-02-11T23:00Z");
    private static readonly DateTime HorizonTo = Utc("2027-07-31T22:00Z");

    private readonly IStatisticsRepository _sut = serviceProvider.Services.GetRequiredService<IStatisticsRepository>();
    private readonly ITransaction _transaction = serviceProvider.Services.GetRequiredService<ITransaction>();

    [Fact]
    public async Task GIVEN_AppointmentsAndFreeTimeToday_WHEN_GetTodayOverview_THEN_ClipsToTodayAndNow()
    {
        TodayOverview actual = await RolledBack(async db =>
        {
            Business b = await Business.Create(db);
            var employee = await InsertUser(db, "Employee");
            await b.Book(employee, "2027-01-12T22:30Z", "2027-01-12T23:30Z"); // started yesterday: 30 min, not counted
            await b.Book(employee, "2027-01-13T07:00Z", "2027-01-13T08:00Z"); // 60 min
            await b.Book(employee, "2027-01-13T12:00Z", "2027-01-13T12:45Z"); // 45 min
            await b.Book(employee, "2027-01-13T22:30Z", "2027-01-13T23:30Z"); // crosses midnight: 30 min
            await b.Book(employee, "2027-01-13T15:00Z", "2027-01-13T16:00Z", deleted: Before);
            await b.Free(employee, "2027-01-13T08:00Z", "2027-01-13T08:30Z"); // passed
            await b.Free(employee, "2027-01-13T09:00Z", "2027-01-13T11:00Z"); // 60 min left
            await b.Free(employee, "2027-01-13T13:00Z", "2027-01-13T14:00Z"); // 60 min
            await b.Free(employee, "2027-01-14T09:00Z", "2027-01-14T10:00Z"); // tomorrow

            return await _sut.GetTodayOverview(Now, TodayFrom, TodayTo);
        });

        Assert.Equal(new TodayOverview(3, 165, 120), actual);
    }

    [Fact]
    public async Task GIVEN_TwoEmployees_WHEN_GetBookedTimeNext7Days_THEN_GroupsAndClips()
    {
        var (first, second, actual) = await RolledBack(async db =>
        {
            Business b = await Business.Create(db);
            var one = await InsertUser(db, "Employee");
            var two = await InsertUser(db, "Employee");
            await b.Book(one, "2027-01-13T09:00Z", "2027-01-13T11:00Z"); // 60 min left
            await b.Free(one, "2027-01-14T13:00Z", "2027-01-14T14:00Z"); // 60 min
            await b.Book(one, "2027-01-19T22:30Z", "2027-01-19T23:30Z"); // 30 min inside
            await b.Free(two, "2027-01-13T08:00Z", "2027-01-13T09:00Z"); // passed
            await b.Free(two, "2027-01-15T09:00Z", "2027-01-15T12:00Z"); // 180 min
            await b.Book(two, "2027-01-20T09:00Z", "2027-01-20T10:00Z"); // beyond

            return (one, two, await _sut.GetBookedTimeNext7Days(Now, Next7To));
        });

        Assert.Equal([new BookedTimeOverview(first, 90, 150), new BookedTimeOverview(second, 0, 180)], actual);
    }

    [Fact]
    public async Task GIVEN_WeeksAroundClockChange_WHEN_GetWeeklyOverview_THEN_BucketsByDanishWeek()
    {
        // Wednesday 4 November 2026; the clocks went back on 25 October
        IReadOnlyList<WeekTotals> actual = await RolledBack(async db =>
        {
            Business b = await Business.Create(db);
            var one = await InsertUser(db, "Employee");
            var two = await InsertUser(db, "Employee");
            await b.Book(one, "2026-08-16T21:00Z", "2026-08-16T21:30Z"); // before the first week
            await b.Book(one, "2026-08-16T22:00Z", "2026-08-16T23:00Z"); // Monday 00:00, first week
            await b.Free(one, "2026-10-20T08:00Z", "2026-10-20T09:30Z");
            await b.Book(one, "2026-10-25T22:30Z", "2026-10-25T23:30Z"); // Sunday 23:30 Danish time
            await b.Free(two, "2026-10-25T23:00Z", "2026-10-25T23:30Z"); // Monday 00:00 Danish time
            await b.Book(one, "2026-11-02T09:00Z", "2026-11-02T10:00Z");
            await b.Book(one, "2026-11-05T09:00Z", "2026-11-05T09:30Z"); // upcoming
            await b.Free(one, "2026-11-06T09:00Z", "2026-11-06T11:00Z");
            await b.Book(one, "2026-11-08T23:00Z", "2026-11-09T00:00Z"); // next week

            return await _sut.GetWeeklyOverview(Utc("2026-08-16T22:00Z"), Utc("2026-11-08T23:00Z"),
                Utc("2026-11-04T10:00Z"), Zone);
        });

        Assert.Equal(
        [
            Week("2026-08-16T22:00Z", 1, 0, 60, 0),
            Week("2026-08-23T22:00Z"),
            Week("2026-08-30T22:00Z"),
            Week("2026-09-06T22:00Z"),
            Week("2026-09-13T22:00Z"),
            Week("2026-09-20T22:00Z"),
            Week("2026-09-27T22:00Z"),
            Week("2026-10-04T22:00Z"),
            Week("2026-10-11T22:00Z"),
            Week("2026-10-18T22:00Z", 1, 0, 60, 90),
            Week("2026-10-25T23:00Z", 0, 0, 0, 30),
            Week("2026-11-01T23:00Z", 2, 1, 90, 120)
        ], actual);
    }

    [Fact]
    public async Task GIVEN_FreeTime_WHEN_GetNextAvailable_THEN_ReturnsFirstBookableQuarter()
    {
        var expected = new Dictionary<int, DateTime?>();
        IReadOnlyList<NextAvailableOverview> actual = await RolledBack(async db =>
        {
            Business b = await Business.Create(db);
            var closedLocation = await InsertLocation(db, deleted: Before);

            async Task<int> Service(DateTime? nextStart, params int[] employees)
            {
                var serviceId = await InsertService(db);
                foreach (var employee in employees)
                {
                    await InsertEmployeeService(db, employee, serviceId);
                }

                expected.Add(serviceId, nextStart);
                return serviceId;
            }

            async Task<int> Employee(string from, string to, int? locationId = null, DateTime? deleted = null)
            {
                var employee = await InsertUser(db, "Employee", deleted: deleted);
                await InsertCalendar(db, employee, locationId ?? b.LocationId, from, to);
                return employee;
            }

            // rounded up from 10:07 to the next quarter
            await Service(Utc("2027-01-13T10:15Z"), await Employee("2027-01-13T09:00Z", "2027-01-13T11:30Z"));
            // too short once rounded: 10:15 + 1 hour is after 11:10
            await Service(null, await Employee("2027-01-13T10:00Z", "2027-01-13T11:10Z"));
            // deleted location
            await Service(null, await Employee("2027-01-14T09:00Z", "2027-01-14T12:00Z", closedLocation));
            // only a deleted employee, and one without the service has free time
            await Employee("2027-01-14T09:00Z", "2027-01-14T12:00Z");
            await Service(null, await Employee("2027-01-14T09:00Z", "2027-01-14T12:00Z", deleted: Before));
            // earliest of two employees
            await Service(Utc("2027-01-14T09:00Z"),
                await Employee("2027-01-15T09:00Z", "2027-01-15T12:00Z"),
                await Employee("2027-01-14T09:00Z", "2027-01-14T12:00Z"));

            return await _sut.GetNextAvailable(Utc("2027-01-13T10:07Z"), HorizonTo);
        });

        // other tests may have committed services, so look only at the ones made here
        Assert.Equal(
            expected.OrderBy(x => x.Key).Select(x => new NextAvailableOverview(x.Key, x.Value)),
            actual.Where(x => expected.ContainsKey(x.ServiceId)).OrderBy(x => x.ServiceId));
    }

    [Fact]
    public async Task GIVEN_CancelledTimes_WHEN_GetFreedSlots_THEN_ReturnsOnlyThoseFreeInFull()
    {
        var (expected, actual) = await RolledBack(async db =>
        {
            Business b = await Business.Create(db);
            var employee = await InsertUser(db, "Employee");
            // free again in full
            await b.Book(employee, "2027-01-14T09:00Z", "2027-01-14T10:00Z", deleted: Now);
            await b.Free(employee, "2027-01-14T09:00Z", "2027-01-14T12:00Z");
            // partly booked again
            await b.Book(employee, "2027-01-15T09:00Z", "2027-01-15T11:00Z", deleted: Now);
            await b.Free(employee, "2027-01-15T09:00Z", "2027-01-15T10:00Z");
            await b.Book(employee, "2027-01-15T10:00Z", "2027-01-15T11:00Z");
            // beyond the 30 days
            await b.Book(employee, "2027-02-12T09:00Z", "2027-02-12T10:00Z", deleted: Now);
            await b.Free(employee, "2027-02-12T09:00Z", "2027-02-12T10:00Z");

            var slot = new FreedSlotOverview(Utc("2027-01-14T09:00Z"), Utc("2027-01-14T10:00Z"), employee,
                b.LocationId, b.ServiceId);
            return (slot, await _sut.GetFreedSlots(Now, FreedTo));
        });

        Assert.Equal(expected, Assert.Single(actual));
    }

    [Fact]
    public async Task GIVEN_21CancelledTimes_WHEN_GetFreedSlots_THEN_ReturnsFirst20()
    {
        DateTime first = Utc("2027-01-20T08:00Z");
        IReadOnlyList<FreedSlotOverview> actual = await RolledBack(async db =>
        {
            Business b = await Business.Create(db);
            var employee = await InsertUser(db, "Employee");
            await b.Free(employee, "2027-01-20T08:00Z", "2027-01-20T14:00Z");
            for (var i = 20; i >= 0; i--)
            {
                DateTime start = first.AddMinutes(15 * i);
                await b.Book(employee, start.ToString("O"), start.AddMinutes(15).ToString("O"), deleted: Now);
            }

            return await _sut.GetFreedSlots(Now, FreedTo);
        });

        Assert.Equal(Enumerable.Range(0, 20).Select(i => first.AddMinutes(15 * i)), actual.Select(x => x.StartTime));
    }

    [Fact]
    public async Task GIVEN_DeletedLocationOrService_WHEN_GetFreedSlots_THEN_LeftOut()
    {
        var (expected, actual) = await RolledBack(async db =>
        {
            Business open = await Business.Create(db);
            Business closedLocation = await Business.Create(db);
            Business retiredService = await Business.Create(db);
            int openEmployee = await InsertUser(db, "Employee");
            int closedEmployee = await InsertUser(db, "Employee");
            int retiredEmployee = await InsertUser(db, "Employee");
            foreach ((Business b, int employee) in new[]
                     { (open, openEmployee), (closedLocation, closedEmployee), (retiredService, retiredEmployee) })
            {
                await b.Book(employee, "2027-01-14T09:00Z", "2027-01-14T10:00Z", deleted: Now);
                await b.Free(employee, "2027-01-14T09:00Z", "2027-01-14T10:00Z");
            }

            await db.ExecuteAsync("UPDATE locations SET deleted = @Now WHERE id = @LocationId", new { Now, closedLocation.LocationId });
            await db.ExecuteAsync("UPDATE services SET deleted = @Now WHERE id = @ServiceId", new { Now, retiredService.ServiceId });

            var slot = new FreedSlotOverview(Utc("2027-01-14T09:00Z"), Utc("2027-01-14T10:00Z"), openEmployee,
                open.LocationId, open.ServiceId);
            return (slot, await _sut.GetFreedSlots(Now, FreedTo));
        });

        Assert.Equal(expected, Assert.Single(actual));
    }

    [Fact]
    public async Task GIVEN_CancelledAppointment_WHEN_GetCancellations_THEN_Counted()
    {
        CancellationOverview actual = await RolledBack(async db =>
        {
            Business b = await Business.Create(db);
            var employee = await InsertUser(db, "Employee");
            await b.Book(employee, "2027-01-11T09:00Z", "2027-01-11T10:00Z", deleted: Utc("2027-01-10T12:00Z"));

            return await _sut.GetCancellationsLast30Days(Last30From, Now);
        });

        Assert.Equal(new CancellationOverview(1, 1), actual);
    }

    [Fact]
    public async Task GIVEN_RescheduledAppointment_WHEN_GetCancellations_THEN_OldOneLeftOut()
    {
        CancellationOverview actual = await RolledBack(async db =>
        {
            Business b = await Business.Create(db);
            var employee = await InsertUser(db, "Employee");
            DateTime moved = Utc("2027-01-10T12:00Z");
            await b.Book(employee, "2027-01-11T09:00Z", "2027-01-11T10:00Z", deleted: moved);
            // the replacement, created moments before the old one was deleted, lies in the future
            await b.Book(employee, "2027-01-14T09:00Z", "2027-01-14T10:00Z", created: moved.AddSeconds(-2));

            return await _sut.GetCancellationsLast30Days(Last30From, Now);
        });

        Assert.Equal(new CancellationOverview(0, 0), actual);
    }

    [Fact]
    public async Task GIVEN_SignUps_WHEN_GetNewCustomers_THEN_SkipsRestoredRowsAndCancelledBookings()
    {
        NewCustomersOverview actual = await RolledBack(async db =>
        {
            Business b = await Business.Create(db); // its customer was created long ago
            var booked = await InsertUser(db, created: Utc("2027-01-05T09:00Z"));
            await InsertBooking(db, booked, b.ServiceId, Before);
            var cancelled = await InsertUser(db, created: Utc("2027-01-06T09:00Z"));
            await InsertBooking(db, cancelled, b.ServiceId, Before, deleted: Now);
            DateTime restored = Utc("2027-01-07T09:00Z");
            await InsertBooking(db, await InsertUser(db, created: restored), b.ServiceId, Before);
            await InsertUser(db, created: restored);

            return await _sut.GetNewCustomersLast30Days(Last30From, Now);
        });

        Assert.Equal(new NewCustomersOverview(2, 1), actual);
    }

    [Fact]
    public async Task GIVEN_AnotherTenantsRows_WHEN_QueryingAsTenantA_THEN_NoneAreSeen()
    {
        // Committed, because uncommitted rows are invisible regardless of row-level security.
        await using NpgsqlConnection connectionB =
            await serviceProvider.OpenTenantConnection(serviceProvider.TenantBId, CancellationToken.None);
        var sutB = new StatisticsRepository(new FixedConnectionProvider(connectionB));
        Business? b = null;
        var employee = 0;
        var customer = 0;
        try
        {
            b = await Business.Create(connectionB);
            employee = await InsertUser(connectionB, "Employee");
            customer = await InsertUser(connectionB, created: Utc("2027-01-05T09:00Z"));
            await InsertBooking(connectionB, customer, b.ServiceId, Before);
            await InsertEmployeeService(connectionB, employee, b.ServiceId);
            await b.Book(employee, "2027-01-11T09:00Z", "2027-01-11T10:00Z", deleted: Before);
            await b.Book(employee, "2027-01-13T12:00Z", "2027-01-13T13:00Z");
            await b.Book(employee, "2027-01-14T09:00Z", "2027-01-14T10:00Z", deleted: Before);
            await b.Free(employee, "2027-01-14T09:00Z", "2027-01-14T12:00Z");

            Snapshot seenByB = await Query(sutB);
            Snapshot seenByA = await Query(_sut);

            // tenant B sees its own rows, so the empty results below are not vacuous
            Assert.Equal(new TodayOverview(1, 60, 0), seenByB.Today);
            Assert.NotEmpty(seenByB.BookedTime);
            Assert.Contains(seenByB.Weeks, w => w.Appointments > 0);
            Assert.Contains(seenByB.NextAvailable, x => x.ServiceId == b.ServiceId && x.NextStart is not null);
            Assert.NotEmpty(seenByB.FreedSlots);
            Assert.Equal(new CancellationOverview(1, 1), seenByB.Cancellations);
            Assert.Equal(new NewCustomersOverview(1, 1), seenByB.NewCustomers);

            Assert.Equal(new TodayOverview(0, 0, 0), seenByA.Today);
            Assert.Empty(seenByA.BookedTime);
            Assert.Equal(12, seenByA.Weeks.Count);
            Assert.All(seenByA.Weeks, w => Assert.Equal(new WeekTotals(w.WeekStart, 0, 0, 0, 0), w));
            Assert.DoesNotContain(seenByA.NextAvailable, x => x.ServiceId == b.ServiceId);
            Assert.Empty(seenByA.FreedSlots);
            Assert.Equal(new CancellationOverview(0, 0), seenByA.Cancellations);
            Assert.Equal(new NewCustomersOverview(0, 0), seenByA.NewCustomers);
        }
        finally
        {
            if (b is not null)
            {
                var ids = new { b.ServiceId, b.LocationId, users = new[] { b.CustomerId, employee, customer } };
                await connectionB.ExecuteAsync("DELETE FROM calendar WHERE locationid = @LocationId", ids);
                await connectionB.ExecuteAsync("DELETE FROM bookings WHERE serviceid = @ServiceId", ids);
                await connectionB.ExecuteAsync("DELETE FROM employeeservices WHERE serviceid = @ServiceId", ids);
                await connectionB.ExecuteAsync("DELETE FROM services WHERE id = @ServiceId", ids);
                await connectionB.ExecuteAsync("DELETE FROM locations WHERE id = @LocationId", ids);
                await connectionB.ExecuteAsync("DELETE FROM users WHERE id = ANY(@users)", ids);
            }
        }
    }

    private static async Task<Snapshot> Query(IStatisticsRepository sut) => new(
        await sut.GetTodayOverview(Now, TodayFrom, TodayTo),
        await sut.GetBookedTimeNext7Days(Now, Next7To),
        await sut.GetWeeklyOverview(Utc("2026-10-25T23:00Z"), Utc("2027-01-17T23:00Z"), Now, Zone),
        await sut.GetNextAvailable(Now, HorizonTo),
        await sut.GetFreedSlots(Now, FreedTo),
        await sut.GetCancellationsLast30Days(Last30From, Now),
        await sut.GetNewCustomersLast30Days(Last30From, Now));

    private async Task<T> RolledBack<T>(Func<DbConnection, Task<T>> act)
    {
        await _transaction.Begin();
        try
        {
            return await act(await serviceProvider.Services.GetRequiredService<IConnectionProvider>()
                .GetConnection(CancellationToken.None));
        }
        finally
        {
            await _transaction.Rollback();
        }
    }

    private static DateTime Utc(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture).UtcDateTime;

    private static WeekTotals Week(string start, int appointments = 0, int upcoming = 0, int booked = 0, int free = 0) =>
        new(Utc(start), appointments, upcoming, booked, free);

    private static Task<int> InsertUser(DbConnection connection, string role = "Customer", DateTime? created = null,
        DateTime? deleted = null) =>
        connection.ExecuteScalarAsync<int>(
            "INSERT INTO users (email, role, created, modified, deleted) VALUES (@email, @role, @created, @created, @deleted) RETURNING id",
            new { email = $"{Guid.NewGuid()}@test.dk", role, created = created ?? Before, deleted });

    private static Task<int> InsertService(DbConnection connection) =>
        connection.ExecuteScalarAsync<int>(
            "INSERT INTO services (name, duration, created, modified) VALUES (@name, interval '1 hour', @Before, @Before) RETURNING id",
            new { name = Guid.NewGuid().ToString(), Before });

    private static Task<int> InsertLocation(DbConnection connection, DateTime? deleted = null) =>
        connection.ExecuteScalarAsync<int>(
            "INSERT INTO locations (name, created, modified, deleted) VALUES (@name, @Before, @Before, @deleted) RETURNING id",
            new { name = Guid.NewGuid().ToString(), Before, deleted });

    private static Task<long> InsertBooking(DbConnection connection, int customerId, int serviceId, DateTime created,
        DateTime? deleted = null) =>
        connection.ExecuteScalarAsync<long>(
            "INSERT INTO bookings (customerid, serviceid, created, modified, deleted) VALUES (@customerId, @serviceId, @created, @created, @deleted) RETURNING id",
            new { customerId, serviceId, created, deleted });

    private static Task<int> InsertCalendar(DbConnection connection, int employeeId, int locationId, string from,
        string to, long? bookingId = null, DateTime? deleted = null) =>
        connection.ExecuteAsync(
            "INSERT INTO calendar (employeeid, locationid, starttime, endtime, bookingid, created, modified, deleted) VALUES (@employeeId, @locationId, @startTime, @endTime, @bookingId, @Before, @Before, @deleted)",
            new { employeeId, locationId, startTime = Utc(from), endTime = Utc(to), bookingId, Before, deleted });

    private static Task<int> InsertEmployeeService(DbConnection connection, int employeeId, int serviceId) =>
        connection.ExecuteAsync(
            "INSERT INTO employeeservices (employeeid, serviceid) VALUES (@employeeId, @serviceId)",
            new { employeeId, serviceId });

    /// <summary>The customer, service and location every calendar entry needs.</summary>
    private sealed record Business(DbConnection Connection, int CustomerId, int ServiceId, int LocationId)
    {
        public static async Task<Business> Create(DbConnection connection) => new(
            connection,
            await InsertUser(connection),
            await InsertService(connection),
            await InsertLocation(connection));

        public Task<int> Free(int employeeId, string from, string to) =>
            InsertCalendar(Connection, employeeId, LocationId, from, to);

        /// <summary>A booking with its calendar entry; cancelling deletes both.</summary>
        public async Task Book(int employeeId, string from, string to, DateTime? created = null,
            DateTime? deleted = null)
        {
            var bookingId = await InsertBooking(Connection, CustomerId, ServiceId, created ?? Before, deleted);
            await InsertCalendar(Connection, employeeId, LocationId, from, to, bookingId, deleted);
        }
    }

    private sealed record Snapshot(
        TodayOverview Today,
        IReadOnlyList<BookedTimeOverview> BookedTime,
        IReadOnlyList<WeekTotals> Weeks,
        IReadOnlyList<NextAvailableOverview> NextAvailable,
        IReadOnlyList<FreedSlotOverview> FreedSlots,
        CancellationOverview Cancellations,
        NewCustomersOverview NewCustomers);

    private sealed class FixedConnectionProvider(DbConnection connection) : IConnectionProvider
    {
        public ValueTask<DbConnection> GetConnection(CancellationToken cancellation) => new(connection);
    }
}
