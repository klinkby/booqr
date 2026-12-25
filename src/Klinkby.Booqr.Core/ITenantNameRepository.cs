namespace Klinkby.Booqr.Core;

/// <summary>
///     Mail branding and public booking-link details for a live tenant.
/// </summary>
/// <param name="Id">The tenant identifier.</param>
/// <param name="DisplayName">The tenant's display name for mail branding.</param>
/// <param name="Slug">The tenant's public subdomain label.</param>
public sealed record TenantMailInfo(int Id, string DisplayName, string Slug);

/// <summary>
///     Provides the display names and public slugs of live tenants for cross-tenant batch mail.
/// </summary>
/// <remarks>Only usable inside an enabled <see cref="IBatchScope"/>; tenant roles have no grant on the registry.</remarks>
public interface ITenantNameRepository : IRepository
{
    /// <summary>
    ///     Retrieves the display names of all non-deleted tenants.
    /// </summary>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>A task whose result maps tenant id to display name.</returns>
    Task<IReadOnlyDictionary<int, string>> GetDisplayNames(CancellationToken cancellation = default);

    /// <summary>
    ///     Retrieves the mail branding and booking-link details of all non-deleted tenants.
    /// </summary>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>A task whose result maps tenant id to mail information.</returns>
    Task<IReadOnlyDictionary<int, TenantMailInfo>> GetMailInfo(CancellationToken cancellation = default);
}
