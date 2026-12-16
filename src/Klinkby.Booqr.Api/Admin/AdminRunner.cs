using System.Globalization;
using Klinkby.Booqr.Infrastructure.Services;
using Npgsql;

namespace Klinkby.Booqr.Api.Admin;

/// <summary>
///     Dispatch for admin mode (docs/1-design.md "2b. Admin CLI (admin mode)"), selected by a
///     leading <c>admin</c> argument (the API's <c>Program.cs</c>): <c>admin --migrate</c>,
///     <c>admin --provision &lt;slug&gt;</c>, <c>admin --deprovision &lt;id&gt;</c>,
///     <c>admin --rotate</c>, <c>admin --stats</c>.
/// </summary>
/// <remarks>
///     Part of the <c>admin</c> run-mode of the API image (this project's <c>Admin/</c> folder).
///     The admin mode never starts Kestrel and never touches the web host's DI graph, so the elevated
///     <c>booqr_migrator</c> credentials and tenant master secret never run on a request path — a
///     runtime/composition boundary, not a compile-time assembly boundary.
///     <para>
///     Each command builds its own minimal <see cref="NpgsqlDataSource" /> from environment variables
///     (<see cref="AdminConfig" />) — never a web host, never DI. The provisioning/deprovision/rotation
///     logic lives in <see cref="TenantProvisioner" /> and <see cref="TenantStatsQuery" /> so it can
///     be exercised directly by integration tests without this process-args/env seam.
///     </para>
/// </remarks>
public static class AdminRunner
{
    private const int UsageErrorExitCode = 64; // EX_USAGE (sysexits.h convention)
    private const int FailureExitCode = 1;

    /// <summary>
    ///     Parses the admin subcommand and its arguments, dispatches to the matching command, and
    ///     returns the process exit code. Never starts Kestrel or any web pipeline.
    /// </summary>
    public static async Task<int> RunAsync(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Length == 0)
        {
            await Console.Error.WriteLineAsync(
                "Usage: admin --migrate | --provision <slug> [seedAdminEmail] | --deprovision <id> | --rotate | --stats");
            return UsageErrorExitCode;
        }

        return args[0] switch
        {
            "--migrate" => await Migrate(),
            "--provision" => await Provision(args.ElementAtOrDefault(1), args.ElementAtOrDefault(2)),
            "--deprovision" => await Deprovision(args.ElementAtOrDefault(1)),
            "--rotate" => await Rotate(),
            "--stats" => await Stats(),
            _ => await UnknownCommand(args[0])
        };
    }

    /// <summary>
    ///     Runs <paramref name="command" /> with a migrator data source and maps failures uniformly:
    ///     bad input to <see cref="UsageErrorExitCode" />, config/database/connection errors to
    ///     <see cref="FailureExitCode" />.
    /// </summary>
    private static async Task<int> Run(string verb, Func<NpgsqlDataSource, Task<int>> command)
    {
        try
        {
            await using NpgsqlDataSource migrator = NpgsqlDataSource.Create(AdminConfig.MigratorConnectionString());
            return await command(migrator);
        }
        catch (ArgumentException ex)
        {
            await Console.Error.WriteLineAsync($"Invalid input: {ex.Message}");
            return UsageErrorExitCode;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NpgsqlException)
        {
            await Console.Error.WriteLineAsync($"{verb} failed: {ex.Message}");
            return FailureExitCode;
        }
    }

    /// <summary>Applies pending migrations via <see cref="SchemaMigrator" />, connected as <c>booqr_migrator</c>.</summary>
    private static Task<int> Migrate() =>
        Run("Migration", async migrator =>
        {
            await new SchemaMigrator(migrator).Migrate();
            await Console.Out.WriteLineAsync("Migrations applied. RLS coverage guard passed.");
            return 0;
        });

    /// <summary>
    ///     Provisions a new tenant (registry row, role, seed admin user), then emits the seeded
    ///     admin's id/email to stdout.
    /// </summary>
    private static async Task<int> Provision(string? slug, string? seedAdminEmail)
    {
        if (!SlugValidator.IsValid(slug))
        {
            await Console.Error.WriteLineAsync(
                $"Invalid slug '{slug}'. A slug must be a DNS label matching ^[a-z0-9]([a-z0-9-]{{0,30}}[a-z0-9])?$.");
            return UsageErrorExitCode;
        }

        seedAdminEmail ??= $"admin@{slug}.booqr.dk";

        return await Run("Provisioning", async migrator =>
        {
            TenantLogin login = new(AdminConfig.BaseConnectionString(), AdminConfig.MasterSecret());
            ProvisionResult result = await new TenantProvisioner(migrator).Provision(slug, slug, seedAdminEmail, login);

            await Console.Out.WriteLineAsync($"Provisioned tenant {result.TenantId} (slug '{result.Slug}', role \"{result.DbRole}\").");
            await Console.Out.WriteLineAsync($"Seeded admin user id {result.SeedAdminUserId} <{result.SeedAdminEmail}>.");
            await Console.Out.WriteLineAsync(
                $"Activate the admin via the password-reset flow on https://{slug}.booqr.dk (POST /api/users/reset-password).");
            return 0;
        });
    }

    /// <summary>Soft-deletes a tenant and drops its role.</summary>
    private static async Task<int> Deprovision(string? tenantIdArg)
    {
        if (!int.TryParse(tenantIdArg, CultureInfo.InvariantCulture, out var tenantId))
        {
            await Console.Error.WriteLineAsync($"Invalid tenant id '{tenantIdArg}'. Must be an integer.");
            return UsageErrorExitCode;
        }

        return await Run("Deprovisioning", async migrator =>
        {
            DeprovisionOutcome outcome = await new TenantProvisioner(migrator).Deprovision(tenantId);

            switch (outcome)
            {
                case DeprovisionOutcome.NotFound:
                    await Console.Error.WriteLineAsync($"No active tenant with id {tenantId} found.");
                    return FailureExitCode;
                case DeprovisionOutcome.DeprovisionedRoleAlreadyDropped:
                    await Console.Out.WriteLineAsync(
                        $"Tenant {tenantId} soft-deleted. Role \"t_{tenantId}\" was already dropped.");
                    return 0;
                // case DeprovisionOutcome.Deprovisioned:
                default:
                    await Console.Out.WriteLineAsync($"Tenant {tenantId} soft-deleted and role \"t_{tenantId}\" dropped.");
                    return 0;
            }
        });
    }

    /// <summary>Rotates every tenant role's derived password under a new master secret.</summary>
    private static Task<int> Rotate() =>
        Run("Rotation", async migrator =>
        {
            var rotated = await new TenantProvisioner(migrator).Rotate(AdminConfig.NewMasterSecret());
            await Console.Out.WriteLineAsync($"Rotated {rotated} tenant role password(s).");
            return 0;
        });

    /// <summary>Prints per-tenant user counts by role and recent live bookings for every active tenant.</summary>
    private static Task<int> Stats() =>
        Run("Stats", async migrator =>
        {
            TenantLogin login = new(AdminConfig.BaseConnectionString(), AdminConfig.MasterSecret());
            var stats = await TenantStatsQuery.Run(migrator, login);
            if (stats.Count == 0)
            {
                await Console.Out.WriteLineAsync("No active tenants.");
                return 0;
            }

            var slugWidth = Math.Max(4, stats.Max(s => s.Slug.Length));
            await Console.Out.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                $"{"Id",5}  {"Slug".PadRight(slugWidth)}  {"Created",-10}  {"Admins",6}  {"Employees",9}  {"Customers",9}  {"Bookings",8}"));
            foreach (TenantStats s in stats)
            {
                await Console.Out.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                    $"{s.TenantId,5}  {s.Slug.PadRight(slugWidth)}  {s.Created.UtcDateTime:yyyy-MM-dd}  {s.Admins,6}  {s.Employees,9}  {s.Customers,9}  {s.Bookings,8}"));
            }

            return 0;
        });

    private static async Task<int> UnknownCommand(string command)
    {
        await Console.Error.WriteLineAsync($"Unknown admin command '{command}'.");
        return UsageErrorExitCode;
    }
}
