using System.Text;
using Npgsql;

namespace Klinkby.Booqr.Api.Admin;

/// <summary>
///     Environment-variable configuration contract for the admin CLI (<see cref="AdminRunner" />).
///     Deliberately reads plain environment variables (not <c>IOptions</c>/appsettings binding) —
///     the admin run-mode is a short-lived CLI process that builds no host and no DI graph, so there
///     is no <c>IServiceProvider</c> to resolve <c>IOptions</c> from; reading env vars directly keeps
///     it free of any ASP.NET/hosting dependency and lets each command validate only the variables it
///     needs (see <see cref="Require" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Env var contract</b> (mirrors the roles/credentials in
///         <c>redist/initdb/01-control-plane.sql</c> and the <c>Infrastructure:*</c> appsettings
///         shape used by the API):
///     </para>
///     <list type="bullet">
///         <item><description><c>BOOQR_ADMIN_CONNECTION_STRING</c> — base PostgreSQL connection string (host/socket + database only, no credentials). Used by every command; <c>--provision</c>/<c>--stats</c> also use it for tenant connections.</description></item>
///         <item><description><c>BOOQR_MIGRATOR_USERNAME</c> / <c>BOOQR_MIGRATOR_PASSWORD</c> — <c>booqr_migrator</c> credentials. Used by every command (<c>--deprovision</c> needs nothing else).</description></item>
///         <item><description><c>BOOQR_BATCH_USERNAME</c> / <c>BOOQR_BATCH_PASSWORD</c> — <c>booqr_batch</c> credentials. Not required by any current command (reserved for future cross-tenant admin tooling); validated lazily, not at startup.</description></item>
///         <item><description><c>BOOQR_TENANT_MASTER_SECRET</c> — the current HMAC master secret used to derive <c>t_&lt;id&gt;</c> passwords. Used by <c>--provision</c> (to set the new role's password and open a tenant connection for the seed admin insert), <c>--stats</c> (to connect as each tenant role) and <c>--rotate</c> (only to check the new secret differs). Not needed by <c>--migrate</c>/<c>--deprovision</c>.</description></item>
///         <item><description><c>BOOQR_TENANT_MASTER_SECRET_NEW</c> — the new master secret <c>--rotate</c> re-derives every tenant password under. Kept distinct from <c>BOOQR_TENANT_MASTER_SECRET</c> so rotation is explicit and can't silently no-op by rotating a secret onto itself.</description></item>
///     </list>
///     <para>
///         Any variable may instead be supplied as <c>&lt;NAME&gt;_FILE</c> pointing at a file (e.g. a
///         Docker secret), which keeps the value out of <c>docker inspect</c>; setting both is an error.
///         Master secrets must be at least 32 UTF-8 bytes (<c>openssl rand -hex 32</c>).
///     </para>
///     <para>Never logs any secret value read from these variables.</para>
/// </remarks>
internal static class AdminConfig
{
    private const int MinSecretBytes = 32;
    private const string ConnectionStringVar = "BOOQR_ADMIN_CONNECTION_STRING";
    private const string MigratorUsernameVar = "BOOQR_MIGRATOR_USERNAME";
    private const string MigratorPasswordVar = "BOOQR_MIGRATOR_PASSWORD";
    private const string MasterSecretVar = "BOOQR_TENANT_MASTER_SECRET";
    private const string NewMasterSecretVar = "BOOQR_TENANT_MASTER_SECRET_NEW";

    /// <summary>Reads a required environment variable or throws with a clear, secret-free message.</summary>
    internal static string Require(string variableName)
    {
        var value = Environment.GetEnvironmentVariable(variableName);
        var fileVariableName = variableName + "_FILE";
        var path = Environment.GetEnvironmentVariable(fileVariableName);
        if (!string.IsNullOrEmpty(path))
        {
            if (!string.IsNullOrEmpty(value))
            {
                throw new InvalidOperationException(
                    $"Set only one of '{variableName}' and '{fileVariableName}', not both.");
            }

            try
            {
                value = File.ReadAllText(path).TrimEnd('\r', '\n');
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException(
                    $"Could not read the file named by '{fileVariableName}': {ex.Message}", ex);
            }

            if (value.Length == 0)
            {
                throw new InvalidOperationException($"The file named by '{fileVariableName}' is empty.");
            }
        }

        if (string.IsNullOrEmpty(value))
        {
            throw new InvalidOperationException(
                $"Required environment variable '{variableName}' (or '{fileVariableName}') is not set.");
        }

        return value;
    }

    private static string RequireSecret(string variableName)
    {
        var value = Require(variableName);
        if (Encoding.UTF8.GetByteCount(value) < MinSecretBytes)
        {
            throw new InvalidOperationException(
                $"'{variableName}' must be at least {MinSecretBytes} bytes (e.g. generate with: openssl rand -hex 32).");
        }

        return value;
    }

    /// <summary>Builds a connection string authenticating as <c>booqr_migrator</c>.</summary>
    internal static string MigratorConnectionString()
    {
        NpgsqlConnectionStringBuilder builder = new(Require(ConnectionStringVar))
        {
            Username = Require(MigratorUsernameVar),
            Password = Require(MigratorPasswordVar)
        };
        return builder.ConnectionString;
    }

    /// <summary>The base connection string (host/socket + database, no credentials).</summary>
    internal static string BaseConnectionString() => Require(ConnectionStringVar);

    /// <summary>The current master secret used to derive <c>t_&lt;id&gt;</c> passwords.</summary>
    internal static string MasterSecret() => RequireSecret(MasterSecretVar);

    /// <summary>The new master secret <c>--rotate</c> re-derives every tenant password under (must differ from the current one).</summary>
    internal static string NewMasterSecret()
    {
        var value = RequireSecret(NewMasterSecretVar);
        // Compare against the raw current value (no length check), so a weak legacy secret can be rotated away.
        if (string.Equals(value, Require(MasterSecretVar), StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"'{NewMasterSecretVar}' must differ from '{MasterSecretVar}'.");
        }

        return value;
    }
}
