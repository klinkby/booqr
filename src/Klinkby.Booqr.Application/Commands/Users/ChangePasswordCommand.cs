using System.Text;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Serialization;
using Klinkby.Booqr.Core;

namespace Klinkby.Booqr.Application.Commands.Users;

public sealed record ChangePasswordRequest(
    [Required]
    [StringLength(0x7f)]
    [RegularExpression(
        """
        ^(?=(.*[0-9]))(?=.*[\!@#$%^&*()\\[\]{}\-_+=~`|:;"'<>,./?])(?=.*[a-z])(?=(.*[A-Z])).{8,}$
        """, ErrorMessage = "Password is too simple")]
    string Password,
    [property: JsonIgnore]
    string QueryString)
{
    // Redacts secrets from the compiler-generated ToString().
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Record PrintMembers must be an instance method.")]
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Password = ").Append("***");
        builder.Append(", ");
        builder.Append("QueryString = ").Append("***");
        return true;
    }
}

public partial class ChangePasswordCommand(
    IUserRepository userRepository,
    IExpiringQueryString expiringQueryString,
    IActivityRecorder activityRecorder,
    ITenantContext tenantContext,
    ILogger<ChangePasswordCommand> logger
) : ICommand<ChangePasswordRequest, Task<Result<bool>>>
{
    private readonly LoggerMessages _log = new(logger);

    public async Task<Result<bool>> Execute(ChangePasswordRequest query, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (!expiringQueryString.TryParse(
                query.QueryString,
                out NameValueCollection? parameters,
                out QueryStringValidation validation))
        {
            _log.InvalidQueryString(validation);
            return Problem.ValidationFailed with { Detail = Localized.Format(StringResources.InvalidOrExpiredLink, validation) };
        }

        if (!int.TryParse(parameters[Query.Id], CultureInfo.InvariantCulture, out var userId))
        {
            _log.UserIdNotAnInteger(parameters[Query.Id]);
            return Problem.ValidationFailed with { Detail = StringResources.UserIdNotInteger };
        }

        if (!string.Equals(parameters[Query.Action], Query.ChangePasswordAction, StringComparison.Ordinal))
        {
            _log.InvalidAction(parameters[Query.Action]);
            return Problem.ValidationFailed with { Detail = StringResources.InvalidAction };
        }

        // Belt-and-braces cross-tenant rejection for reset-link replay: this command runs on the
        // scoped tenant connection (IUserRepository -> IConnectionProvider -> the keyed DbConnection
        // resolved from ITenantContext for this request). RLS confines GetById to rows visible under
        // the current tenant role, so a link containing a user id from tenant A, replayed against
        // tenant B's host, already finds no row here - user is null below and we return NotFound.
        // Core's User record carries no TenantId (only Activity does, from Phase 1), so there is no
        // separate application-level tenant to compare against; the DB is the sole enforcement point.
        // A non-tenant connection is never reached, because IConnectionProvider throws
        // InvalidOperationException before ITenantContext.HasTenant is false, so requiring a tenant
        // is implicit rather than an explicit check here.
        User? user = await userRepository.GetById(userId, cancellation);
        if (user is null)
        {
            _log.UserNotFound(userId);
            return Problem.NotFound with { Detail = Localized.Format(StringResources.UserNotFound, userId) };
        }

        if (!user.ValidateETagParameter(parameters))
        {
            _log.Conflict(userId);
            return Problem.MidAirCollision with { Detail = Localized.Format(StringResources.UserUpdatedSinceLinkGenerated, userId) };
        }

        _log.ChangePassword(userId);

        var patched = await userRepository.Patch(new PartialUser(userId).WithPasswordHash(query.Password.Trim()), cancellation);
        if (!patched)
        {
            return Problem.MidAirCollision with { Detail = Localized.Format(StringResources.UserAlreadyUpdated, userId) };
        }

        _log.Changed(user.Email);
        await activityRecorder.Update<User>(new(userId, user.Id, tenantContext.TenantId), cancellation);
        return patched;
    }

    [ExcludeFromCodeCoverage]
    private sealed partial class LoggerMessages(ILogger logger)
    {
        [LoggerMessage(210, LogLevel.Information, "Change {UserId} password")]
        public partial void ChangePassword(int userId);

        [LoggerMessage(211, LogLevel.Warning, "Link invalid {Validation}")]
        public partial void InvalidQueryString(QueryStringValidation validation);

        [LoggerMessage(212, LogLevel.Information, "Password for {Email} successfully changed")]
        public partial void Changed(string email);

        [LoggerMessage(213, LogLevel.Warning, "User {UserId} not found")]
        public partial void UserNotFound(int userId);

        [LoggerMessage(214, LogLevel.Warning, "Conflict: User {UserId} has updated since link was generated")]
        public partial void Conflict(int userId);

        [LoggerMessage(215, LogLevel.Warning, "UserId not an integer: {UserId}")]
        public partial void UserIdNotAnInteger(string? userId);

        [LoggerMessage(216, LogLevel.Warning, "Invalid action: {Action}")]
        public partial void InvalidAction(string? action);
    }
}
