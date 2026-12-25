using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Klinkby.Booqr.Application.Commands.Bookings;
using Klinkby.Booqr.Core;
using Klinkby.Booqr.Core.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Klinkby.Booqr.Application.Workers;

/// <summary>
/// ReminderMailService is a background service that orchestrates the sending of reminder emails
/// based on a configured schedule (CRON).
/// </summary>
/// <remarks>
/// This service calculates the next scheduled time for sending reminder emails and ensures
/// scheduled tasks continue executing until explicitly stopped.
/// </remarks>
/// <param name="timeProvider">Provides the current time, used to determine the next scheduled execution.</param>
/// <param name="serviceProvider">Provides access to registered application services.</param>
/// <param name="reminderMailSettings">Settings that define the time of day for sending reminders.</param>
/// <param name="tenantLinkSettings">Settings that define the address of each tenant's public site.</param>
/// <param name="logger">Logger instance for logging service activity and errors.</param>
internal sealed partial class ReminderMailService(
    TimeProvider timeProvider,
    IServiceProvider serviceProvider,
    IOptions<ReminderMailSettings> reminderMailSettings,
    IOptions<TenantLinkSettings> tenantLinkSettings,
    ILogger<ReminderMailService> logger) : ScheduledBackgroundService(timeProvider, serviceProvider, logger)
{
    private readonly LoggerMessages _log = new(logger);
    protected override TimeSpan TriggerTimeOfDay => reminderMailSettings.Value.TimeOfDay;
    protected override TimeZoneInfo TriggerTimeZone => MailTime.Copenhagen;
    protected override string JobName => "reminder-mail";

    protected override async Task ExecuteScheduledTaskAsync(CancellationToken stoppingToken)
    {
        var timestamp = MailTime.LocalDate(Now).AddDays(1); // remind about tomorrow (Danish date)
        await using AsyncServiceScope serviceScope = ServiceProvider.CreateAsyncScope();
        // Cross-tenant batch work: reminder mail spans all tenants, so this scope runs as
        // booqr_batch (BYPASSRLS) rather than a per-tenant connection (docs/1-design.md
        // "Background / scheduled work"). Enable before resolving any repository/command.
        serviceScope.ServiceProvider.GetRequiredService<IBatchScope>().Enable();
        var sw = Stopwatch.StartNew();
        var messageCount =
            await FetchBookingDetailsAndSendReminders(serviceScope.ServiceProvider, timestamp, _log, stoppingToken);
        if (messageCount == 0)
        {
            _log.NothingToSend();
        }
        else
        {
            _log.Complete(messageCount, sw.Elapsed);
        }
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        _log.ReminderMailServiceStart(TriggerTimeOfDay);
        await base.StartAsync(cancellationToken);
    }

    private async Task<int> FetchBookingDetailsAndSendReminders(
        IServiceProvider scopedServices,
        DateOnly timestamp,
        LoggerMessages log,
        CancellationToken cancellationToken)
    {
        GetBookingDetailsCommand command = scopedServices.GetRequiredService<GetBookingDetailsCommand>();
        IMailClient mailClient = scopedServices.GetRequiredService<IMailClient>();
        IReadOnlyDictionary<int, TenantMailInfo> tenants = await scopedServices
            .GetRequiredService<ITenantNameRepository>()
            .GetMailInfo(cancellationToken);

        var messageCount = 0;
        var items = await
            command.Execute(new GetBookingDetailsRequest(timestamp), cancellationToken);
        foreach (BookingDetails booking in items)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (!tenants.TryGetValue(booking.TenantId, out var tenant))
            {
                // deprovisioned tenant
                log.UnknownTenant(booking.Id, booking.TenantId);
                continue;
            }

            Message message = ComposeMessage(booking, tenant);
            await TrySendReminder(message, mailClient, log, cancellationToken);
            Interlocked.Increment(ref messageCount);
        }

        return messageCount;
    }

    private Message ComposeMessage(BookingDetails booking, TenantMailInfo tenant)
    {
        return EmbeddedResource.Properties_Reminder_handlebars.ComposeMessage(
            booking.CustomerEmail,
            MailResources.ReminderSubject,
            tenant.DisplayName,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["id"] = booking.Id.ToString(CultureInfo.InvariantCulture),
                ["start"] = MailTime.FormatStart(booking.StartTime),
                ["duration"] = MailTime.FormatDuration(booking.Duration),
                ["name"] = booking.CustomerName ?? booking.CustomerEmail,
                ["employee"] = booking.Employee ?? "?",
                ["location"] = booking.Location,
                ["service"] = booking.Service,
                ["authority"] = tenantLinkSettings.Value.GetAuthority(tenant.Slug)
            });
    }

    private static async Task TrySendReminder(Message message, IMailClient mailClient, LoggerMessages log,
        CancellationToken stoppingToken)
    {
        try
        {
            await mailClient.Send(message, stoppingToken);
        }
        catch (MailClientException ex)
        {
            log.SendFailed(ex, message.To, ex.Code, ex.Status, ex.Message);
        }
    }

    private sealed partial class LoggerMessages(ILogger<ReminderMailService> logger)
    {
        private readonly ILogger<ReminderMailService> _logger = logger;

        [LoggerMessage(270, LogLevel.Warning, "Email send to {ToAddress} {Status} {Code} {Message}")]
        public partial void SendFailed(Exception ex, string toAddress, int code, string? status, string message);

        [LoggerMessage(271, LogLevel.Information, "Sent {Count} reminder emails in {Elapsed}")]
        public partial void Complete(int count, TimeSpan elapsed);

        [LoggerMessage(272, LogLevel.Information, "No reminder emails to send")]
        public partial void NothingToSend();

        [LoggerMessage(273, LogLevel.Warning, "Skip reminder for booking {BookingId} of unknown tenant {TenantId}")]
        public partial void UnknownTenant(int bookingId, int tenantId);

        [LoggerMessage(274, LogLevel.Information, "Reminder emails is sent at {TimeOfDay}")]
        public partial void ReminderMailServiceStart(TimeSpan timeOfDay);
    }
}
