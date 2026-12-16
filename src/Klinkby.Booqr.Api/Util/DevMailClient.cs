#if DEBUG
using System.Diagnostics.CodeAnalysis;

namespace Klinkby.Booqr.Api.Util;

/// <summary>
///     Writes mails to the log instead of sending them, so sign-up and password-reset links can be used in
///     local development. The log then holds working credentials, hence compiled in Debug only and off unless
///     <c>DevMail:LogOnly</c> is set (the Aspire AppHost does).
/// </summary>
[ExcludeFromCodeCoverage]
internal sealed partial class DevMailClient(ILogger<DevMailClient> logger) : IMailClient
{
    private readonly LoggerMessages _log = new(logger);

    public Task Send(Message message, CancellationToken cancellationToken = default)
    {
        _log.MailNotSent(message.To, message.Subject, message.Body);
        return Task.CompletedTask;
    }

    private sealed partial class LoggerMessages(ILogger logger)
    {
        [SuppressMessage("Performance", "CA1823:Avoid unused private fields",
            Justification = "Referenced by source generator")]
        private readonly ILogger _logger = logger;

        [LoggerMessage(7, LogLevel.Information, "Mail to {To} logged, not sent: {Subject}\n{Body}")]
        internal partial void MailNotSent(string to, string subject, string body);
    }
}

[ExcludeFromCodeCoverage]
internal static class DevMailClientExtensions
{
    /// <summary>Call after the infrastructure services: the last <see cref="IMailClient" /> registered wins.</summary>
    internal static void AddDevMailClient(this WebApplicationBuilder builder)
    {
        if (builder.Configuration.GetValue<bool>("DevMail:LogOnly"))
        {
            builder.Services.AddSingleton<IMailClient, DevMailClient>();
        }
    }
}
#endif
