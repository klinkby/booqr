using Dapper;
using Klinkby.Booqr.Infrastructure.Services;
using Npgsql;

namespace Klinkby.Booqr.Infrastructure.Tests.Services;

[Collection(nameof(ServiceProviderFixture))]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
    Justification = "Test-only DDL uses a generated GUID-based table name, never user input.")]
public sealed class SchemaMigratorTests(ServiceProviderFixture serviceProvider)
{
    [Fact]
    public async Task GIVEN_AllMigrationsApplied_WHEN_MigrateRunsAgain_THEN_NoMigrationIsReapplied()
    {
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        long before;
        await using (NpgsqlConnection admin = await serviceProvider.OpenMigratorConnection(cancellation))
        {
            before = await admin.ExecuteScalarAsync<long>("select count(*) from public.schema_migrations");
        }

        await using (NpgsqlDataSource migrator = serviceProvider.CreateMigratorDataSource())
        {
            SchemaMigrator sut = new(migrator);
            await sut.Migrate(cancellation);
        }

        long after;
        await using (NpgsqlConnection admin = await serviceProvider.OpenMigratorConnection(cancellation))
        {
            after = await admin.ExecuteScalarAsync<long>("select count(*) from public.schema_migrations");
        }

        Assert.True(before > 0);
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task GIVEN_AppTableWithoutForcedRls_WHEN_Migrate_THEN_RlsGuardRejectsTable()
    {
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        string table = $"rls_probe_{Guid.NewGuid():N}";
        await using NpgsqlConnection admin = await serviceProvider.OpenMigratorConnection(cancellation);
        await using (NpgsqlCommand create = new($"create table app.{table} (id integer)", admin))
        {
            await create.ExecuteNonQueryAsync(cancellation);
        }

        try
        {
            await using NpgsqlDataSource migrator = serviceProvider.CreateMigratorDataSource();
            SchemaMigrator sut = new(migrator);

            InvalidOperationException ex =
                await Assert.ThrowsAsync<InvalidOperationException>(() => sut.Migrate(cancellation));

            Assert.Contains(table, ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            await using NpgsqlCommand drop = new($"drop table if exists app.{table}", admin);
            await drop.ExecuteNonQueryAsync(cancellation);
        }
    }

    [Fact]
    public async Task GIVEN_BatchRoleWithoutSlugGrant_WHEN_Migrate_THEN_FailsWithGrantStatement()
    {
        const string grant = "grant select (slug) on public.tenants to booqr_batch;";
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        await using NpgsqlConnection superuser = await serviceProvider.OpenSuperuserConnection(cancellation);
        await superuser.ExecuteAsync("revoke select (slug) on public.tenants from booqr_batch");

        try
        {
            await using NpgsqlDataSource migrator = serviceProvider.CreateMigratorDataSource();
            SchemaMigrator sut = new(migrator);

            InvalidOperationException ex =
                await Assert.ThrowsAsync<InvalidOperationException>(() => sut.Migrate(cancellation));

            Assert.EndsWith(grant, ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            await superuser.ExecuteAsync(grant);
        }
    }
}
