namespace Klinkby.Booqr.Application.Commands.Statistics;

public sealed record GetOverviewStatisticsRequest;

public sealed class GetOverviewStatisticsCommand(
    IStatisticsRepository statistics,
    TimeProvider timeProvider)
    : ICommand<GetOverviewStatisticsRequest, Task<Result<OverviewStatistics>>>
{
    private const string Zone = "Europe/Copenhagen";

    public async Task<Result<OverviewStatistics>> Execute(
        GetOverviewStatisticsRequest request,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        DateOnly today = MailTime.LocalDate(now);
        (DateTime todayFrom, DateTime todayTo) = MailTime.DayRangeUtc(today);

        DateTime next7To = MailTime.DayRangeUtc(today.AddDays(7)).From;
        DateTime last30From = MailTime.DayRangeUtc(today.AddDays(-29)).From;
        DateTime freedTo = MailTime.DayRangeUtc(today.AddDays(30)).From;

        // Start of this week's Monday (Danish), then 11 weeks back and 1 week forward: 12 weeks total.
        DateOnly thisMonday = today.AddDays(-((int)today.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7);
        DateTime weeksFrom = MailTime.DayRangeUtc(thisMonday.AddDays(-77)).From;
        DateTime weeksTo = MailTime.DayRangeUtc(thisMonday.AddDays(7)).From;

        // First day of the month, 7 months ahead (Danish).
        DateOnly horizonDate = new(today.Year, today.Month, 1);
        horizonDate = horizonDate.AddMonths(7);
        DateTime horizonTo = MailTime.DayRangeUtc(horizonDate).From;

        return await statistics.GetOverview(
            now, todayFrom, todayTo, next7To, last30From, freedTo,
            weeksFrom, weeksTo, horizonTo, Zone, cancellation);
    }
}
