using System.Data;

namespace Klinkby.Booqr.Application.Tests.Commands;

public class AddVacancyCommandTests
{
    private readonly static DateTime StartTime = TestHelpers.TimeProvider.GetUtcNow().UtcDateTime;

    private readonly AddVacancyRequest _query = new(
        42, 1, StartTime, StartTime.AddHours(1))
    {
        User = ApplicationAutoDataAttribute.GetTestUser()
    };

    private readonly Mock<ICalendarRepository> _repoMock = new();
    private readonly Mock<ITransaction> _transactionMock = new();
    private readonly Mock<IActivityRecorder> _activityRecorder = new();

    [Theory]
    [ApplicationAutoData]
    public async Task GIVEN_Conflicts_BookingConflict_WHEN_AddCalendarEvent_THEN_Throws(CalendarEvent e1, CalendarEvent e2)
    {
        int? bookingId = 666;
        int locationId = 1;
        List<CalendarEvent> events =
        [
            e1 with { EmployeeId = _query.EmployeeId ?? 0, LocationId = _query.LocationId, BookingId = null, StartTime = _query.StartTime, EndTime = _query.EndTime },
            e2 with { EmployeeId = _query.EmployeeId ?? 0, LocationId = locationId, BookingId = bookingId, StartTime = _query.StartTime, EndTime = _query.EndTime }
        ];
        var sut = new AddVacancyCommand(_repoMock.Object, _transactionMock.Object, _activityRecorder.Object,
            NullLogger<AddVacancyCommand>.Instance);

        Result<int> result = await sut.AddCalendarEvent(_query, events, 0, CancellationToken.None);
        Assert.IsType<Fault>(result.Value);
    }

    [Theory]
    [ApplicationAutoData]
    public async Task GIVEN_Conflicts_LocationConflict_WHEN_AddCalendarEvent_THEN_Throws(CalendarEvent e1, CalendarEvent e2)
    {
        int? bookingId = null;
        int locationId = 2;
        List<CalendarEvent> events =
        [
            e1 with { EmployeeId = _query.EmployeeId ?? 0, LocationId = _query.LocationId, BookingId = null, StartTime = _query.StartTime, EndTime = _query.EndTime },
            e2 with { EmployeeId = _query.EmployeeId ?? 0, LocationId = locationId, BookingId = bookingId, StartTime = _query.StartTime, EndTime = _query.EndTime }
        ];
        var sut = new AddVacancyCommand(_repoMock.Object, _transactionMock.Object, _activityRecorder.Object,
            NullLogger<AddVacancyCommand>.Instance);

        Result<int> result = await sut.AddCalendarEvent(_query, events, 0, CancellationToken.None);
        Assert.IsType<Fault>(result.Value);
    }

    [Theory]
    [ApplicationAutoData]
    public async Task GIVEN_AdjacentEventAtOtherLocation_WHEN_AddCalendarEvent_THEN_CreatesNewVacancy(CalendarEvent adjacent)
    {
        // Arrange - existing slot at location 2 ends exactly when the request starts
        adjacent = adjacent with
        {
            Id = 501,
            EmployeeId = _query.EmployeeId ?? 0,
            LocationId = 2,
            BookingId = null,
            StartTime = _query.StartTime.AddHours(-1),
            EndTime = _query.StartTime
        };
        List<CalendarEvent> events = [adjacent];
        _repoMock.Setup(x => x.Add(It.IsAny<CalendarEvent>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(777);
        var sut = new AddVacancyCommand(_repoMock.Object, _transactionMock.Object,
            _activityRecorder.Object, NullLogger<AddVacancyCommand>.Instance);

        // Act
        var result = await sut.AddCalendarEvent(_query, events, _query.EmployeeId ?? 0, CancellationToken.None);

        // Assert
        Assert.Equal(777, result);
        _repoMock.Verify(x => x.Add(It.IsAny<CalendarEvent>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [ApplicationAutoData]
    public async Task GIVEN_CompletelyCovered_WHEN_AddCalendarEvent_THEN_ReturnsExistingId(CalendarEvent coveringEvent)
    {
        // Arrange
        coveringEvent = coveringEvent with
        {
            Id = 100,
            EmployeeId = _query.EmployeeId ?? 0,
            LocationId = _query.LocationId,
            BookingId = null,
            StartTime = _query.StartTime.AddHours(-1),
            EndTime = _query.EndTime.AddHours(1)
        };
        List<CalendarEvent> events = [coveringEvent];

        var sut = new AddVacancyCommand(_repoMock.Object, _transactionMock.Object, _activityRecorder.Object,
            NullLogger<AddVacancyCommand>.Instance);

        // Act
        var result = await sut.AddCalendarEvent(_query, events, _query.EmployeeId ?? 0, CancellationToken.None);

        // Assert
        Assert.Equal(coveringEvent.Id, result);
        _repoMock.Verify(x => x.Add(It.IsAny<CalendarEvent>(), It.IsAny<CancellationToken>()), Times.Never);
        _repoMock.Verify(x => x.Update(It.IsAny<CalendarEvent>(), It.IsAny<CancellationToken>()), Times.Never);
        _repoMock.Verify(x => x.Delete(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [ApplicationAutoData]
    public async Task GIVEN_CompletelyOverlapped_WHEN_AddCalendarEvent_THEN_DeletesOverlappedAndCreatesNew(CalendarEvent overlapped1, CalendarEvent overlapped2)
    {
        // Arrange
        overlapped1 = overlapped1 with { Id = 101, EmployeeId = _query.EmployeeId ?? 0, LocationId = _query.LocationId, BookingId = null, StartTime = _query.StartTime.AddMinutes(15), EndTime = _query.StartTime.AddMinutes(30) };
        overlapped2 = overlapped2 with { Id = 102, EmployeeId = _query.EmployeeId ?? 0, LocationId = _query.LocationId, BookingId = null, StartTime = _query.StartTime.AddMinutes(35), EndTime = _query.StartTime.AddMinutes(50) };
        List<CalendarEvent> events = [overlapped1, overlapped2];

        _repoMock.Setup(x => x.Add(It.IsAny<CalendarEvent>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(999);

        var sut = new AddVacancyCommand(_repoMock.Object, _transactionMock.Object, _activityRecorder.Object,
            NullLogger<AddVacancyCommand>.Instance);

        // Act
        var result = await sut.AddCalendarEvent(_query, events, _query.EmployeeId ?? 0, CancellationToken.None);

        // Assert
        Assert.Equal(999, result);
        _repoMock.Verify(x => x.Delete(overlapped1.Id, It.IsAny<CancellationToken>()), Times.Once);
        _repoMock.Verify(x => x.Delete(overlapped2.Id, It.IsAny<CancellationToken>()), Times.Once);
        _repoMock.Verify(x => x.Add(It.IsAny<CalendarEvent>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [ApplicationAutoData]
    public async Task GIVEN_TwoIntersectingEvents_WHEN_AddCalendarEvent_THEN_CombinesIntoOne(CalendarEvent endOfEvent, CalendarEvent startOfEvent)
    {
        // Arrange - request spans 10:00-11:00, endOf ends at 10:00, startOf starts at 11:00
        endOfEvent = endOfEvent with { Id = 201, EmployeeId = _query.EmployeeId ?? 0, LocationId = _query.LocationId, BookingId = null, StartTime = _query.StartTime.AddHours(-1), EndTime = _query.StartTime };
        startOfEvent = startOfEvent with { Id = 202, EmployeeId = _query.EmployeeId ?? 0, LocationId = _query.LocationId, BookingId = null, StartTime = _query.EndTime, EndTime = _query.EndTime.AddHours(1) };
        List<CalendarEvent> events = [endOfEvent, startOfEvent];

        var sut = new AddVacancyCommand(_repoMock.Object, _transactionMock.Object, _activityRecorder.Object,
            NullLogger<AddVacancyCommand>.Instance);

        // Act
        var result = await sut.AddCalendarEvent(_query, events, _query.EmployeeId ?? 0, CancellationToken.None);

        // Assert
        Assert.Equal(endOfEvent.Id, result);
        _repoMock.Verify(x => x.Delete(startOfEvent.Id, It.IsAny<CancellationToken>()), Times.Once);
        _repoMock.Verify(x => x.Update(It.Is<CalendarEvent>(e =>
            e.Id == endOfEvent.Id &&
            e.StartTime == endOfEvent.StartTime &&
            e.EndTime == startOfEvent.EndTime), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [ApplicationAutoData]
    public async Task GIVEN_IntersectsEndOf_WHEN_AddCalendarEvent_THEN_ExtendsEndOfEvent(CalendarEvent endOfEvent)
    {
        // Arrange - request spans 10:00-11:00, existing event ends at 10:00
        endOfEvent = endOfEvent with { Id = 301, EmployeeId = _query.EmployeeId ?? 0, LocationId = _query.LocationId, BookingId = null, StartTime = _query.StartTime.AddHours(-1), EndTime = _query.StartTime };
        List<CalendarEvent> events = [endOfEvent];

        var sut = new AddVacancyCommand(_repoMock.Object, _transactionMock.Object, _activityRecorder.Object,
            NullLogger<AddVacancyCommand>.Instance);

        // Act
        var result = await sut.AddCalendarEvent(_query, events, _query.EmployeeId ?? 0, CancellationToken.None);

        // Assert
        Assert.Equal(endOfEvent.Id, result);
        _repoMock.Verify(x => x.Update(It.Is<CalendarEvent>(e =>
            e.Id == endOfEvent.Id &&
            e.StartTime == endOfEvent.StartTime &&
            e.EndTime == _query.EndTime), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [ApplicationAutoData]
    public async Task GIVEN_IntersectsStartOf_WHEN_AddCalendarEvent_THEN_ExtendsStartOfEvent(CalendarEvent startOfEvent)
    {
        // Arrange - request spans 10:00-11:00, existing event starts at 11:00
        startOfEvent = startOfEvent with { Id = 401, EmployeeId = _query.EmployeeId ?? 0, LocationId = _query.LocationId, BookingId = null, StartTime = _query.EndTime, EndTime = _query.EndTime.AddHours(1) };
        List<CalendarEvent> events = [startOfEvent];

        var sut = new AddVacancyCommand(_repoMock.Object, _transactionMock.Object, _activityRecorder.Object,
            NullLogger<AddVacancyCommand>.Instance);

        // Act
        var result = await sut.AddCalendarEvent(_query, events, _query.EmployeeId ?? 0, CancellationToken.None);

        // Assert
        Assert.Equal(startOfEvent.Id, result);
        _repoMock.Verify(x => x.Update(It.Is<CalendarEvent>(e =>
            e.Id == startOfEvent.Id &&
            e.StartTime == _query.StartTime &&
            e.EndTime == startOfEvent.EndTime), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GIVEN_NoConflictsOrIntersections_WHEN_AddCalendarEvent_THEN_CreatesNewVacancy()
    {
        // Arrange
        List<CalendarEvent> events = [];

        _repoMock.Setup(x => x.Add(It.IsAny<CalendarEvent>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(555);

        var sut = new AddVacancyCommand(_repoMock.Object, _transactionMock.Object, _activityRecorder.Object,
            NullLogger<AddVacancyCommand>.Instance);

        // Act
        var result = await sut.AddCalendarEvent(_query, events, _query.EmployeeId ?? 0, CancellationToken.None);

        // Assert
        Assert.Equal(555, result);
        _repoMock.Verify(x => x.Add(It.Is<CalendarEvent>(e =>
            e.EmployeeId == _query.EmployeeId &&
            e.LocationId == _query.LocationId &&
            e.StartTime == _query.StartTime &&
            e.EndTime == _query.EndTime &&
            e.BookingId == null), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [ApplicationAutoData]
    public async Task GIVEN_NoEmployeeAndFreeSlot_WHEN_Execute_THEN_CreatesForCallerCommitsAndRecordsActivity(int newId)
    {
        AddVacancyRequest request = _query with { EmployeeId = null };
        _repoMock.Setup(x => x.GetRange(request.StartTime, request.EndTime, It.IsAny<IPageQuery>(), true, true,
                It.IsAny<CancellationToken>()))
            .Returns(Yield<CalendarEvent>());
        _repoMock.Setup(x => x.Add(It.IsAny<CalendarEvent>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(newId);
        var sut = new AddVacancyCommand(_repoMock.Object, _transactionMock.Object, _activityRecorder.Object,
            NullLogger<AddVacancyCommand>.Instance);

        Result<int> result = await sut.Execute(request, CancellationToken.None);

        Success<int> success = Assert.IsType<Success<int>>(result.Value);
        Assert.Equal(newId, success.Value);
        _repoMock.Verify(x => x.Add(It.Is<CalendarEvent>(e => e.EmployeeId == request.AuthenticatedUserId),
            It.IsAny<CancellationToken>()), Times.Once);
        _transactionMock.Verify(x => x.Begin(IsolationLevel.RepeatableRead, It.IsAny<CancellationToken>()), Times.Once);
        _transactionMock.Verify(x => x.Commit(It.IsAny<CancellationToken>()), Times.Once);
        _transactionMock.Verify(x => x.Rollback(It.IsAny<CancellationToken>()), Times.Never);
        _activityRecorder.Verify(x => x.Add(
            It.Is<ActivityQuery<CalendarEvent>>(q => q.UserId == request.AuthenticatedUserId && q.EntityId == newId),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [ApplicationAutoData]
    public async Task GIVEN_BookedEventInRange_WHEN_Execute_THEN_ConflictAndRollback(CalendarEvent booked, int bookingId)
    {
        booked = booked with
        {
            EmployeeId = _query.EmployeeId ?? 0,
            LocationId = _query.LocationId,
            BookingId = bookingId,
            StartTime = _query.StartTime,
            EndTime = _query.EndTime
        };
        _repoMock.Setup(x => x.GetRange(_query.StartTime, _query.EndTime, It.IsAny<IPageQuery>(), true, true,
                It.IsAny<CancellationToken>()))
            .Returns(Yield(booked));
        var sut = new AddVacancyCommand(_repoMock.Object, _transactionMock.Object, _activityRecorder.Object,
            NullLogger<AddVacancyCommand>.Instance);

        Result<int> result = await sut.Execute(_query, CancellationToken.None);

        Fault fault = Assert.IsType<Fault>(result.Value);
        Assert.Equal(Problem.Conflict.HttpStatusCode, fault.Problem.HttpStatusCode);
        _transactionMock.Verify(x => x.Rollback(It.IsAny<CancellationToken>()), Times.Once);
        _transactionMock.Verify(x => x.Commit(It.IsAny<CancellationToken>()), Times.Never);
        _repoMock.Verify(x => x.Add(It.IsAny<CalendarEvent>(), It.IsAny<CancellationToken>()), Times.Never);
        _activityRecorder.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GIVEN_RepositoryThrows_WHEN_Execute_THEN_RollsBackAndRethrows()
    {
        InvalidOperationException failure = new("calendar unavailable");
        _repoMock.Setup(x => x.GetRange(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<IPageQuery>(), true, true,
                It.IsAny<CancellationToken>()))
            .Throws(failure);
        var sut = new AddVacancyCommand(_repoMock.Object, _transactionMock.Object, _activityRecorder.Object,
            NullLogger<AddVacancyCommand>.Instance);

        InvalidOperationException thrown =
            await Assert.ThrowsAsync<InvalidOperationException>(() => sut.Execute(_query, CancellationToken.None));

        Assert.Same(failure, thrown);
        _transactionMock.Verify(x => x.Rollback(It.IsAny<CancellationToken>()), Times.Once);
        _transactionMock.Verify(x => x.Commit(It.IsAny<CancellationToken>()), Times.Never);
    }
}
