using System.Globalization;
using Klinkby.Booqr.Api.Admin;
using Npgsql;

namespace Klinkby.Booqr.Infrastructure.Tests.Services;

/// <summary>
///     Runs the admin CLI (<see cref="AdminRunner" />) end to end against the Testcontainers database,
///     configured through the same environment variables production uses.
/// </summary>
/// <remarks>
///     The fixture's tenant master secret is shorter than the 32 bytes <c>AdminConfig</c> requires, so the
///     lifecycle test rotates every tenant onto a compliant secret through the CLI and rotates back to the
///     fixture secret in <c>finally</c>. The fixture collection runs serially, so no other test observes
///     the rotated passwords.
/// </remarks>
[Collection(nameof(ServiceProviderFixture))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal")]
public sealed class AdminRunnerIntegrationTests : IDisposable
{
    private const int UsageError = 64;
    private const int Failure = 1;
    private const string ConnectionStringVar = "BOOQR_ADMIN_CONNECTION_STRING";
    private const string MigratorUsernameVar = "BOOQR_MIGRATOR_USERNAME";
    private const string MigratorPasswordVar = "BOOQR_MIGRATOR_PASSWORD";
    private const string MasterSecretVar = "BOOQR_TENANT_MASTER_SECRET";
    private const string NewMasterSecretVar = "BOOQR_TENANT_MASTER_SECRET_NEW";

    private readonly ServiceProviderFixture _fixture;
    private readonly Dictionary<string, string?> _originalValues = new(StringComparer.Ordinal);
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Process-wide console writers are borrowed and restored, not owned.")]
    private readonly TextWriter _originalOut = Console.Out;
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Process-wide console writers are borrowed and restored, not owned.")]
    private readonly TextWriter _originalError = Console.Error;
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public AdminRunnerIntegrationTests(ServiceProviderFixture fixture)
    {
        _fixture = fixture;
        foreach (var name in new[] { ConnectionStringVar, MigratorUsernameVar, MigratorPasswordVar, MasterSecretVar, NewMasterSecretVar })
        {
            SetEnv(name + "_FILE", null);
        }

        SetEnv(ConnectionStringVar, fixture.BaseConnectionString);
        SetEnv(MigratorUsernameVar, "booqr_migrator");
        SetEnv(MigratorPasswordVar, ServiceProviderFixture.MigratorPassword);
        SetEnv(MasterSecretVar, ServiceProviderFixture.MasterSecret);
        SetEnv(NewMasterSecretVar, null);
        Console.SetOut(_out);
        Console.SetError(_error);
    }

    public void Dispose()
    {
        Console.SetOut(_originalOut);
        Console.SetError(_originalError);
        _out.Dispose();
        _error.Dispose();
        foreach ((var name, var value) in _originalValues)
        {
            Environment.SetEnvironmentVariable(name, value);
        }
    }

    [Fact]
    public async Task GIVEN_MigratedDatabase_WHEN_Migrate_THEN_SucceedsIdempotently()
    {
        var exitCode = await AdminRunner.RunAsync(["--migrate"]);

        Assert.Equal(0, exitCode);
        Assert.Contains("Migrations applied", _out.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GIVEN_WrongMigratorPassword_WHEN_Migrate_THEN_Failure()
    {
        SetEnv(MigratorPasswordVar, Guid.NewGuid().ToString("N"));

        var exitCode = await AdminRunner.RunAsync(["--migrate"]);

        Assert.Equal(Failure, exitCode);
        Assert.Contains("Migration failed", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GIVEN_InvalidSeedEmail_WHEN_Provision_THEN_UsageError()
    {
        SetEnv(MasterSecretVar, NewSecret());

        var exitCode = await AdminRunner.RunAsync(["--provision", NewSlug(), "not-an-email"]);

        Assert.Equal(UsageError, exitCode);
        Assert.Contains("Invalid input", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GIVEN_NewSlug_WHEN_ProvisionRotateStatsDeprovision_THEN_EachCommandSucceeds()
    {
        var slug = NewSlug();
        var secret = NewSecret();
        var rotatedSecret = NewSecret();
        try
        {
            // Provision under a compliant secret: the new tenant role's password derives from it.
            SetEnv(MasterSecretVar, secret);
            Assert.Equal(0, await AdminRunner.RunAsync(["--provision", slug]));
            var provisioned = _out.ToString();
            Assert.Contains($"(slug '{slug}'", provisioned, StringComparison.Ordinal);
            Assert.Contains($"<admin@{slug}.booqr.dk>", provisioned, StringComparison.Ordinal);
            var tenantId = ParseTenantId(provisioned);

            // Rotate every active tenant (fixture tenants included) onto another compliant secret.
            SetEnv(NewMasterSecretVar, rotatedSecret);
            Assert.Equal(0, await AdminRunner.RunAsync(["--rotate"]));
            Assert.Contains("Rotated ", _out.ToString(), StringComparison.Ordinal);

            // Stats logs in as each tenant role, so it needs the secret every role now derives from.
            SetEnv(MasterSecretVar, rotatedSecret);
            Assert.Equal(0, await AdminRunner.RunAsync(["--stats"]));
            Assert.Contains($"  {slug}", _out.ToString(), StringComparison.Ordinal);

            Assert.Equal(0, await AdminRunner.RunAsync(["--deprovision", tenantId.ToString(CultureInfo.InvariantCulture)]));
            Assert.Contains($"Tenant {tenantId} soft-deleted and role", _out.ToString(), StringComparison.Ordinal);

            Assert.Equal(Failure,
                await AdminRunner.RunAsync(["--deprovision", tenantId.ToString(CultureInfo.InvariantCulture)]));
            Assert.Contains($"No active tenant with id {tenantId}", _error.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            // Restore the fixture-derived passwords for every active tenant role.
            await using NpgsqlDataSource migrator = _fixture.CreateMigratorDataSource();
            await new TenantProvisioner(migrator).Rotate(ServiceProviderFixture.MasterSecret, CancellationToken.None);
        }
    }

    private static int ParseTenantId(string output)
    {
        const string prefix = "Provisioned tenant ";
        var start = output.IndexOf(prefix, StringComparison.Ordinal) + prefix.Length;
        var end = output.IndexOf(' ', start, StringComparison.Ordinal);
        return int.Parse(output.AsSpan(start, end - start), CultureInfo.InvariantCulture);
    }

    private static string NewSlug() => $"cli-{Guid.NewGuid():N}"[..32];

    private static string NewSecret() => $"{Guid.NewGuid():N}{Guid.NewGuid():N}";

    private void SetEnv(string name, string? value)
    {
        _originalValues.TryAdd(name, Environment.GetEnvironmentVariable(name));
        Environment.SetEnvironmentVariable(name, value);
    }
}
