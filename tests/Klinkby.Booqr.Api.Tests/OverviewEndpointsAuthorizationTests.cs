using System.Net;
using System.Net.Http.Headers;
using Klinkby.Booqr.Core;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Klinkby.Booqr.Api.Tests;

/// <summary>
///     HTTP-boundary guardrails for the admin-only overview endpoint. The auth and tenant gates are
///     decided before the command runs; the success path swaps <see cref="IStatisticsRepository" />
///     for an empty stub, so no database is reached.
/// </summary>
public class OverviewEndpointsAuthorizationTests
{
    private const string Path = "/api/statistics/overview";
    private const string AliceHost = "alice.booqr.dk";
    private const int AliceTenantId = 42;
    private static readonly Tenant AliceTenant = new(AliceTenantId, "alice", "t_42", "Alice");

    [Fact]
    public async Task GIVEN_AdminToken_WHEN_GettingOverview_THEN_OkWithNoStore()
    {
        // Arrange
        await using WebApiFixture fixture = new(allowedHosts: AliceHost,
            tenantRepository: new FakeTenantRepository(AliceTenant));
        await using WebApplicationFactory<Program> factory = fixture.WithWebHostBuilder(static builder =>
            builder.ConfigureTestServices(static services =>
                services.AddScoped<IStatisticsRepository, EmptyStatisticsRepository>()));
        using HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Get, new Uri(Path, UriKind.Relative));
        request.Headers.Host = AliceHost;
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", TestAuth.CreateToken(2, UserRole.Admin, AliceTenantId));

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore == true);
    }

    [Fact]
    public async Task GIVEN_Anonymous_WHEN_GettingOverview_THEN_Unauthorized()
    {
        // Arrange
        await using WebApiFixture fixture = new();
        using HttpClient client = fixture.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync(new Uri(Path, UriKind.Relative));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GIVEN_CustomerToken_WHEN_GettingOverview_THEN_Forbidden()
    {
        // Arrange
        await using WebApiFixture fixture = new();
        using HttpClient client = fixture.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestAuth.CreateToken(2, UserRole.Customer));

        // Act
        HttpResponseMessage response = await client.GetAsync(new Uri(Path, UriKind.Relative));

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GIVEN_EmployeeToken_WHEN_GettingOverview_THEN_Forbidden()
    {
        // Arrange
        await using WebApiFixture fixture = new();
        using HttpClient client = fixture.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestAuth.CreateToken(2, UserRole.Employee));

        // Act
        HttpResponseMessage response = await client.GetAsync(new Uri(Path, UriKind.Relative));

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GIVEN_TokenWithoutRole_WHEN_GettingOverview_THEN_Forbidden()
    {
        // Arrange
        await using WebApiFixture fixture = new();
        using HttpClient client = fixture.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestAuth.CreateToken(2, role: null));

        // Act
        HttpResponseMessage response = await client.GetAsync(new Uri(Path, UriKind.Relative));

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private sealed class EmptyStatisticsRepository : IStatisticsRepository
    {
        public Task<TodayStatistics> GetToday(DateTime todayFrom, DateTime todayTo, CancellationToken cancellation = default) =>
            Task.FromResult(new TodayStatistics(0, 0));

        public Task<TodayOverview> GetTodayOverview(DateTime now, DateTime todayFrom, DateTime todayTo, CancellationToken cancellation = default) =>
            Task.FromResult(new TodayOverview(0, 0, 0));

        public Task<IReadOnlyList<BookedTimeOverview>> GetBookedTimeNext7Days(DateTime now, DateTime next7To, CancellationToken cancellation = default) =>
            Task.FromResult<IReadOnlyList<BookedTimeOverview>>([]);

        public Task<IReadOnlyList<WeekTotals>> GetWeeklyOverview(DateTime weeksFrom, DateTime weeksTo, DateTime now, string zone, CancellationToken cancellation = default) =>
            Task.FromResult<IReadOnlyList<WeekTotals>>([]);

        public Task<IReadOnlyList<NextAvailableOverview>> GetNextAvailable(DateTime now, DateTime horizonTo, CancellationToken cancellation = default) =>
            Task.FromResult<IReadOnlyList<NextAvailableOverview>>([]);

        public Task<IReadOnlyList<FreedSlotOverview>> GetFreedSlots(DateTime now, DateTime freedTo, CancellationToken cancellation = default) =>
            Task.FromResult<IReadOnlyList<FreedSlotOverview>>([]);

        public Task<CancellationOverview> GetCancellationsLast30Days(DateTime last30From, DateTime now, CancellationToken cancellation = default) =>
            Task.FromResult(new CancellationOverview(0, 0));

        public Task<NewCustomersOverview> GetNewCustomersLast30Days(DateTime last30From, DateTime now, CancellationToken cancellation = default) =>
            Task.FromResult(new NewCustomersOverview(0, 0));
    }
}
