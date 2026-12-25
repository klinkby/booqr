using System.Security.Cryptography;
using Klinkby.Booqr.Core;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Klinkby.Booqr.Application.Tests;

/// <summary>
///     Trivial <see cref="IBatchScope" /> for background-service tests that use a real DI
///     <c>ServiceProvider</c> (rather than mocking <see cref="IServiceProvider" /> directly), so
///     scopes created by the service under test can resolve it.
/// </summary>
public sealed class TestBatchScope : IBatchScope
{
    public bool IsEnabled { get; private set; }

    public void Enable() => IsEnabled = true;
}

internal static class TestHelpers
{
    public const string TenantName = "Acme Klinik";
    public const string TenantSlug = "acme";

    public const string BaseDomain = "booqr.test";

    public static FakeTimeProvider TimeProvider => new();

    public static IOptions<TenantLinkSettings> TenantLinks =>
        Options.Create(new TenantLinkSettings { BaseDomain = BaseDomain });

    public static ITenantContext CreateTenantContext(int tenantId = 7)
    {
        var mock = new Mock<ITenantContext>();
        mock.SetupGet(x => x.HasTenant).Returns(true);
        mock.SetupGet(x => x.TenantId).Returns(tenantId);
        mock.SetupGet(x => x.DisplayName).Returns(TenantName);
        mock.SetupGet(x => x.Slug).Returns(TenantSlug);
        return mock.Object;
    }

    public static ClaimsPrincipal CreateUser(int id = 42, params string[] roles)
    {
        var identity = new ClaimsIdentity("TestAuth");
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, $"{id}"));
        foreach (var role in roles)
        {
            identity.AddClaim(new Claim(ClaimTypes.Role, role));
        }

        return new ClaimsPrincipal(identity);
    }

    public async static IAsyncEnumerable<T> Yield<T>(params T[] items)
    {
        foreach (T item in items)
        {
            yield return item;
            await Task.Yield();
        }
    }

    // Convenience overload to avoid specifying generic type arguments in common tests
    public static IAsyncEnumerable<MyBooking> Yield(params MyBooking[] items)
    {
        return Yield<MyBooking>(items);
    }

    public static string NewHmacKey() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(HMACSHA256.HashSizeInBytes));

    public static ExpiringQueryString CreateExpiringQueryString(TimeProvider timeProvider)
    {
        return new ExpiringQueryString(
        Options
            .Create(new PasswordSettings { HmacKey = NewHmacKey() }),
            timeProvider);
    }
}
