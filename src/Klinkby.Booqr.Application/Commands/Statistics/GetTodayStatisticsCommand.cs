namespace Klinkby.Booqr.Application.Commands.Statistics;

public sealed record GetTodayStatisticsRequest;

public sealed class GetTodayStatisticsCommand(
    IStatisticsRepository statistics,
    TimeProvider timeProvider)
    : ICommand<GetTodayStatisticsRequest, Task<Result<TodayStatistics>>>
{
    public async Task<Result<TodayStatistics>> Execute(
        GetTodayStatisticsRequest request,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        DateOnly today = MailTime.LocalDate(timeProvider.GetUtcNow().UtcDateTime);
        (DateTime from, DateTime to) = MailTime.DayRangeUtc(today);

        return await statistics.GetToday(from, to, cancellation);
    }
}
