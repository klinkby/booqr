using System.Text;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Klinkby.Booqr.Core;
using BCryptNet = BCrypt.Net.BCrypt;

namespace Klinkby.Booqr.Application.Commands.Auth;

public sealed record LoginRequest(
    [Required] [StringLength(0xff)] [property: JsonConverter(typeof(EmailJsonConverter))] string Email,
    [Required] [StringLength(0xff)] string Password) : RefreshTokenDto
{
    // Redacts secrets from the compiler-generated ToString().
    protected override bool PrintMembers(StringBuilder builder)
    {
        if (base.PrintMembers(builder))
        {
            builder.Append(", ");
        }

        builder.Append("Email = ").Append(Email);
        builder.Append(", ");
        builder.Append("Password = ").Append("***");
        return true;
    }
}

public sealed partial class LoginCommand(
    IUserRepository userRepository,
    IOAuth oauth,
    ITenantContext tenantContext,
    ILogger<LoginCommand> logger) : ICommand<LoginRequest, Task<Result<OAuthTokenResponse>>>
{
    private readonly LoggerMessages _log = new(logger);

    // A syntactically valid bcrypt hash (work factor 11, matching EnhancedHashPassword's
    // default) used to run a verification even when no real hash exists. It never matches
    // any password; its only purpose is to equalize timing across login outcomes.
    private const string DummyPasswordHash =
        "$2a$11$N9qo8uLOickgx2ZMRZoMyeIjZAgcfl7p92ldGxad68LJZdL17lhWy";

    public async Task<Result<OAuthTokenResponse>> Execute(LoginRequest query, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        // Login must happen within a host-resolved tenant: GetByEmail below runs on the tenant
        // connection (RLS confines it to the host tenant), but without a tenant at all there is no
        // connection to authenticate against. Fail fast rather than let the connection provider
        // throw InvalidOperationException at GetConnection() time. The claim-vs-host mismatch check
        // for already-authenticated requests is a separate Phase 4 middleware concern.
        if (!tenantContext.HasTenant)
        {
            _log.NoTenant();
            return Problem.Unauthorized;
        }

        var userName = query.Email;
        User? user = await userRepository.GetByEmail(userName, cancellation);

        // Always run bcrypt — for unknown and unconfirmed accounts against a dummy hash —
        // so response time does not reveal whether an account exists (user enumeration).
        var passwordHash = user?.PasswordHash ?? DummyPasswordHash;
        var isPasswordValid = BCryptNet.EnhancedVerify(query.Password, passwordHash);

        if (user is null)
        {
            _log.NotFound(userName);
            return Problem.Unauthorized;
        }

        if (user.PasswordHash is null)
        {
            _log.NotConfirmed(user.Id);
            return Problem.Unauthorized;
        }

        if (!isPasswordValid)
        {
            _log.WrongPassword(user.Email);
            return Problem.Unauthorized;
        }

        if (!string.IsNullOrEmpty(query.RefreshToken))
        {
            await oauth.RevokeTokenFamily(query.RefreshToken, cancellation);
        }

        (OAuthTokenResponse response, _) = await oauth.GenerateTokenResponse(user, null, cancellation);

        _log.LoggedIn(user.Id);
        return response;
    }

    [ExcludeFromCodeCoverage]
    private sealed partial class LoggerMessages(ILogger logger)
    {
        [SuppressMessage("Performance", "CA1823:Avoid unused private fields", Justification = "Ref by SG")]
        private readonly ILogger _logger = logger;

        [LoggerMessage(130, LogLevel.Information, "User {Id} logged in")]
        public partial void LoggedIn(int id);

        [LoggerMessage(131, LogLevel.Warning, "User {Email} not found")]
        public partial void NotFound(string email);

        [LoggerMessage(132, LogLevel.Warning, "User {Email} typed the wrong password")]
        public partial void WrongPassword(string email);

        [LoggerMessage(133, LogLevel.Warning, "User {Id} has not confirmed sign up")]
        public partial void NotConfirmed(int id);

        [LoggerMessage(134, LogLevel.Warning, "Login attempted with no host-resolved tenant")]
        public partial void NoTenant();
    }
}
