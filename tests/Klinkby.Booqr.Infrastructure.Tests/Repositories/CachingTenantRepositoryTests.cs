using Dapper;
using Klinkby.Booqr.Infrastructure.Models;
using Klinkby.Booqr.Infrastructure.Repositories;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Klinkby.Booqr.Infrastructure.Tests.Repositories;

[Collection(nameof(ServiceProviderFixture))]
public sealed class CachingTenantRepositoryTests(ServiceProviderFixture serviceProvider)
{
    [Fact]
    public async Task GIVEN_CacheAtCapacity_WHEN_AnotherSlugResolved_THEN_OldestEntryIsEvictedAndReloaded()
    {
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        NpgsqlDataSource registry = serviceProvider.Services.GetRequiredKeyedService<NpgsqlDataSource>(
            RegistryServiceCollectionExtensions.RegistryDataSourceKey);
        CachingTenantRepository sut = new(
            new TenantRepository(registry),
            Options.Create(new RegistrySettings
            {
                ConnectionString = serviceProvider.BaseConnectionString,
                RegistryPassword = "unused-by-direct-construction",
                CacheSize = 1,
            }),
            new FakeTimeProvider());
        // slug is varchar(32); keep the generated value within that bound.
        string evicted = $"ev-{Guid.NewGuid():N}"[..32];
        string other = $"ev-{Guid.NewGuid():N}"[..32];

        // The not-found result for `evicted` is cached; resolving `other` overflows the single-entry
        // cache and must evict `evicted`.
        Assert.Null(await sut.GetBySlug(evicted, cancellation));
        Assert.Null(await sut.GetBySlug(other, cancellation));

        await using NpgsqlConnection admin = await serviceProvider.OpenMigratorConnection(cancellation);
        try
        {
            await admin.ExecuteAsync(
                "insert into public.tenants (slug, db_role, display_name) values (@slug, 'pending', @slug)",
                new { slug = evicted });

            Tenant? resolved = await sut.GetBySlug(evicted, cancellation);

            Assert.NotNull(resolved);
            Assert.Equal(evicted, resolved.Slug);
        }
        finally
        {
            // Soft-delete, mirroring TenantsRepositoryTests (booqr_migrator has no DELETE).
            await admin.ExecuteAsync(
                "update public.tenants set deleted = now() where slug = @slug", new { slug = evicted });
        }
    }
}
