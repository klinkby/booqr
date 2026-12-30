using System.Net;
using System.Net.Http.Headers;
using Klinkby.Booqr.Core;

namespace Klinkby.Booqr.Api.Tests;

/// <summary>
///     HTTP-boundary guardrails for the admin-only overview-statistics endpoint. Only paths decided
///     by the auth middleware (before the command/database) are exercised.
/// </summary>
public class OverviewStatisticsEndpointsAuthorizationTests
{
    private const string Path = "/api/statistics/overview";

    [Fact]
    public async Task GIVEN_Anonymous_WHEN_GettingOverviewStatistics_THEN_Unauthorized()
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
    public async Task GIVEN_CustomerToken_WHEN_GettingOverviewStatistics_THEN_Forbidden()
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
    public async Task GIVEN_EmployeeToken_WHEN_GettingOverviewStatistics_THEN_Forbidden()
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
    public async Task GIVEN_TokenWithoutRole_WHEN_GettingOverviewStatistics_THEN_Forbidden()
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
}
