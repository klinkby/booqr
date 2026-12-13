using Npgsql;

namespace Klinkby.Booqr.Infrastructure.Tests.Repositories;

[Collection(nameof(ServiceProviderFixture))]
public sealed class CalendarRepositoryTests(ServiceProviderFixture serviceProvider)
{
    private readonly ILocationRepository
        _locations = serviceProvider.Services.GetRequiredService<ILocationRepository>();

    private readonly IBookingRepository _bookings = serviceProvider.Services.GetRequiredService<IBookingRepository>();
    private readonly IServiceRepository _services = serviceProvider.Services.GetRequiredService<IServiceRepository>();
    private readonly ICalendarRepository _sut = serviceProvider.Services.GetRequiredService<ICalendarRepository>();
    private readonly ITransaction _transaction = serviceProvider.Services.GetRequiredService<ITransaction>();
    private readonly IUserRepository _users = serviceProvider.Services.GetRequiredService<IUserRepository>();

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_EventsOverlaps_WhenAddingSameEmployee_THEN_ConstraintFails(Location location, User employee,
        DateTime startDate,
        TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        await _transaction.Begin(CancellationToken.None);
        try
        {
            var employeeId = await _users.Add(employee with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            await _sut.Add(new CalendarEvent(employeeId, locationId, null, startDate,
                endDate));
            PostgresException ex = await Assert.ThrowsAsync<PostgresException>(() =>
                _sut.Add(new CalendarEvent(employeeId, locationId, null, startDate, endDate))
            );
            Assert.Equal("no_overlapping_events", ex.ConstraintName);
        }
        finally
        {
            await _transaction.Rollback(CancellationToken.None);
        }
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_EventsOverlaps_WhenUndeletingSameEmployee_THEN_ConstraintFails(User employee,
        Location location, DateTime startDate,
        TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        await _transaction.Begin(CancellationToken.None);
        try
        {
            var employeeId = await _users.Add(employee with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            var eventId = await _sut.Add(new CalendarEvent(employeeId, locationId, null,
                startDate, endDate));
            await _sut.Delete(eventId);
            await _sut.Add(new CalendarEvent(employeeId, locationId, null, startDate,
                endDate));
            PostgresException ex = await Assert.ThrowsAsync<PostgresException>(() =>
                _sut.Undelete(eventId)
            );
            Assert.Equal("no_overlapping_events", ex.ConstraintName);
        }
        finally
        {
            await _transaction.Rollback(CancellationToken.None);
        }
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_AdjacentEvent_WhenAddingSameEmployee_THEN_Succeeds(User employee, Location location,
        DateTime startDate, TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        await _transaction.Begin(CancellationToken.None);
        try
        {
            var employeeId = await _users.Add(employee with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            await _sut.Add(new CalendarEvent(employeeId, locationId, null, default,
                startDate));
            await _sut.Add(new CalendarEvent(employeeId, locationId, null, startDate,
                endDate));
        }
        finally
        {
            await _transaction.Rollback(CancellationToken.None);
        }
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_EventsOverlaps_WhenAddingAdjacent_THEN_Succeeds(User employee1, User employee2,
        Location location, DateTime startDate, TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        await _transaction.Begin(CancellationToken.None);
        try
        {
            var employeeId1 = await _users.Add(employee1 with { Role = UserRole.Employee });
            var employeeId2 = await _users.Add(employee2 with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            await _sut.Add(new CalendarEvent(employeeId1, locationId,
                null, startDate, endDate));
            await _sut.Add(new CalendarEvent(employeeId2, locationId,
                null, startDate, endDate));
        }
        finally
        {
            await _transaction.Rollback(CancellationToken.None);
        }
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_EventsOverlaps_WhenAddingDeleted_THEN_Succeeds(User employee, Location location,
        DateTime startDate, TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        await _transaction.Begin();
        try
        {
            var employeeId = await _users.Add(employee with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            var eventId = await _sut.Add(new CalendarEvent(employeeId, locationId, null,
                startDate, endDate));
            await _sut.Delete(eventId);
            await _sut.Add(new CalendarEvent(employeeId, locationId, null, startDate,
                endDate));
        }
        finally
        {
            await _transaction.Rollback();
        }
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_EventsOverlaps_WhenModifyingToSameEmployee_THEN_ConstraintFails(User employee1,
        User employee2, Location location, DateTime startDate,
        TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        await _transaction.Begin(CancellationToken.None);
        try
        {
            var employeeId1 = await _users.Add(employee1 with { Role = UserRole.Employee });
            var employeeId2 = await _users.Add(employee2 with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            await _sut.Add(new CalendarEvent(employeeId1, locationId,
                null, startDate, endDate));
            CalendarEvent modifiedEvent = new(employeeId2, locationId,
                null, startDate, endDate);
            var eventId = await _sut.Add(modifiedEvent);
            PostgresException ex = await Assert.ThrowsAsync<PostgresException>(() =>
                _sut.Update(modifiedEvent with { Id = eventId, EmployeeId = employeeId1 })
            );
            Assert.Equal("no_overlapping_events", ex.ConstraintName);
        }
        finally
        {
            await _transaction.Rollback(CancellationToken.None);
        }
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_EmptyEvent_WhenAdding_THEN_ConstraintFails(User employee, Location location,
        DateTime startDate)
    {
        await _transaction.Begin(CancellationToken.None);
        try
        {
            var employeeId = await _users.Add(employee with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            PostgresException ex = await Assert.ThrowsAsync<PostgresException>(() =>
                _sut.Add(new CalendarEvent(employeeId, locationId,
                    null, startDate, startDate))
            );
            Assert.Equal("valid_time_range", ex.ConstraintName);
        }
        finally
        {
            await _transaction.Rollback(CancellationToken.None);
        }
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_GetById_THEN_Succeeds(User employee, Location location, DateTime startDate,
        TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        CalendarEvent? actual;
        int id;
        CalendarEvent? calendarEvent;
        await _transaction.Begin(CancellationToken.None);
        try
        {
            var employeeId = await _users.Add(employee with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            calendarEvent = new CalendarEvent(employeeId, locationId,
                null, startDate, endDate);
            id = await _sut.Add(calendarEvent);
            actual = await _sut.GetById(id);
        }
        finally
        {
            await _transaction.Rollback(CancellationToken.None);
        }

        Assert.Equal(actual!.Id, id);
        Assert.Equal(calendarEvent.EmployeeId, actual.EmployeeId);
        Assert.Equal(calendarEvent.StartTime, actual.StartTime, TimeSpan.FromMilliseconds(1));
        Assert.Equal(calendarEvent.EndTime, actual.EndTime, TimeSpan.FromMilliseconds(1));
        Assert.NotEqual(actual.Created, default);
        Assert.NotEqual(actual.Modified, default);
        Assert.Null(actual.Deleted);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_GetAll_THEN_Succeeds(User employee1, User employee2, Location location, DateTime startDate,
        TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        await _transaction.Begin(CancellationToken.None);
        try
        {
            var employeeId1 = await _users.Add(employee1 with { Role = UserRole.Employee });
            var employeeId2 = await _users.Add(employee2 with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            var goneId = await _sut.Add(new CalendarEvent(employeeId1,
                locationId, null, startDate, endDate));
            await _sut.Add(new CalendarEvent(employeeId2, locationId,
                null, startDate, endDate));
            await _sut.Delete(goneId);
            await _sut.Add(new CalendarEvent(employeeId1, locationId,
                null, startDate, endDate));

            CalendarEvent[] actual = await _sut.GetAll(new PageQuery()).ToArrayAsync();

            Assert.Equal(2, actual.Length);
            Assert.All(actual, actualItem => Assert.NotEqual(0, actualItem.Id));

            actual = await _sut.GetAll(new PageQuery(Num: 1)).ToArrayAsync();
            Assert.Single(actual);
        }
        finally
        {
            await _transaction.Rollback(CancellationToken.None);
        }
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_GetRange_THEN_Succeeds(User employee, Location location, DateTime startDate,
        TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        await _transaction.Begin(CancellationToken.None);
        try
        {
            var employeeId = await _users.Add(employee with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            await _sut.Add(new CalendarEvent(employeeId, locationId,
                null, default, startDate));
            await _sut.Add(new CalendarEvent(employeeId, locationId,
                null, startDate, endDate));

            CalendarEvent[] actual =
                await _sut.GetRange(default, startDate.AddSeconds(-1), new PageQuery(), true, true).ToArrayAsync();
            Assert.Single(actual);

            actual = await _sut.GetRange(startDate.AddSeconds(1), endDate.AddYears(1), new PageQuery(), true, true)
                .ToArrayAsync();
            Assert.Single(actual);

            actual = await _sut.GetRange(endDate.AddSeconds(1), endDate.AddYears(1), new PageQuery(), true, true)
                .ToArrayAsync();
            Assert.Empty(actual);
        }
        finally
        {
            await _transaction.Rollback(CancellationToken.None);
        }
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_Events_WHEN_HasFutureEvents_THEN_TrueOnlyForLiveFutureEventOfEmployee(
        User employee, User otherEmployee, User deletedEmployee, User pastEmployee, Location location,
        DateTime startDate, TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        bool future;
        bool past;
        bool deleted;
        bool other;
        await _transaction.Begin();
        try
        {
            var employeeId = await _users.Add(employee with { Role = UserRole.Employee });
            var otherId = await _users.Add(otherEmployee with { Role = UserRole.Employee });
            var deletedId = await _users.Add(deletedEmployee with { Role = UserRole.Employee });
            var pastId = await _users.Add(pastEmployee with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            await _sut.Add(new CalendarEvent(employeeId, locationId, null, startDate, endDate));
            await _sut.Add(new CalendarEvent(pastId, locationId, null, startDate, endDate));
            var deletedEventId = await _sut.Add(new CalendarEvent(deletedId, locationId, null, startDate, endDate));
            await _sut.Delete(deletedEventId);

            future = await _sut.HasFutureEvents(employeeId, startDate);
            past = await _sut.HasFutureEvents(pastId, endDate.Add(duration));
            deleted = await _sut.HasFutureEvents(deletedId, startDate);
            other = await _sut.HasFutureEvents(otherId, startDate);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.True(future);
        Assert.False(past);
        Assert.False(deleted);
        Assert.False(other);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_Entries_WHEN_HasFutureEntries_THEN_TrueOnlyForLiveFutureEntryOfEmployeeOrCustomer(
        Service service, Location location, User employee, User customer, User otherCustomer,
        User deletedBookingCustomer, User pastCustomer, Booking booking, DateTime t0, TimeSpan duration)
    {
        bool asCustomer;
        bool asEmployee;
        bool past;
        bool deleted;
        bool other;
        await _transaction.Begin();
        try
        {
            var serviceId = await _services.Add(service);
            var locationId = await _locations.Add(location);
            var employeeId = await _users.Add(employee with { Role = UserRole.Employee });
            var customerId = await _users.Add(customer with { Role = UserRole.Customer });
            var otherId = await _users.Add(otherCustomer with { Role = UserRole.Customer });
            var deletedId = await _users.Add(deletedBookingCustomer with { Role = UserRole.Customer });
            var pastId = await _users.Add(pastCustomer with { Role = UserRole.Customer });

            async Task<int> AddBooked(int forCustomerId, DateTime start)
            {
                var bookingId = await _bookings.Add(booking with { CustomerId = forCustomerId, ServiceId = serviceId });
                await _sut.Add(new CalendarEvent(employeeId, locationId, bookingId, start, start.Add(duration)));
                return bookingId;
            }

            await AddBooked(customerId, t0);
            await AddBooked(pastId, t0.Add(duration));
            await _bookings.Delete(await AddBooked(deletedId, t0.Add(2 * duration)), CancellationToken.None);

            asCustomer = await _sut.HasFutureEntries(customerId, t0);
            asEmployee = await _sut.HasFutureEntries(employeeId, t0);
            past = await _sut.HasFutureEntries(pastId, t0.Add(3 * duration));
            deleted = await _sut.HasFutureEntries(deletedId, t0);
            other = await _sut.HasFutureEntries(otherId, t0);
        }
        finally
        {
            await _transaction.Rollback();
        }

        Assert.True(asCustomer);
        Assert.True(asEmployee);
        Assert.False(past);
        Assert.False(deleted);
        Assert.False(other);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_EventLinkedToBooking_WHEN_GetByBookingId_THEN_ReturnsOnlyLiveEvent(User employee,
        Location location, Service service, User customer, Booking booking, DateTime startDate, TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        CalendarEvent? actual;
        CalendarEvent? unknown;
        CalendarEvent? afterDelete;
        int bookingId;
        int eventId;
        await _transaction.Begin(CancellationToken.None);
        try
        {
            var employeeId = await _users.Add(employee with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            var serviceId = await _services.Add(service);
            var customerId = await _users.Add(customer with { Role = UserRole.Customer });
            bookingId = await _bookings.Add(booking with { ServiceId = serviceId, CustomerId = customerId });
            eventId = await _sut.Add(new CalendarEvent(employeeId, locationId, bookingId, startDate, endDate));

            actual = await _sut.GetByBookingId(bookingId, CancellationToken.None);
            unknown = await _sut.GetByBookingId(int.MaxValue, CancellationToken.None);
            await _sut.Delete(eventId, CancellationToken.None);
            afterDelete = await _sut.GetByBookingId(bookingId, CancellationToken.None);
        }
        finally
        {
            await _transaction.Rollback(CancellationToken.None);
        }

        Assert.NotNull(actual);
        Assert.Equal(eventId, actual.Id);
        Assert.Equal(bookingId, actual.BookingId);
        Assert.Null(unknown);
        Assert.Null(afterDelete);
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_Event_WHEN_Update_THEN_ChangedEndTimePersisted(User employee, Location location,
        DateTime startDate, TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        DateTime newEndDate = endDate.Add(duration);
        bool updated;
        CalendarEvent? actual;
        await _transaction.Begin(CancellationToken.None);
        try
        {
            var employeeId = await _users.Add(employee with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            var eventId = await _sut.Add(new CalendarEvent(employeeId, locationId, null, startDate, endDate));
            CalendarEvent current = (await _sut.GetById(eventId, CancellationToken.None))!;

            updated = await _sut.Update(current with { EndTime = newEndDate }, CancellationToken.None);
            actual = await _sut.GetById(eventId, CancellationToken.None);
        }
        finally
        {
            await _transaction.Rollback(CancellationToken.None);
        }

        Assert.True(updated);
        Assert.Equal(newEndDate, actual!.EndTime, TimeSpan.FromMilliseconds(1));
    }

    [Theory]
    [IntegrationAutoData]
    public async Task GIVEN_DeletedEvent_WHEN_Undelete_THEN_EventIsLiveAgain(User employee, Location location,
        DateTime startDate, TimeSpan duration)
    {
        DateTime endDate = startDate.Add(duration);
        bool undeleted;
        CalendarEvent? actual;
        await _transaction.Begin(CancellationToken.None);
        try
        {
            var employeeId = await _users.Add(employee with { Role = UserRole.Employee });
            var locationId = await _locations.Add(location);
            var eventId = await _sut.Add(new CalendarEvent(employeeId, locationId, null, startDate, endDate));
            await _sut.Delete(eventId, CancellationToken.None);

            undeleted = await _sut.Undelete(eventId, CancellationToken.None);
            actual = await _sut.GetById(eventId, CancellationToken.None);
        }
        finally
        {
            await _transaction.Rollback(CancellationToken.None);
        }

        Assert.True(undeleted);
        Assert.NotNull(actual);
        Assert.Null(actual.Deleted);
    }
}
