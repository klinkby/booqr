namespace Klinkby.Booqr.Infrastructure.Tests.Repositories;

[Collection(nameof(ServiceProviderFixture))]
public sealed class BookingRepositoryTests(ServiceProviderFixture serviceProvider)
{
    private readonly IServiceRepository _services = serviceProvider.Services.GetRequiredService<IServiceRepository>();
    private readonly IBookingRepository _sut = serviceProvider.Services.GetRequiredService<IBookingRepository>();
    private readonly ITransaction _transaction = serviceProvider.Services.GetRequiredService<ITransaction>();
    private readonly IUserRepository _users = serviceProvider.Services.GetRequiredService<IUserRepository>();

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_Booking_WHEN_Add_THEN_CanBeReadBack(Service service, User customer, Booking expected)
    {
        int newId;
        Booking? actual;
        await _transaction.Begin();
        try
        {
            expected = expected with
            {
                ServiceId = await _services.Add(service),
                CustomerId = await _users.Add(customer with { Role = UserRole.Customer })
            };
            newId = await _sut.Add(expected);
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
    public async Task GIVEN_Booking_WHEN_Update_THEN_NotesPersisted(Service service, User customer, Booking booking,
        string notes)
    {
        bool updated;
        Booking? actual;
        await _transaction.Begin();
        try
        {
            booking = booking with
            {
                ServiceId = await _services.Add(service),
                CustomerId = await _users.Add(customer with { Role = UserRole.Customer })
            };
            int id = await _sut.Add(booking);
            Booking current = (await _sut.GetById(id))!;

            updated = await _sut.Update(current with { Notes = notes }, CancellationToken.None);
            actual = await _sut.GetById(id);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.True(updated);
        Assert.Equal(notes, actual!.Notes);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_DeletedBooking_WHEN_Undelete_THEN_BookingIsLiveAgain(Service service, User customer,
        Booking booking)
    {
        bool undeleted;
        Booking? actual;
        await _transaction.Begin();
        try
        {
            booking = booking with
            {
                ServiceId = await _services.Add(service),
                CustomerId = await _users.Add(customer with { Role = UserRole.Customer })
            };
            int id = await _sut.Add(booking);
            await _sut.Delete(id, CancellationToken.None);

            undeleted = await _sut.Undelete(id, CancellationToken.None);
            actual = await _sut.GetById(id);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.True(undeleted);
        Assert.NotNull(actual);
        Assert.Null(actual.Deleted);
    }
}
