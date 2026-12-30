using Klinkby.Booqr.Application.Commands.Statistics;
using Klinkby.Booqr.Application.Util;

namespace Klinkby.Booqr.Application.Tests.Commands;

public class GetOverviewStatisticsCommandTests
{
    private readonly Mock<IStatisticsRepository> _statistics = new();

    private GetOverviewStatisticsCommand CreateSut() =>
        new(_statistics.Object, TestHelpers.TimeProvider);

    [Theory]
    [ApplicationAutoData]
    public async Task GIVEN_Request_WHEN_Execute_THEN_CallsRepositoryWithCorrectDateRange(OverviewStatistics expected)
    {
        // Arrange
        DateTime now = TestHelpers.TimeProvider.GetUtcNow().UtcDateTime;
        DateOnly today = MailTime.LocalDate(now);
        (DateTime todayFrom, DateTime todayTo) = MailTime.DayRangeUtc(today);

        DateTime next7To = MailTime.DayRangeUtc(today.AddDays(7)).From;
        DateTime last30From = MailTime.DayRangeUtc(today.AddDays(-29)).From;
        DateTime freedTo = MailTime.DayRangeUtc(today.AddDays(30)).From;

        DateOnly thisMonday = today.AddDays(-((int)today.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7);
        DateTime weeksFrom = MailTime.DayRangeUtc(thisMonday.AddDays(-77)).From;
        DateTime weeksTo = MailTime.DayRangeUtc(thisMonday.AddDays(7)).From;

        DateOnly horizonDate = new DateOnly(today.Year, today.Month, 1).AddMonths(7);
        DateTime horizonTo = MailTime.DayRangeUtc(horizonDate).From;

        _statistics.Setup(x => x.GetOverview(
                now, todayFrom, todayTo, next7To, last30From, freedTo,
                weeksFrom, weeksTo, horizonTo, "Europe/Copenhagen",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected)
            .Verifiable();

        GetOverviewStatisticsCommand sut = CreateSut();

        // Act
        var result = await sut.Execute(new GetOverviewStatisticsRequest());

        // Assert
        var success = Assert.IsType<Success<OverviewStatistics>>(result.Value);
        Assert.Equal(expected, success.Value);
        _statistics.VerifyAll();
    }

    [Fact]
    public async Task GIVEN_NullRequest_WHEN_Execute_THEN_ThrowsArgumentNullException()
    {
        // Arrange
        GetOverviewStatisticsCommand sut = CreateSut();

        // Act + Assert
        await Assert.ThrowsAsync<ArgumentNullException>(async () => await sut.Execute(null!));
    }
}
