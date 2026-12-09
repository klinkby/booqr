using System.Diagnostics.CodeAnalysis;
using System.Globalization;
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
    ILogger<SignUpCommand> logger
) : ICommand<SignUpRequest, Task<Result<int>>>
{
    private readonly LoggerMessages _log = new(logger);
    private readonly PasswordSettings _settings = passwordSettings.Value;

    public async Task<Result<int>> Execute(SignUpRequest query, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        User? existing = await userRepository.GetByEmail(query.Email, cancellation);
        if (existing is not null)
        {
            // Anti user-enumeration: answer exactly like a fresh sign-up. Mail the existing user a
            // password reset instead, and return a decoy id so the real one never leaks.
            // (A concurrent duplicate insert still surfaces as a 409 from the unique index.)
            Message reset = ComposeResetMessage(existing, query.Authority);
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

        Message message = ComposeMessage(newUser, query.Authority);
        _log.Enqueue(message.Id);
        await channelWriter.WriteAsync(message, cancellation);

        _log.CreatedUser(newUser.Email, newUser.Id);
        await activityRecorder.Add<User>(new(newUser.Id, newUser.Id, tenantContext.TenantId), cancellation);
        return newUser.Id;
    }

    private Message ComposeMessage(User user, string authority) =>
        ComposeMessage(EmbeddedResource.Properties_SignUp_handlebars, MailResources.SignUpSubject,
            _settings.SignUpTimeoutHours, user, authority);

    private Message ComposeResetMessage(User user, string authority) =>
        ComposeMessage(EmbeddedResource.Properties_PasswordReset_handlebars, MailResources.ResetPasswordSubject,
            _settings.ResetTimeoutHours, user, authority);

    private Message ComposeMessage(EmbeddedResource template, string subject, int timeoutHours, User user,
        string authority) =>
        template.ComposeMessage(
            user.Email,
            subject,
            tenantContext.DisplayName,
            new Dictionary<string, string>
            {
                ["name"] = user.Name ?? user.Email,
                ["resetlink"] = authority
                                + _settings.ResetPath
                                + expiringQueryString.Create(
                                    TimeSpan.FromHours(timeoutHours),
                                    user.GetPasswordResetParameters()),
                ["expiryhours"] = timeoutHours.ToString(CultureInfo.InvariantCulture)
            });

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
