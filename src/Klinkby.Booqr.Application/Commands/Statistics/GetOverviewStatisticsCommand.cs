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
        DateOnly monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        DateTime weeksFrom = MailTime.DayRangeUtc(monday.AddDays(-77)).From;
        DateTime weeksTo = MailTime.DayRangeUtc(monday.AddDays(7)).From;
        DateTime horizonTo = MailTime.DayRangeUtc(new DateOnly(today.Year, today.Month, 1).AddMonths(7)).From;

        // Run the seven queries one after another on the one connection, finishing each
        // before starting the next. Never Task.WhenAll: each business has only 3 connections.
        TodayOverview todayOverview = await statistics.GetTodayOverview(now, todayFrom, todayTo, cancellation);
        IReadOnlyList<BookedTimeOverview> bookedTime = await statistics.GetBookedTimeNext7Days(now, next7To, cancellation);
        IReadOnlyList<WeekTotals> weekTotals = await statistics.GetWeeklyOverview(weeksFrom, weeksTo, now, Zone, cancellation);
        IReadOnlyList<NextAvailableOverview> nextAvailable = await statistics.GetNextAvailable(now, horizonTo, cancellation);
        IReadOnlyList<FreedSlotOverview> freedSlots = await statistics.GetFreedSlots(now, freedTo, cancellation);
        CancellationOverview cancellations = await statistics.GetCancellationsLast30Days(last30From, now, cancellation);
        NewCustomersOverview newCustomers = await statistics.GetNewCustomersLast30Days(last30From, now, cancellation);

        IReadOnlyList<WeekOverview> weeks = [.. weekTotals.Select(w => new WeekOverview(
            MailTime.LocalDate(w.WeekStart), w.Appointments, w.Upcoming, w.BookedMinutes, w.FreeMinutes))];

        return new OverviewStatistics(todayOverview, bookedTime, weeks, nextAvailable, freedSlots, cancellations, newCustomers);
    }
}
