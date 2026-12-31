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

/// <summary>Widget 1: appointments starting today plus free time left today.</summary>
public sealed record TodayOverview(int Appointments, int BookedMinutes, int RemainingFreeMinutes);

/// <summary>Widget 2: booked and opened minutes for the next 7 days, per employee.</summary>
public sealed record BookedTimeOverview(int EmployeeId, int BookedMinutes, int OpenedMinutes);

/// <summary>One week as the repository returns it; <c>WeekStart</c> is the UTC instant of the Danish Monday midnight.</summary>
public sealed record WeekTotals(DateTime WeekStart, int Appointments, int Upcoming, int BookedMinutes, int FreeMinutes);

/// <summary>Widget 3: booked and free minutes for one week, by appointment date; <c>WeekStart</c> is the Danish Monday.</summary>
public sealed record WeekOverview(DateOnly WeekStart, int Appointments, int Upcoming, int BookedMinutes, int FreeMinutes);

/// <summary>Widget 4: first bookable start time for a service, or null when none exists.</summary>
public sealed record NextAvailableOverview(int ServiceId, DateTime? NextStart);

/// <summary>Widget 5: a cancelled time that is free again in full.</summary>
public sealed record FreedSlotOverview(DateTime StartTime, DateTime EndTime, int EmployeeId, int LocationId, int ServiceId);

/// <summary>Widget 6: total and cancelled appointment counts for the last 30 days.</summary>
public sealed record CancellationOverview(int Total, int Cancelled);

/// <summary>Widget 7: sign-ups and sign-ups with a booking that is not cancelled, last 30 days.</summary>
public sealed record NewCustomersOverview(int SignUps, int WithBooking);

/// <summary>The full admin overview: seven widgets in one response.</summary>
public sealed record OverviewStatistics(
    TodayOverview Today,
    IReadOnlyList<BookedTimeOverview> BookedTime,
    IReadOnlyList<WeekOverview> Weeks,
    IReadOnlyList<NextAvailableOverview> NextAvailable,
    IReadOnlyList<FreedSlotOverview> FreedSlots,
    CancellationOverview Cancellations,
    NewCustomersOverview NewCustomers);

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

    /// <summary>Widget 1: appointments starting today plus free time left today.</summary>
    Task<TodayOverview> GetTodayOverview(DateTime now, DateTime todayFrom, DateTime todayTo, CancellationToken cancellation = default);

    /// <summary>Widget 2: booked and opened minutes from now to the end of the 6th day after today, per employee.</summary>
    Task<IReadOnlyList<BookedTimeOverview>> GetBookedTimeNext7Days(DateTime now, DateTime next7To, CancellationToken cancellation = default);

    /// <summary>Widget 3: booked and free minutes for the last 12 weeks including the running one.</summary>
    Task<IReadOnlyList<WeekTotals>> GetWeeklyOverview(DateTime weeksFrom, DateTime weeksTo, DateTime now, string zone, CancellationToken cancellation = default);

    /// <summary>Widget 4: first bookable time per service, looking about 7 months ahead.</summary>
    Task<IReadOnlyList<NextAvailableOverview>> GetNextAvailable(DateTime now, DateTime horizonTo, CancellationToken cancellation = default);

    /// <summary>Widget 5: cancelled times in the next 30 days that are free again in full, at most 20.</summary>
    Task<IReadOnlyList<FreedSlotOverview>> GetFreedSlots(DateTime now, DateTime freedTo, CancellationToken cancellation = default);

    /// <summary>Widget 6: share of appointments in the last 30 days that were cancelled, by appointment date.</summary>
    Task<CancellationOverview> GetCancellationsLast30Days(DateTime last30From, DateTime now, CancellationToken cancellation = default);

    /// <summary>Widget 7: customers who signed up in the last 30 days, and how many have a booking that is not cancelled.</summary>
    Task<NewCustomersOverview> GetNewCustomersLast30Days(DateTime last30From, DateTime now, CancellationToken cancellation = default);
}
