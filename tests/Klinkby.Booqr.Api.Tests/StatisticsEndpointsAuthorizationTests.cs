using System.Net;
using System.Net.Http.Headers;
using Klinkby.Booqr.Core;

namespace Klinkby.Booqr.Api.Tests;

/// <summary>
///     HTTP-boundary guardrails for the staff-only today-statistics endpoint. Only paths decided
///     by the auth middleware (before the command/database) are exercised.
/// </summary>
public class StatisticsEndpointsAuthorizationTests
{
    private const string Path = "/api/statistics/today";

    [Fact]
    public async Task GIVEN_Anonymous_WHEN_GettingTodayStatistics_THEN_Unauthorized()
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
    public async Task GIVEN_CustomerToken_WHEN_GettingTodayStatistics_THEN_Forbidden()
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
    public async Task GIVEN_TokenWithoutRole_WHEN_GettingTodayStatistics_THEN_Forbidden()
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
