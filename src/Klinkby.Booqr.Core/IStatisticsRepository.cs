namespace Klinkby.Booqr.Core;

/// <summary>
///     Counts of bookings and contacts created today, for the whole business.
/// </summary>
/// <param name="Bookings">
///     Bookings created today, excluding cancelled bookings and bookings that only
///     replace one from an earlier day (rescheduled).
/// </param>
/// <param name="Contacts">Users created today, all roles, excluding deleted users.</param>
public sealed record TodayStatistics(int Bookings, int Contacts);

/// <summary>
///     Provides data access operations for business statistics.
/// </summary>
public interface IStatisticsRepository : IRepository
{
    /// <summary>
    ///     Counts bookings and users created within the specified UTC range.
    /// </summary>
    /// <param name="todayFrom">The start of the range (inclusive), in UTC.</param>
    /// <param name="todayTo">The end of the range (exclusive), in UTC.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>The counts of bookings and contacts created within the range.</returns>
    Task<TodayStatistics> GetToday(DateTime todayFrom, DateTime todayTo, CancellationToken cancellation = default);
}
