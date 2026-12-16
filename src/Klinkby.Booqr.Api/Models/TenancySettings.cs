using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;

namespace Klinkby.Booqr.Api.Models;

/// <summary>
///     Provides configuration settings for multi-tenancy host resolution and policy.
/// </summary>
/// <remarks>
///     This record contains the core tenancy configuration that controls how the system resolves
///     tenant identity from HTTP request hosts and manages domain-level routing policies. Host
///     resolution is an API-layer concern, so this lives in the Api project and is bound from the
///     <c>Infrastructure:Tenancy</c> configuration section by the Api composition root
///     (<c>Program.cs</c>).
/// </remarks>
public sealed record TenancySettings
{
    /// <summary>
    ///     Gets or initializes the base domain (e.g., "booqr.dk") used for tenant host resolution.
    /// </summary>
    /// <remarks>
    ///     Tenant subdomains are matched against this base domain. For example, with base domain
    ///     "booqr.dk", the host "acme.booqr.dk" resolves the tenant with slug "acme". The apex
    ///     (naked base domain) and reserved subdomains (e.g. "www", "status", "mta-sts") resolve to no tenant.
    /// </remarks>
    /// <value>The base domain, typically a DNS apex (e.g., "booqr.dk").</value>
    [Required]
    public required string BaseDomain { get; set; }

    /// <summary>
    ///     Gets or initializes the collection of reserved subdomains that are not treated as tenant slugs.
    /// </summary>
    /// <remarks>
    ///     Hosts matching these subdomains (e.g., "www.booqr.dk", "api.booqr.dk") do not resolve a tenant
    ///     and are typically used for marketing sites or infrastructure routes. This prevents slugs from
    ///     being claimed by marketing/ops and ensures unambiguous tenant routing.
    /// </remarks>
    /// <value>An array of lowercase reserved subdomain names (e.g., ["www", "api"]), or empty if none are reserved.</value>
    [Required]
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays",
        Justification = "Options-pattern binding target; bound once from configuration, not a mutation-prone public API surface.")]
    public required string[] ReservedSubdomains { get; set; }

    /// <summary>
    ///     Gets or initializes the public base address that links in mails and calendar feeds are issued
    ///     against, with the tenant slug prepended to its host, or <c>null</c> for <c>https://</c> on
    ///     <see cref="BaseDomain" />.
    /// </summary>
    /// <remarks>
    ///     Only for local development without TLS on a custom port (e.g. <c>http://localhost:5000</c>). It is
    ///     configuration rather than derived from the request, so a forged Host header cannot redirect links.
    /// </remarks>
    public Uri? PublicBaseAddress { get; set; }
}

[OptionsValidator]
internal sealed partial class ValidateTenancySettings : IValidateOptions<TenancySettings>;
