using System.Globalization;
using Klinkby.Booqr.Application.Commands.Statistics;
using Microsoft.Extensions.Time.Testing;

namespace Klinkby.Booqr.Application.Tests.Commands;

public class GetOverviewStatisticsCommandTests
{
    private readonly Mock<IStatisticsRepository> _statistics = new();

    public GetOverviewStatisticsCommandTests()
    {
        _statistics.Setup(x => x.GetWeeklyOverview(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
    }

    private GetOverviewStatisticsCommand CreateSut(string now = "2027-01-13T10:00Z") =>
        new(_statistics.Object, new FakeTimeProvider(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture)));

    private static DateTime Utc(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture).UtcDateTime;

    // Expected values are written out by hand: Copenhagen is UTC+1 in winter and UTC+2 in summer.
    [Theory]
    // Ordinary winter day, Wednesday 13 January 2027
    [InlineData("2027-01-13T10:00Z", "2027-01-12T23:00Z", "2027-01-13T23:00Z", "2027-01-19T23:00Z", "2026-12-14T23:00Z",
        "2027-02-11T23:00Z", "2026-12-13T23:00Z", "2027-02-14T23:00Z", "2027-07-31T22:00Z")]
    // Clocks go back on 25 October 2026, inside the 7- and 30-day windows
    [InlineData("2026-10-21T10:00Z", "2026-10-20T22:00Z", "2026-10-21T22:00Z", "2026-10-27T23:00Z", "2026-09-21T22:00Z",
        "2026-11-19T23:00Z", "2026-09-20T22:00Z", "2026-11-22T23:00Z", "2027-04-30T22:00Z")]
    // Clocks go forward on 28 March 2027, inside the 7- and 30-day windows
    [InlineData("2027-03-24T10:00Z", "2027-03-23T23:00Z", "2027-03-24T23:00Z", "2027-03-30T22:00Z", "2027-02-22T23:00Z",
        "2027-04-22T22:00Z", "2027-02-21T23:00Z", "2027-04-25T22:00Z", "2027-09-30T22:00Z")]
    // Shortly after a change: the last 30 days start in summer time
    [InlineData("2026-11-04T10:00Z", "2026-11-03T23:00Z", "2026-11-04T23:00Z", "2026-11-10T23:00Z", "2026-10-05T22:00Z",
        "2026-12-03T23:00Z", "2026-10-04T22:00Z", "2026-12-06T23:00Z", "2027-05-31T22:00Z")]
    // Sunday 10 January 2027 at 23:30 Danish time: the week's Monday is 4 January
    [InlineData("2027-01-10T22:30Z", "2027-01-09T23:00Z", "2027-01-10T23:00Z", "2027-01-16T23:00Z", "2026-12-11T23:00Z",
        "2027-02-08T23:00Z", "2026-12-06T23:00Z", "2027-02-07T23:00Z", "2027-07-31T22:00Z")]
    // 30 June in UTC, but already 1 July in Denmark
    [InlineData("2026-06-30T22:30Z", "2026-06-30T22:00Z", "2026-07-01T22:00Z", "2026-07-07T22:00Z", "2026-06-01T22:00Z",
        "2026-07-30T22:00Z", "2026-05-31T22:00Z", "2026-08-02T22:00Z", "2027-01-31T23:00Z")]
    public async Task GIVEN_Now_WHEN_Execute_THEN_QueriesDanishMidnights(string now, string todayFrom, string todayTo,
        string next7To, string last30From, string freedTo, string weeksFrom, string weeksTo, string horizonTo)
    {
        // Arrange
        DateTime at = Utc(now);
        GetOverviewStatisticsCommand sut = CreateSut(now);

        // Act
        await sut.Execute(new GetOverviewStatisticsRequest());

        // Assert
        _statistics.Verify(x => x.GetTodayOverview(at, Utc(todayFrom), Utc(todayTo), It.IsAny<CancellationToken>()));
        _statistics.Verify(x => x.GetBookedTimeNext7Days(at, Utc(next7To), It.IsAny<CancellationToken>()));
        _statistics.Verify(x => x.GetWeeklyOverview(Utc(weeksFrom), Utc(weeksTo), at, "Europe/Copenhagen",
            It.IsAny<CancellationToken>()));
        _statistics.Verify(x => x.GetNextAvailable(at, Utc(horizonTo), It.IsAny<CancellationToken>()));
        _statistics.Verify(x => x.GetFreedSlots(at, Utc(freedTo), It.IsAny<CancellationToken>()));
        _statistics.Verify(x => x.GetCancellationsLast30Days(Utc(last30From), at, It.IsAny<CancellationToken>()));
        _statistics.Verify(x => x.GetNewCustomersLast30Days(Utc(last30From), at, It.IsAny<CancellationToken>()));
    }

    [Theory]
    [InlineData("2026-10-18T22:00Z", "2026-10-19")] // summer time
    [InlineData("2026-10-25T23:00Z", "2026-10-26")] // winter time
    [InlineData("2026-12-27T23:00Z", "2026-12-28")] // week 53
    public async Task GIVEN_WeekStartInUtc_WHEN_Execute_THEN_ReturnsDanishMonday(string weekStart, string monday)
    {
        // Arrange
        _statistics.Setup(x => x.GetWeeklyOverview(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new WeekTotals(Utc(weekStart), 31, 12, 1860, 420)]);
        GetOverviewStatisticsCommand sut = CreateSut();

        // Act
        var result = await sut.Execute(new GetOverviewStatisticsRequest());

        // Assert
        var success = Assert.IsType<Success<OverviewStatistics>>(result.Value);
        WeekOverview week = Assert.Single(success.Value.Weeks);
        Assert.Equal(new WeekOverview(DateOnly.Parse(monday, CultureInfo.InvariantCulture), 31, 12, 1860, 420), week);
    }

    [Fact]
    public async Task GIVEN_Request_WHEN_Execute_THEN_ReturnsAllWidgets()
    {
        // Arrange
        var todayOverview = new TodayOverview(8, 390, 150);
        var bookedTime = new List<BookedTimeOverview> { new(3, 1860, 2040) };
        var nextAvailable = new List<NextAvailableOverview> { new(5, null) };
        var freedSlots = new List<FreedSlotOverview>();
        var cancellations = new CancellationOverview(148, 9);
        var newCustomers = new NewCustomersOverview(19, 14);

        _statistics.Setup(x => x.GetTodayOverview(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(todayOverview);
        _statistics.Setup(x => x.GetBookedTimeNext7Days(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(bookedTime);
        _statistics.Setup(x => x.GetNextAvailable(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(nextAvailable);
        _statistics.Setup(x => x.GetFreedSlots(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(freedSlots);
        _statistics.Setup(x => x.GetCancellationsLast30Days(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(cancellations);
        _statistics.Setup(x => x.GetNewCustomersLast30Days(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(newCustomers);

        GetOverviewStatisticsCommand sut = CreateSut();

        // Act
        var result = await sut.Execute(new GetOverviewStatisticsRequest());

        // Assert
        var success = Assert.IsType<Success<OverviewStatistics>>(result.Value);
        OverviewStatistics value = success.Value;
        Assert.Equal(todayOverview, value.Today);
        Assert.Equal(bookedTime, value.BookedTime);
        Assert.Empty(value.Weeks);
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
