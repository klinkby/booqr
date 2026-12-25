using Microsoft.Extensions.Options;

namespace Klinkby.Booqr.Application.Models;

/// <summary>
/// Represents the configuration settings for links to a tenant's public site, bound from the tenancy section.
/// </summary>
public sealed record TenantLinkSettings
{
    /// <summary>
    /// Gets or sets the domain that tenant subdomains live under (e.g. "booqr.dk").
    /// </summary>
    [Required]
    public required string BaseDomain { get; set; }

    /// <summary>
    /// Gets or sets the public base address to use instead of <c>https://</c> on <see cref="BaseDomain"/>.
    /// Only for local development without TLS on a custom port.
    /// </summary>
    public Uri? PublicBaseAddress { get; set; }

    /// <summary>
    /// Builds the authority of a tenant's public site, without a trailing slash.
    /// </summary>
    /// <param name="slug">The tenant's subdomain label.</param>
    /// <returns>The scheme and host, e.g. <c>https://acme.booqr.dk</c>.</returns>
    public string GetAuthority(string slug) =>
        PublicBaseAddress is { } address
            ? $"{address.Scheme}://{slug}.{address.Authority}"
            : $"https://{slug}.{BaseDomain}";
}

[OptionsValidator]
internal sealed partial class ValidateTenantLinkSettings : IValidateOptions<TenantLinkSettings>;
