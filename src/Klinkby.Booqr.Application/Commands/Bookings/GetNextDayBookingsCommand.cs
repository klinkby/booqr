using System.Diagnostics.CodeAnalysis;
namespace Klinkby.Booqr.Application.Commands.Bookings;

public sealed record GetBookingDetailsRequest(
    [property: Required] DateOnly Date);

public sealed partial class GetBookingDetailsCommand(
    IBookingDetailsRepository bookingsDetails,
    ILogger<GetBookingDetailsCommand> logger
) : ICommand<GetBookingDetailsRequest, ValueTask<List<BookingDetails>>>
{
    private readonly LoggerMessages _logger = new(logger);

    public async ValueTask<List<BookingDetails>> Execute(GetBookingDetailsRequest query,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        // Date is a Danish calendar date: the window runs from midnight to midnight Danish time.
        (DateTime fromTime, DateTime toTime) = MailTime.DayRangeUtc(query.Date);

        _logger.GetBookingDetails(fromTime, toTime);

        return await bookingsDetails.GetRange(fromTime, toTime, new PageQuery(), cancellation)
            .ToListAsync(cancellation);
    }

    [ExcludeFromCodeCoverage]
    private sealed partial class LoggerMessages(ILogger logger)
    {
        [LoggerMessage(220, LogLevel.Information, "Get bookings from {FromTime} to {ToTime}")]
        public partial void GetBookingDetails(DateTime fromTime, DateTime toTime);
    }
}
