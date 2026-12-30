using Klinkby.Booqr.Application.Commands.Statistics;
using Klinkby.Booqr.Application.Util;

namespace Klinkby.Booqr.Application.Tests.Commands;

public class GetOverviewStatisticsCommandTests
{
    private readonly Mock<IStatisticsRepository> _statistics = new();

    private GetOverviewStatisticsCommand CreateSut() =>
        new(_statistics.Object, TestHelpers.TimeProvider);

    [Fact]
    public async Task GIVEN_Request_WHEN_Execute_THEN_ReturnsAllSevenWidgets()
    {
        // Arrange
        DateTime now = TestHelpers.TimeProvider.GetUtcNow().UtcDateTime;
        DateOnly today = MailTime.LocalDate(now);
        (DateTime todayFrom, DateTime todayTo) = MailTime.DayRangeUtc(today);
        DateTime next7To = todayFrom.AddDays(7);
        DateTime last30From = todayFrom.AddDays(-29);
        DateTime freedTo = todayFrom.AddDays(30);
        DateOnly monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        DateTime weeksFrom = MailTime.DayRangeUtc(monday.AddDays(-77)).From;
        DateTime weeksTo = MailTime.DayRangeUtc(monday.AddDays(7)).From;
        DateTime horizonTo = MailTime.DayRangeUtc(new DateOnly(today.Year, today.Month, 1).AddMonths(7)).From;

        var todayOverview = new TodayOverview(8, 390, 150);
        var bookedTime = new List<BookedTimeOverview> { new(3, 1860, 2040) };
        var weeks = new List<WeekOverview> { new(weeksFrom, 31, 12, 1860, 420) };
        var nextAvailable = new List<NextAvailableOverview> { new(5, null) };
        var freedSlots = new List<FreedSlotOverview>();
        var cancellations = new CancellationOverview(148, 9);
        var newCustomers = new NewCustomersOverview(19, 14);

        _statistics.Setup(x => x.GetTodayOverview(now, todayFrom, todayTo, It.IsAny<CancellationToken>()))
            .ReturnsAsync(todayOverview);
        _statistics.Setup(x => x.GetBookedTimeNext7Days(now, next7To, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bookedTime);
        _statistics.Setup(x => x.GetWeeklyOverview(weeksFrom, weeksTo, now, "Europe/Copenhagen", It.IsAny<CancellationToken>()))
            .ReturnsAsync(weeks);
        _statistics.Setup(x => x.GetNextAvailable(now, horizonTo, It.IsAny<CancellationToken>()))
            .ReturnsAsync(nextAvailable);
        _statistics.Setup(x => x.GetFreedSlots(now, freedTo, It.IsAny<CancellationToken>()))
            .ReturnsAsync(freedSlots);
        _statistics.Setup(x => x.GetCancellationsLast30Days(last30From, now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cancellations);
        _statistics.Setup(x => x.GetNewCustomersLast30Days(last30From, now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(newCustomers);

        GetOverviewStatisticsCommand sut = CreateSut();

        // Act
        var result = await sut.Execute(new GetOverviewStatisticsRequest());

        // Assert
        var success = Assert.IsType<Success<OverviewStatistics>>(result.Value);
        OverviewStatistics value = success.Value;
        Assert.Equal(todayOverview, value.Today);
        Assert.Equal(bookedTime, value.BookedTime);
        Assert.Equal(weeks, value.Weeks);
        Assert.Equal(nextAvailable, value.NextAvailable);
        Assert.Equal(freedSlots, value.FreedSlots);
        Assert.Equal(cancellations, value.Cancellations);
        Assert.Equal(newCustomers, value.NewCustomers);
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
