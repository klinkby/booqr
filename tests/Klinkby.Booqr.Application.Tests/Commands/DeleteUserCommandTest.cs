namespace Klinkby.Booqr.Application.Tests.Commands;

public class DeleteUserCommandTest
{
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<ICalendarRepository> _calendar = new();
    private readonly Mock<IActivityRecorder> _activityRecorder = new();
    private readonly TimeProvider _timeProvider = TestHelpers.TimeProvider;

    private DeleteUserCommand CreateSut() =>
        new(_users.Object, _calendar.Object, _timeProvider, _activityRecorder.Object,
            NullLogger<DeleteUserCommand>.Instance);

    [Theory]
    [InlineAutoData(-1, true)]
    [InlineAutoData(0, false)]
    public async Task GIVEN_User_WHEN_Execute_THEN_ReturnsTrueOnlyForOtherUsers(int userIncrement, bool expected,
        int userId)
    {
        // Arrange
        AuthenticatedByIdRequest req = new(userId) { User = CreateUser(userId + userIncrement) };

        _users.Setup(x => x.Delete(req.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        DeleteUserCommand sut = CreateSut();

        // Act
        await sut.Execute(req, CancellationToken.None);

        // Assert
        _users.Verify(x => x.Delete(req.Id, It.IsAny<CancellationToken>()),
            expected ? Times.Once : Times.Never);
        _activityRecorder.Verify(x => x.Delete(
                It.Is<ActivityQuery<User>>(u => u.EntityId == req.Id), It.IsAny<CancellationToken>()),
            expected ? Times.Once : Times.Never);
    }

    [Theory]
    [AutoData]
    public async Task GIVEN_UserWithFutureEntries_WHEN_Execute_THEN_ConflictAndNotDeleted(int userId)
    {
        // Arrange
        AuthenticatedByIdRequest req = new(userId) { User = CreateUser(userId - 1) };
        _calendar.Setup(x => x.HasFutureEntries(req.Id, _timeProvider.GetUtcNow().UtcDateTime,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        DeleteUserCommand sut = CreateSut();

        // Act
        Result<bool> result = await sut.Execute(req, CancellationToken.None);

        // Assert
        Fault fault = Assert.IsType<Fault>(result.Value);
        Assert.Equal(Problem.Conflict.HttpStatusCode, fault.Problem.HttpStatusCode);
        _users.Verify(x => x.Delete(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _activityRecorder.VerifyNoOtherCalls();
    }
}
