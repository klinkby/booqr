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
///     Appointments and free time for the current day.
/// </summary>
/// <param name="Appointments">Appointments starting today.</param>
/// <param name="BookedMinutes">Minutes booked today (clipped to today's range).</param>
/// <param name="RemainingFreeMinutes">Free minutes left today from now (includes gaps too short for any service).</param>
public sealed record OverviewToday(int Appointments, int BookedMinutes, int RemainingFreeMinutes);

/// <summary>
///     Booked and opened minutes per employee for the next 7 days.
/// </summary>
/// <param name="EmployeeId">The employee's user id.</param>
/// <param name="BookedMinutes">Minutes with a booking, from now to the end of the 6th day after today.</param>
/// <param name="OpenedMinutes">Booked plus free minutes in the same range.</param>
public sealed record OverviewBookedTime(int EmployeeId, int BookedMinutes, int OpenedMinutes);

/// <summary>
///     Booked and free time for one week.
/// </summary>
/// <param name="WeekStart">UTC instant of the week's start; convert with MailTime.LocalDate for the Danish Monday.</param>
/// <param name="Appointments">Appointments starting in the week, by appointment date.</param>
/// <param name="Upcoming">Appointments in the week still to come (starttime >= now).</param>
/// <param name="BookedMinutes">Minutes with a booking in the week.</param>
/// <param name="FreeMinutes">Minutes without a booking in the week.</param>
public sealed record OverviewWeek(DateTime WeekStart, int Appointments, int Upcoming, int BookedMinutes, int FreeMinutes);

/// <summary>
///     First bookable time for a service, by the same rules as the customer booking flow.
/// </summary>
/// <param name="ServiceId">The service id.</param>
/// <param name="NextStart">UTC start of the first bookable slot, or null when the service has no free time.</param>
public sealed record OverviewNextAvailable(int ServiceId, DateTime? NextStart);

/// <summary>
///     A cancelled time that is free again in full within the next 30 days.
/// </summary>
/// <param name="StartTime">UTC start of the freed slot.</param>
/// <param name="EndTime">UTC end of the freed slot.</param>
/// <param name="EmployeeId">The employee's user id.</param>
/// <param name="LocationId">The location id.</param>
/// <param name="ServiceId">The service id from the cancelled booking.</param>
public sealed record OverviewFreedSlot(DateTime StartTime, DateTime EndTime, int EmployeeId, int LocationId, int ServiceId);

/// <summary>
///     Share of appointments in the last 30 days that were cancelled, by appointment date.
/// </summary>
/// <param name="Total">Appointments in the period (reschedules excluded by the 1-minute rule).</param>
/// <param name="Cancelled">Appointments in the period that were cancelled.</param>
public sealed record OverviewCancellations(int Total, int Cancelled);

/// <summary>
///     New customers in the last 30 days.
/// </summary>
/// <param name="SignUps">Customers who signed up in the period (restored rows skipped).</param>
/// <param name="WithBooking">Sign-ups that have at least one booking.</param>
public sealed record OverviewNewCustomers(int SignUps, int WithBooking);

/// <summary>
///     Key figures for the admin overview page.
/// </summary>
public sealed record OverviewStatistics(
    OverviewToday Today,
    IReadOnlyList<OverviewBookedTime> BookedTime,
    IReadOnlyList<OverviewWeek> Weeks,
    IReadOnlyList<OverviewNextAvailable> NextAvailable,
    IReadOnlyList<OverviewFreedSlot> FreedSlots,
    OverviewCancellations Cancellations,
    OverviewNewCustomers NewCustomers);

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

    /// <summary>
    ///     Runs the seven overview queries one after another on one connection.
    ///     All date parameters are UTC; <paramref name="zone"/> is the IANA time zone name
    ///     used for week boundaries (Europe/Copenhagen).
    /// </summary>
    /// <param name="now">Current time, UTC.</param>
    /// <param name="todayFrom">Start of today, UTC.</param>
    /// <param name="todayTo">End of today (start of tomorrow), UTC.</param>
    /// <param name="next7To">Start of today + 7 days, UTC.</param>
    /// <param name="last30From">Start of today - 29 days, UTC.</param>
    /// <param name="freedTo">Start of today + 30 days, UTC.</param>
    /// <param name="weeksFrom">Start of this week's Monday - 77 days, UTC.</param>
    /// <param name="weeksTo">Start of this week's Monday + 7 days, UTC.</param>
    /// <param name="horizonTo">First day of the month, 7 months ahead, UTC.</param>
    /// <param name="zone">IANA time zone name for week boundaries.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    Task<OverviewStatistics> GetOverview(
        DateTime now,
        DateTime todayFrom,
        DateTime todayTo,
        DateTime next7To,
        DateTime last30From,
        DateTime freedTo,
        DateTime weeksFrom,
        DateTime weeksTo,
        DateTime horizonTo,
        string zone,
        CancellationToken cancellation = default);
}
