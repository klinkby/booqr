using Klinkby.Booqr.Infrastructure.Services;
using Npgsql;

namespace Klinkby.Booqr.Api.Admin;

/// <summary>
///     Credentials to connect as a tenant's own <c>t_&lt;id&gt;</c> role (password derived from the master
///     secret). A class, not a record, so the secret never appears in a compiler-generated <c>ToString()</c>.
/// </summary>
/// <param name="baseConnectionString">Host/socket + database, no credentials.</param>
/// <param name="masterSecret">The current tenant master secret.</param>
public sealed class TenantLogin(string baseConnectionString, string masterSecret)
{
    /// <summary>The current tenant master secret. Never log.</summary>
    internal string MasterSecret { get; } = masterSecret;

    /// <summary>
    ///     Opens a short-lived (unpooled) connection as the <c>t_&lt;id&gt;</c> role, whose
    ///     <c>search_path</c> is <c>app</c>.
    /// </summary>
    public async Task<NpgsqlConnection> OpenConnection(int tenantId, CancellationToken cancellation)
    {
        NpgsqlConnectionStringBuilder builder = new(baseConnectionString)
        {
            Username = TenantProvisioner.TenantRole(tenantId),
            Password = TenantCredentials.DerivePassword(MasterSecret, tenantId),
            Pooling = false
        };

        NpgsqlConnection connection = new(builder.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellation);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }

        return connection;
    }
}
