using System.Data.Common;
using Dapper;
using Klinkby.Booqr.Infrastructure.Services;

namespace Klinkby.Booqr.Infrastructure.Tests.Repositories;

[Collection(nameof(ServiceProviderFixture))]
public sealed class OverviewStatisticsRepositoryTests(ServiceProviderFixture serviceProvider)
{
    private readonly IStatisticsRepository _sut = serviceProvider.Services.GetRequiredService<IStatisticsRepository>();
    private readonly ITransaction _transaction = serviceProvider.Services.GetRequiredService<ITransaction>();

    private static DateTime QueriedDay(DateTime t0) => t0.AddDays(10);

    private async Task<DbConnection> Connect() =>
        await serviceProvider.Services.GetRequiredService<IConnectionProvider>().GetConnection(CancellationToken.None);

    private static Task<int> InsertUser(DbConnection connection, DateTime created, string role = "Customer",
        DateTime? deleted = null) =>
        connection.ExecuteScalarAsync<int>(
            "INSERT INTO users (email, role, created, modified, deleted) VALUES (@email, @role, @created, @created, @deleted) RETURNING id",
            new { email = $"{Guid.NewGuid()}@test.dk", role, created, deleted });

    private static Task<int> InsertService(DbConnection connection, DateTime created, string duration = "1 hour",
        DateTime? deleted = null) =>
        connection.ExecuteScalarAsync<int>(
            "INSERT INTO services (name, duration, created, modified, deleted) VALUES (@name, @duration::interval, @created, @created, @deleted) RETURNING id",
            new { name = Guid.NewGuid().ToString(), duration, created, deleted });

    private static Task<int> InsertLocation(DbConnection connection, DateTime created) =>
        connection.ExecuteScalarAsync<int>(
            "INSERT INTO locations (name, created, modified) VALUES (@name, @created, @created) RETURNING id",
            new { name = Guid.NewGuid().ToString(), created });

    private static Task<int> InsertBooking(DbConnection connection, int customerId, int serviceId, DateTime created,
        DateTime? deleted = null) =>
        connection.ExecuteScalarAsync<int>(
            "INSERT INTO bookings (customerid, serviceid, created, modified, deleted) VALUES (@customerId, @serviceId, @created, @created, @deleted) RETURNING id",
            new { customerId, serviceId, created, deleted });

    private static Task InsertCalendar(DbConnection connection, int employeeId, int locationId, DateTime startTime,
        DateTime endTime, long? bookingId = null, DateTime? deleted = null) =>
        connection.ExecuteAsync(
            "INSERT INTO calendar (employeeid, locationid, starttime, endtime, bookingid, created, modified, deleted) VALUES (@employeeId, @locationId, @startTime, @endTime, @bookingId, @startTime, @startTime, @deleted)",
            new { employeeId, locationId, startTime, endTime, bookingId, deleted });

    private static Task InsertEmployeeService(DbConnection connection, int employeeId, int serviceId) =>
        connection.ExecuteAsync(
            "INSERT INTO employeeservices (employeeid, serviceid) VALUES (@employeeId, @serviceId)",
            new { employeeId, serviceId });

    private Task<OverviewStatistics> GetOverviewAsync(DateTime now)
    {
        DateOnly today = DateOnly.FromDateTime(now);
        DateTime todayFrom = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        DateTime todayTo = todayFrom.AddDays(1);
        DateTime next7To = todayFrom.AddDays(7);
        DateTime last30From = todayFrom.AddDays(-29);
        DateTime freedTo = todayFrom.AddDays(30);
        // Use a simple Monday-based week calculation for tests (not DST-aware; the command handles that)
        DateTime weeksFrom = todayFrom.AddDays(-((int)today.DayOfWeek - 1 + 7) % 7 - 77);
        DateTime weeksTo = weeksFrom.AddDays(84);
        DateTime horizonTo = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(7);

        return _sut.GetOverview(now, todayFrom, todayTo, next7To, last30From, freedTo,
            weeksFrom, weeksTo, horizonTo, "Europe/Copenhagen");
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_NoData_WHEN_GetOverview_THEN_ReturnsZerosAndEmptyLists(DateTime t0)
    {
        await _transaction.Begin();
        OverviewStatistics actual;
        try
        {
            DateTime now = QueriedDay(t0).AddHours(12);
            actual = await GetOverviewAsync(now);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Today.Appointments);
        Assert.Equal(0, actual.Today.BookedMinutes);
        Assert.Equal(0, actual.Today.RemainingFreeMinutes);
        Assert.Empty(actual.BookedTime);
        Assert.Equal(12, actual.Weeks.Count);
        Assert.All(actual.Weeks, w =>
        {
            Assert.Equal(0, w.Appointments);
            Assert.Equal(0, w.Upcoming);
            Assert.Equal(0, w.BookedMinutes);
            Assert.Equal(0, w.FreeMinutes);
        });
        Assert.Empty(actual.NextAvailable);
        Assert.Empty(actual.FreedSlots);
        Assert.Equal(0, actual.Cancellations.Total);
        Assert.Equal(0, actual.Cancellations.Cancelled);
        Assert.Equal(0, actual.NewCustomers.SignUps);
        Assert.Equal(0, actual.NewCustomers.WithBooking);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_AppointmentToday_WHEN_GetOverview_THEN_CountsInToday(DateTime t0)
    {
        await _transaction.Begin();
        OverviewStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime now = today.AddHours(12);

            int customerId = await InsertUser(connection, today.AddDays(-1));
            int employeeId = await InsertUser(connection, today.AddDays(-1), "Employee");
            int serviceId = await InsertService(connection, today.AddDays(-1));
            int locationId = await InsertLocation(connection, today.AddDays(-1));
            int bookingId = await InsertBooking(connection, customerId, serviceId, today.AddDays(-1));

            // Appointment today 10:00-11:00
            await InsertCalendar(connection, employeeId, locationId, today.AddHours(10), today.AddHours(11), bookingId);

            actual = await GetOverviewAsync(now);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(1, actual.Today.Appointments);
        Assert.Equal(60, actual.Today.BookedMinutes);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_FreeTimeToday_WHEN_GetOverview_THEN_CountsRemainingFree(DateTime t0)
    {
        await _transaction.Begin();
        OverviewStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime now = today.AddHours(12);

            int employeeId = await InsertUser(connection, today.AddDays(-1), "Employee");
            int locationId = await InsertLocation(connection, today.AddDays(-1));

            // Free slot today 13:00-15:00 (2 hours, all in the future)
            await InsertCalendar(connection, employeeId, locationId, today.AddHours(13), today.AddHours(15));

            actual = await GetOverviewAsync(now);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Today.Appointments);
        Assert.Equal(0, actual.Today.BookedMinutes);
        Assert.Equal(120, actual.Today.RemainingFreeMinutes);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_BookedAndFreeNext7Days_WHEN_GetOverview_THEN_GroupsByEmployee(DateTime t0)
    {
        await _transaction.Begin();
        OverviewStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime now = today.AddHours(12);

            int customerId = await InsertUser(connection, today.AddDays(-1));
            int employeeId = await InsertUser(connection, today.AddDays(-1), "Employee");
            int serviceId = await InsertService(connection, today.AddDays(-1));
            int locationId = await InsertLocation(connection, today.AddDays(-1));
            int bookingId = await InsertBooking(connection, customerId, serviceId, today.AddDays(-1));

            // Booked 2 hours tomorrow
            await InsertCalendar(connection, employeeId, locationId, today.AddDays(1).AddHours(10), today.AddDays(1).AddHours(12), bookingId);
            // Free 3 hours tomorrow
            await InsertCalendar(connection, employeeId, locationId, today.AddDays(1).AddHours(13), today.AddDays(1).AddHours(16));

            actual = await GetOverviewAsync(now);
        }
        finally
        {
            await _transaction.Rollback();
        }

        OverviewBookedTime employee = Assert.Single(actual.BookedTime);
        Assert.Equal(120, employee.BookedMinutes);
        Assert.Equal(300, employee.OpenedMinutes); // 120 booked + 180 free
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_NewCustomerWithBooking_WHEN_GetOverview_THEN_CountsInNewCustomers(DateTime t0)
    {
        await _transaction.Begin();
        OverviewStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime now = today.AddHours(12);

            // Customer signed up 5 days ago, within the 30-day window
            int customerId = await InsertUser(connection, today.AddDays(-5));
            int serviceId = await InsertService(connection, today.AddDays(-10));
            await InsertBooking(connection, customerId, serviceId, today.AddDays(-5));

            actual = await GetOverviewAsync(now);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(1, actual.NewCustomers.SignUps);
        Assert.Equal(1, actual.NewCustomers.WithBooking);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_NewCustomerWithoutBooking_WHEN_GetOverview_THEN_CountsSignUpOnly(DateTime t0)
    {
        await _transaction.Begin();
        OverviewStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime now = today.AddHours(12);

            await InsertUser(connection, today.AddDays(-5));

            actual = await GetOverviewAsync(now);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(1, actual.NewCustomers.SignUps);
        Assert.Equal(0, actual.NewCustomers.WithBooking);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_CancelledAppointment_WHEN_GetOverview_THEN_CountsInCancellations(DateTime t0)
    {
        await _transaction.Begin();
        OverviewStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime now = today.AddHours(12);

            int customerId = await InsertUser(connection, today.AddDays(-10));
            int employeeId = await InsertUser(connection, today.AddDays(-10), "Employee");
            int serviceId = await InsertService(connection, today.AddDays(-10));
            int locationId = await InsertLocation(connection, today.AddDays(-10));

            // Booking created 5 days ago, cancelled 2 days ago, appointment was yesterday
            int bookingId = await InsertBooking(connection, customerId, serviceId, today.AddDays(-5), deleted: today.AddDays(-2));
            await InsertCalendar(connection, employeeId, locationId, today.AddDays(-1).AddHours(10), today.AddDays(-1).AddHours(11), bookingId, deleted: today.AddDays(-2));

            actual = await GetOverviewAsync(now);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(1, actual.Cancellations.Total);
        Assert.Equal(1, actual.Cancellations.Cancelled);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_RescheduledAppointment_WHEN_GetOverview_THEN_NotCountedAsCancellation(DateTime t0)
    {
        await _transaction.Begin();
        OverviewStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime now = today.AddHours(12);

            int customerId = await InsertUser(connection, today.AddDays(-10));
            int employeeId = await InsertUser(connection, today.AddDays(-10), "Employee");
            int serviceId = await InsertService(connection, today.AddDays(-10));
            int locationId = await InsertLocation(connection, today.AddDays(-10));

            // Original booking created 5 days ago, deleted 2 days ago
            int oldBookingId = await InsertBooking(connection, customerId, serviceId, today.AddDays(-5), deleted: today.AddDays(-2));
            await InsertCalendar(connection, employeeId, locationId, today.AddDays(-1).AddHours(10), today.AddDays(-1).AddHours(11), oldBookingId, deleted: today.AddDays(-2));

            // New booking created 1 minute before the old one was deleted (reschedule within 1-minute rule)
            int newBookingId = await InsertBooking(connection, customerId, serviceId, today.AddDays(-2).AddSeconds(-30));
            await InsertCalendar(connection, employeeId, locationId, today.AddDays(1).AddHours(10), today.AddDays(1).AddHours(11), newBookingId);

            actual = await GetOverviewAsync(now);
        }
        finally
        {
            await _transaction.Rollback();
        }

        // The reschedule should not count as a cancellation
        Assert.Equal(1, actual.Cancellations.Total);
        Assert.Equal(0, actual.Cancellations.Cancelled);
    }
}
