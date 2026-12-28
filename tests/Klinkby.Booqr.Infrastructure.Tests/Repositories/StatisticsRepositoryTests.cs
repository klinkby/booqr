using System.Data.Common;
using Dapper;
using Klinkby.Booqr.Infrastructure.Services;

namespace Klinkby.Booqr.Infrastructure.Tests.Repositories;

[Collection(nameof(ServiceProviderFixture))]
public sealed class StatisticsRepositoryTests(ServiceProviderFixture serviceProvider)
{
    private readonly IStatisticsRepository _sut = serviceProvider.Services.GetRequiredService<IStatisticsRepository>();
    private readonly ITransaction _transaction = serviceProvider.Services.GetRequiredService<ITransaction>();

    [Fact]
    public async Task GIVEN_NoRows_WHEN_GetToday_THEN_ReturnsZeros()
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DateTime today = DateTime.UtcNow.Date;
            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Bookings);
        Assert.Equal(0, actual.Contacts);
    }

    [Fact]
    public async Task GIVEN_BookingCreatedToday_WHEN_GetToday_THEN_CountsOne()
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DbConnection connection = await serviceProvider.Services
                .GetRequiredService<IConnectionProvider>()
                .GetConnection(CancellationToken.None);

            DateTime today = DateTime.UtcNow.Date;
            DateTime now = DateTime.UtcNow;

            var customerId = await connection.ExecuteScalarAsync<int>(
                "INSERT INTO users (email, role, created, modified) VALUES (@email, 'Customer', @created, @created) RETURNING id",
                new { email = $"{Guid.NewGuid()}@test.dk", created = now });
            var serviceId = await connection.ExecuteScalarAsync<int>(
                "INSERT INTO services (name, duration, created, modified) VALUES (@name, interval '1 hour', @created, @created) RETURNING id",
                new { name = Guid.NewGuid().ToString(), created = now });
            await connection.ExecuteAsync(
                "INSERT INTO bookings (customerid, serviceid, created, modified) VALUES (@customerId, @serviceId, @created, @created)",
                new { customerId, serviceId, created = now });

            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(1, actual.Bookings);
    }

    [Fact]
    public async Task GIVEN_DeletedBookingCreatedToday_WHEN_GetToday_THEN_NotCounted()
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DbConnection connection = await serviceProvider.Services
                .GetRequiredService<IConnectionProvider>()
                .GetConnection(CancellationToken.None);

            DateTime today = DateTime.UtcNow.Date;
            DateTime now = DateTime.UtcNow;

            var customerId = await connection.ExecuteScalarAsync<int>(
                "INSERT INTO users (email, role, created, modified) VALUES (@email, 'Customer', @created, @created) RETURNING id",
                new { email = $"{Guid.NewGuid()}@test.dk", created = now });
            var serviceId = await connection.ExecuteScalarAsync<int>(
                "INSERT INTO services (name, duration, created, modified) VALUES (@name, interval '1 hour', @created, @created) RETURNING id",
                new { name = Guid.NewGuid().ToString(), created = now });
            await connection.ExecuteAsync(
                "INSERT INTO bookings (customerid, serviceid, created, modified, deleted) VALUES (@customerId, @serviceId, @created, @created, @created)",
                new { customerId, serviceId, created = now });

            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Bookings);
    }

    [Fact]
    public async Task GIVEN_UserCreatedToday_WHEN_GetToday_THEN_CountsOne()
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DbConnection connection = await serviceProvider.Services
                .GetRequiredService<IConnectionProvider>()
                .GetConnection(CancellationToken.None);

            DateTime today = DateTime.UtcNow.Date;
            DateTime now = DateTime.UtcNow;

            await connection.ExecuteAsync(
                "INSERT INTO users (email, role, created, modified) VALUES (@email, 'Customer', @created, @created)",
                new { email = $"{Guid.NewGuid()}@test.dk", created = now });

            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(1, actual.Contacts);
    }

    [Fact]
    public async Task GIVEN_DeletedUserCreatedToday_WHEN_GetToday_THEN_NotCounted()
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DbConnection connection = await serviceProvider.Services
                .GetRequiredService<IConnectionProvider>()
                .GetConnection(CancellationToken.None);

            DateTime today = DateTime.UtcNow.Date;
            DateTime now = DateTime.UtcNow;

            await connection.ExecuteAsync(
                "INSERT INTO users (email, role, created, modified, deleted) VALUES (@email, 'Customer', @created, @created, @created)",
                new { email = $"{Guid.NewGuid()}@test.dk", created = now });

            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Contacts);
    }

    [Fact]
    public async Task GIVEN_BookingFromEarlierDay_WHEN_GetToday_THEN_NotCounted()
    {
        await _transaction.Begin();
        TodayStatistics actual;
        try
        {
            DbConnection connection = await serviceProvider.Services
                .GetRequiredService<IConnectionProvider>()
                .GetConnection(CancellationToken.None);

            DateTime today = DateTime.UtcNow.Date;
            DateTime yesterday = today.AddDays(-1);

            var customerId = await connection.ExecuteScalarAsync<int>(
                "INSERT INTO users (email, role, created, modified) VALUES (@email, 'Customer', @created, @created) RETURNING id",
                new { email = $"{Guid.NewGuid()}@test.dk", created = yesterday });
            var serviceId = await connection.ExecuteScalarAsync<int>(
                "INSERT INTO services (name, duration, created, modified) VALUES (@name, interval '1 hour', @created, @created) RETURNING id",
                new { name = Guid.NewGuid().ToString(), created = yesterday });
            await connection.ExecuteAsync(
                "INSERT INTO bookings (customerid, serviceid, created, modified) VALUES (@customerId, @serviceId, @created, @created)",
                new { customerId, serviceId, created = yesterday });

            actual = await _sut.GetToday(today, today.AddDays(1));
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.Equal(0, actual.Bookings);
    }
}
