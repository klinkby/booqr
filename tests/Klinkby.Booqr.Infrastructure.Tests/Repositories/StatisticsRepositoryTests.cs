using System.Data.Common;
using Dapper;
using Klinkby.Booqr.Infrastructure.Services;

namespace Klinkby.Booqr.Infrastructure.Tests.Repositories;

[Collection(nameof(ServiceProviderFixture))]
public sealed class StatisticsRepositoryTests(ServiceProviderFixture serviceProvider)
{
    private readonly IStatisticsRepository _sut = serviceProvider.Services.GetRequiredService<IStatisticsRepository>();
    private readonly ITransaction _transaction = serviceProvider.Services.GetRequiredService<ITransaction>();

    // Rows are inserted with raw SQL because repositories stamp `created` from the fixture's
    // FakeTimeProvider (day t0), while these tests query a later day. The queried day stays ahead
    // of t0 because TakeoutIntegrationTests commits rows on the fixture's clock day, and those
    // must not leak into the counts.
    private static DateTime QueriedDay(DateTime t0) => t0.AddDays(10);

    private async Task<DbConnection> Connect() =>
        await serviceProvider.Services.GetRequiredService<IConnectionProvider>().GetConnection(CancellationToken.None);

    private static Task<int> InsertUser(DbConnection connection, DateTime created, DateTime? deleted = null) =>
        connection.ExecuteScalarAsync<int>(
            "INSERT INTO users (email, role, created, modified, deleted) VALUES (@email, 'Customer', @created, @created, @deleted) RETURNING id",
            new { email = $"{Guid.NewGuid()}@test.dk", created, deleted });

    private static Task<int> InsertService(DbConnection connection, DateTime created) =>
        connection.ExecuteScalarAsync<int>(
            "INSERT INTO services (name, duration, created, modified) VALUES (@name, interval '1 hour', @created, @created) RETURNING id",
            new { name = Guid.NewGuid().ToString(), created });

    private static Task<int> InsertBooking(DbConnection connection, int customerId, int serviceId, DateTime created,
        DateTime? deleted = null) =>
        connection.ExecuteAsync(
            "INSERT INTO bookings (customerid, serviceid, created, modified, deleted) VALUES (@customerId, @serviceId, @created, @created, @deleted)",
            new { customerId, serviceId, created, deleted });

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_NoRows_WHEN_GetToday_THEN_ReturnsZeros(DateTime t0)
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DateTime today = QueriedDay(t0);
            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Bookings);
        Assert.Equal(0, actual.Contacts);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_BookingCreatedToday_WHEN_GetToday_THEN_CountsOne(DateTime t0)
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime now = today.AddHours(12);

            int customerId = await InsertUser(connection, today.AddDays(-1));
            int serviceId = await InsertService(connection, today.AddDays(-1));
            await InsertBooking(connection, customerId, serviceId, now);

            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(1, actual.Bookings);
        Assert.Equal(0, actual.Contacts);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_DeletedBookingCreatedToday_WHEN_GetToday_THEN_NotCounted(DateTime t0)
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime now = today.AddHours(12);

            int customerId = await InsertUser(connection, today.AddDays(-1));
            int serviceId = await InsertService(connection, today.AddDays(-1));
            await InsertBooking(connection, customerId, serviceId, now, deleted: now);

            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Bookings);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_UserCreatedToday_WHEN_GetToday_THEN_CountsOne(DateTime t0)
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);

            await InsertUser(connection, today.AddHours(12));

            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Bookings);
        Assert.Equal(1, actual.Contacts);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_DeletedUserCreatedToday_WHEN_GetToday_THEN_NotCounted(DateTime t0)
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime now = today.AddHours(12);

            await InsertUser(connection, now, deleted: now);

            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Contacts);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_BookingFromEarlierDay_WHEN_GetToday_THEN_NotCounted(DateTime t0)
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime yesterday = today.AddDays(-1);

            int customerId = await InsertUser(connection, yesterday);
            int serviceId = await InsertService(connection, yesterday);
            await InsertBooking(connection, customerId, serviceId, yesterday);

            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Bookings);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_EarlierDayBookingRescheduledToday_WHEN_GetToday_THEN_NotCounted(DateTime t0)
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime now = today.AddHours(12);
            DateTime earlierDay = today.AddDays(-3);

            int customerId = await InsertUser(connection, earlierDay);
            int serviceId = await InsertService(connection, earlierDay);
            // Reschedule: the new booking is created first, the old one is deleted moments later.
            await InsertBooking(connection, customerId, serviceId, now);
            await InsertBooking(connection, customerId, serviceId, earlierDay, deleted: now.AddSeconds(2));

            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Bookings);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_TodayBookingRescheduledToday_WHEN_GetToday_THEN_CountedOnce(DateTime t0)
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime today = QueriedDay(t0);
            DateTime now = today.AddHours(12);

            int customerId = await InsertUser(connection, today.AddDays(-3));
            int serviceId = await InsertService(connection, today.AddDays(-3));
            await InsertBooking(connection, customerId, serviceId, now);
            await InsertBooking(connection, customerId, serviceId, now.AddHours(-1), deleted: now.AddSeconds(2));

            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(1, actual.Bookings);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_NoRows_WHEN_GetTodayOverview_THEN_ReturnsZeros(DateTime t0)
    {
        await _transaction.Begin();
        TodayOverview actual;
        try
        {
            DateTime today = QueriedDay(t0);
            actual = await _sut.GetTodayOverview(today.AddHours(12), today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Appointments);
        Assert.Equal(0, actual.BookedMinutes);
        Assert.Equal(0, actual.RemainingFreeMinutes);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_NoRows_WHEN_GetWeeklyOverview_THEN_Returns12WeeksOfZeros(DateTime t0)
    {
        await _transaction.Begin();
        IReadOnlyList<WeekOverview> actual;
        try
        {
            DateTime now = QueriedDay(t0).AddHours(12);
            DateTime weeksFrom = now.AddDays(-77);
            DateTime weeksTo = now.AddDays(7);
            actual = await _sut.GetWeeklyOverview(weeksFrom, weeksTo, now, "Europe/Copenhagen");
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(12, actual.Count);
        Assert.All(actual, w =>
        {
            Assert.Equal(0, w.Appointments);
            Assert.Equal(0, w.BookedMinutes);
            Assert.Equal(0, w.FreeMinutes);
        });
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_NoRows_WHEN_GetCancellationsLast30Days_THEN_ReturnsZeros(DateTime t0)
    {
        await _transaction.Begin();
        CancellationOverview actual;
        try
        {
            DateTime now = QueriedDay(t0).AddHours(12);
            actual = await _sut.GetCancellationsLast30Days(now.AddDays(-29), now);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Total);
        Assert.Equal(0, actual.Cancelled);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_NoRows_WHEN_GetNewCustomersLast30Days_THEN_ReturnsZeros(DateTime t0)
    {
        await _transaction.Begin();
        NewCustomersOverview actual;
        try
        {
            DateTime now = QueriedDay(t0).AddHours(12);
            actual = await _sut.GetNewCustomersLast30Days(now.AddDays(-29), now);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.SignUps);
        Assert.Equal(0, actual.WithBooking);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_NoRows_WHEN_GetBookedTimeNext7Days_THEN_ReturnsEmpty(DateTime t0)
    {
        await _transaction.Begin();
        IReadOnlyList<BookedTimeOverview> actual;
        try
        {
            DateTime now = QueriedDay(t0).AddHours(12);
            actual = await _sut.GetBookedTimeNext7Days(now, now.AddDays(7));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Empty(actual);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_NoRows_WHEN_GetNextAvailable_THEN_ReturnsServicesWithNull(DateTime t0)
    {
        await _transaction.Begin();
        IReadOnlyList<NextAvailableOverview> actual;
        try
        {
            DbConnection connection = await Connect();
            DateTime now = QueriedDay(t0).AddHours(12);
            await InsertService(connection, now.AddDays(-1));

            actual = await _sut.GetNextAvailable(now, now.AddMonths(7));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Single(actual);
        Assert.Null(actual[0].NextStart);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_NoRows_WHEN_GetFreedSlots_THEN_ReturnsEmpty(DateTime t0)
    {
        await _transaction.Begin();
        IReadOnlyList<FreedSlotOverview> actual;
        try
        {
            DateTime now = QueriedDay(t0).AddHours(12);
            actual = await _sut.GetFreedSlots(now, now.AddDays(30));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Empty(actual);
    }
}
