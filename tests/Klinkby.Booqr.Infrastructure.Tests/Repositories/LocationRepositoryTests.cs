namespace Klinkby.Booqr.Infrastructure.Tests.Repositories;

[Collection(nameof(ServiceProviderFixture))]
public sealed class LocationRepositoryTests(ServiceProviderFixture serviceProvider)
{
    private readonly ILocationRepository _sut = serviceProvider.Services.GetRequiredService<ILocationRepository>();
    private readonly ITransaction _transaction = serviceProvider.Services.GetRequiredService<ITransaction>();

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_Location_WHEN_Add_THEN_CanBeReadBack(Location expected)
    {
        int newId;
        Location? actual;
        await _transaction.Begin();
        try
        {
            newId = await _sut.Add(expected);
            await _sut.Update(expected);
            await _sut.Delete(newId);
            await _sut.Undelete(newId);
            actual = await _sut.GetById(newId);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.InRange(newId, 1, int.MaxValue);
        Assert.Equal(expected with
            {
                Id = actual!.Id,
                Created = actual.Created,
                Modified = actual.Modified,
                Version = actual.Version
            },
            actual);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_AlreadyDeletedLocation_WHEN_Add_THEN_ThrowsInvalidOperation(Location location, DateTime t0)
    {
        Location deleted = location with { Deleted = t0 };
        await _transaction.Begin();
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.Add(deleted));
        }
        finally
        {
            await _transaction.Rollback();
        }
    }
}
