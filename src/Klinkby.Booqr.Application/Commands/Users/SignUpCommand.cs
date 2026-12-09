using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Klinkby.Booqr.Application.Util;
using Klinkby.Booqr.Core;
using Microsoft.Extensions.Options;

namespace Klinkby.Booqr.Application.Commands.Users;

public sealed record SignUpRequest(
    // https://gist.github.com/StephenWDickey/8cd8f97a36f357b0df8d2559b0e1c2ab
    [Required]
    [StringLength(0xff)]
    [RegularExpression(
        """
        ^(?(")(".+?(?<!\\)"@)|(([0-9a-z]((\.(?!\.))|[-!#\$%&'\*\+/=\?\^`\{\}\|~\w])*)(?<=[0-9a-z])@))(?(\[)(\[(\d{1,3}\.){3}\d{1,3}\])|(([0-9a-z][-\w]*[0-9a-z]*\.)+[a-z0-9][\-a-z0-9]{0,22}[a-z0-9]))$
        """, ErrorMessage = "Email is not valid"
    )]
    [property: JsonConverter(typeof(EmailJsonConverter))]
    string Email,

    [property: Required]
    [property: StringLength(0xff)]
    string Name,

    [property: Required]
    [property: Range(3_521_000, 49_999_999_999_999_999)]
    [property: JsonConverter(typeof(BlankToNullLongJsonConverter))]
    long? Phone,

    [property: JsonIgnore]
    string Authority);

public sealed partial class SignUpCommand(
    IUserRepository userRepository,
    IExpiringQueryString expiringQueryString,
    ChannelWriter<Message> channelWriter,
    IActivityRecorder activityRecorder,
    IOptions<PasswordSettings> passwordSettings,
    ITenantContext tenantContext,
    TimeProvider timeProvider,
    ILogger<SignUpCommand> logger
) : ICommand<SignUpRequest, Task<Result<int>>>
{
    // Every outcome answers no sooner than this plus a random jitter, so the response time doesn't
    // reveal whether the email already exists (the new-user path does extra database round trips).
    internal static readonly TimeSpan MinResponseTime = TimeSpan.FromMilliseconds(100);
    internal const int MaxJitterMilliseconds = 50;

    private readonly LoggerMessages _log = new(logger);
    private readonly PasswordSettings _settings = passwordSettings.Value;

    public async Task<Result<int>> Execute(SignUpRequest query, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        long started = timeProvider.GetTimestamp();
        Result<int> result = await SignUp(query, cancellation);
        TimeSpan jitter = TimeSpan.FromMilliseconds(RandomNumberGenerator.GetInt32(MaxJitterMilliseconds + 1));
        TimeSpan remaining = MinResponseTime + jitter - timeProvider.GetElapsedTime(started);
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, timeProvider, cancellation);
        }

        return result;
    }

    private async Task<Result<int>> SignUp(SignUpRequest query, CancellationToken cancellation)
    {
        User? existing = await userRepository.GetByEmail(query.Email, cancellation);
        if (existing is not null)
        {
            // Anti user-enumeration: answer exactly like a fresh sign-up. Mail the existing user a
            // password reset instead, and return a decoy id so the real one never leaks.
            // (A concurrent duplicate insert still surfaces as a 409 from the unique index.)
            Message reset = existing.ComposePasswordResetMessage(query.Authority, _settings, expiringQueryString,
                tenantContext.DisplayName);
            _log.EnqueueExisting(reset.Id);
            await channelWriter.WriteAsync(reset, cancellation);
            return RandomNumberGenerator.GetInt32(1, int.MaxValue);
        }

        _log.CreateUser(query.Email);

        User newUser = Map(query);
        int userId = await userRepository.Add(newUser, cancellation);
        // read back the user to get all fields populated (e.g., ETag)
        newUser = await userRepository.GetById(userId, cancellation)
                  ?? throw new InvalidOperationException($"Failed to retrieve newly created user with ID {userId}");

        Message message = EmbeddedResource.Properties_SignUp_handlebars.ComposePasswordLinkMessage(
            newUser, MailResources.SignUpSubject, _settings.SignUpTimeoutHours, query.Authority, _settings,
            expiringQueryString, tenantContext.DisplayName);
        _log.Enqueue(message.Id);
        await channelWriter.WriteAsync(message, cancellation);

        _log.CreatedUser(newUser.Email, newUser.Id);
        await activityRecorder.Add<User>(new(newUser.Id, newUser.Id, tenantContext.TenantId), cancellation);
        return newUser.Id;
    }

    private static User Map(SignUpRequest query) =>
        new(query.Email,
            null,
            UserRole.Customer,
            query.Name.Trim(),
            query.Phone);

    [ExcludeFromCodeCoverage]
    private sealed partial class LoggerMessages(ILogger logger)
    {
        [LoggerMessage(140, LogLevel.Information, "Create new user {Email}")]
        public partial void CreateUser(string email);

        [LoggerMessage(141, LogLevel.Information, "{Email} is user {Id}")]
        public partial void CreatedUser(string email, int id);

        [LoggerMessage(142, LogLevel.Information, "Enqueue sign-up message {MessageId}")]
        public partial void Enqueue(Guid messageId);

        [LoggerMessage(143, LogLevel.Information, "Sign-up for existing user, enqueue reset password message {MessageId}")]
        public partial void EnqueueExisting(Guid messageId);
    }
}
