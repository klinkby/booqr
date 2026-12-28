using Klinkby.Booqr.Application.Commands.Statistics;
using Klinkby.Booqr.Application.Util;

namespace Klinkby.Booqr.Application.Tests.Commands;

public class GetTodayStatisticsCommandTests
{
    private readonly Mock<IStatisticsRepository> _statistics = new();

    private GetTodayStatisticsCommand CreateSut() =>
        new(_statistics.Object, TestHelpers.TimeProvider);

    [Theory]
    [ApplicationAutoData]
    public async Task GIVEN_Request_WHEN_Execute_THEN_CallsRepositoryWithTodayRange(TodayStatistics expected)
    {
        // Arrange
        DateTime now = TestHelpers.TimeProvider.GetUtcNow().UtcDateTime;
        DateOnly today = MailTime.LocalDate(now);
        (DateTime from, DateTime to) = MailTime.DayRangeUtc(today);

        _statistics.Setup(x => x.GetToday(from, to, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected)
            .Verifiable();

        GetTodayStatisticsCommand sut = CreateSut();

        // Act
        var result = await sut.Execute(new GetTodayStatisticsRequest());

        // Assert
        var success = Assert.IsType<Success<TodayStatistics>>(result.Value);
        Assert.Equal(expected, success.Value);
        _statistics.VerifyAll();
    }

    [Fact]
    public async Task GIVEN_NullRequest_WHEN_Execute_THEN_ThrowsArgumentNullException()
    {
        // Arrange
        GetTodayStatisticsCommand sut = CreateSut();

        // Act + Assert
        await Assert.ThrowsAsync<ArgumentNullException>(async () => await sut.Execute(null!));
    }
}
