using Npgsql;

namespace Klinkby.Booqr.Api.Admin;

/// <summary>One active tenant's row in <see cref="TenantStatsQuery.Run" />.</summary>
/// <param name="TenantId">The tenant id.</param>
/// <param name="Slug">The tenant's public slug.</param>
/// <param name="Created">When the tenant was registered.</param>
/// <param name="Admins">Current non-deleted Admin users.</param>
/// <param name="Employees">Current non-deleted Employee users.</param>
/// <param name="Customers">Current non-deleted Customer users.</param>
/// <param name="Bookings">Live bookings with a live slot starting in the past 30 days.</param>
public sealed record TenantStats(
    int TenantId, string Slug, DateTimeOffset Created, long Admins, long Employees, long Customers, long Bookings);

/// <summary>Per-tenant usage statistics for the admin <c>--stats</c> command.</summary>
public static class TenantStatsQuery
{
    /// <summary>
    ///     Lists every active tenant with its live user counts per role and the number of live
    ///     bookings that started in the past 30 days. Tenants are read as <c>booqr_migrator</c>; the
    ///     counts are read per tenant as the tenant's own role, so RLS scopes every query (the
    ///     migrator is NOBYPASSRLS and cannot read <c>app.*</c> rows).
    /// </summary>
    public static async Task<IReadOnlyList<TenantStats>> Run(
        NpgsqlDataSource migratorDataSource, TenantLogin login, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(migratorDataSource);
        ArgumentNullException.ThrowIfNull(login);

        List<(int Id, string Slug, DateTimeOffset Created)> tenants = [];
        await using (NpgsqlConnection readConnection = await migratorDataSource.OpenConnectionAsync(cancellation))
        await using (NpgsqlCommand select = new(
                         "select id, slug, created from public.tenants where deleted is null order by id",
                         readConnection))
        await using (NpgsqlDataReader reader = await select.ExecuteReaderAsync(cancellation))
        {
            while (await reader.ReadAsync(cancellation))
            {
                tenants.Add((reader.GetInt32(0), reader.GetString(1), await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellation)));
            }
        }

        List<TenantStats> stats = [];
        foreach (var (id, slug, created) in tenants)
        {
            await using NpgsqlConnection tenantConnection = await login.OpenConnection(id, cancellation);
            await using NpgsqlCommand count = new(
                """
                select count(*) filter (where role = $1),
                       count(*) filter (where role = $2),
                       count(*) filter (where role = $3),
                       (select count(distinct b.id)
                        from bookings b
                        join calendar c on c.bookingid = b.id
                        where b.deleted is null and c.deleted is null
                          and c.starttime >= now() - interval '30 days' and c.starttime < now())
                from users
                where deleted is null
                """, tenantConnection);
            count.Parameters.Add(new NpgsqlParameter<string> { TypedValue = Core.UserRole.Admin });
            count.Parameters.Add(new NpgsqlParameter<string> { TypedValue = Core.UserRole.Employee });
            count.Parameters.Add(new NpgsqlParameter<string> { TypedValue = Core.UserRole.Customer });

            await using NpgsqlDataReader counts = await count.ExecuteReaderAsync(cancellation);
            await counts.ReadAsync(cancellation);
            stats.Add(new TenantStats(
                id, slug, created,
                counts.GetInt64(0), counts.GetInt64(1), counts.GetInt64(2), counts.GetInt64(3)));
        }

        return stats;
    }
}
