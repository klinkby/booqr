using System.Collections.Specialized;
using System.Globalization;
using BCryptNet = BCrypt.Net.BCrypt;

namespace Klinkby.Booqr.Application.Util;

internal static class Query
{
    public const string Id = "id";
    public const string ETag = "etag";
    public const string Action = "action";
    public const string ChangePasswordAction = "change-password";
    public const string Tenant = "tenant";
    public const string PasswordVersion = "pv";
    public const string CalendarFeedAction = "calendar-feed";
}

internal static class UserExtensions
{
    internal static PartialUser WithPasswordHash(this PartialUser user, string password) =>
        user with { PasswordHash = BCryptNet.EnhancedHashPassword(password) };

    internal static NameValueCollection GetPasswordResetParameters(this User user) =>
        new()
        {
            [Query.Id] = user.Id.ToString(CultureInfo.InvariantCulture),
            [Query.ETag] = user.ETag,
            [Query.Action] = Query.ChangePasswordAction,
        };

    /// <summary>
    ///     Signed parameters of a calendar feed link. The user must have a password hash (callers check first).
    /// </summary>
    internal static NameValueCollection GetCalendarFeedParameters(this User user, int tenantId, string hmacKey)
    {
        ArgumentNullException.ThrowIfNull(user.PasswordHash, nameof(user));
        return new()
        {
            [Query.Id] = user.Id.ToString(CultureInfo.InvariantCulture),
            [Query.Tenant] = tenantId.ToString(CultureInfo.InvariantCulture),
            [Query.Action] = Query.CalendarFeedAction,
            [Query.PasswordVersion] = PasswordFingerprint.Compute(user.PasswordHash, hmacKey),
        };
    }

    internal static bool ValidateETagParameter(this Audit user, NameValueCollection parameters) =>
        string.Equals(parameters[Query.ETag], user.ETag, StringComparison.Ordinal);

    extension(User user)
    {
        /// <summary>
        ///     True when the user is staff (<see cref="UserRole.Employee" /> or
        ///     <see cref="UserRole.Admin" />) rather than a <see cref="UserRole.Customer" />.
        /// </summary>
        internal bool IsStaff =>
            string.Equals(user.Role, UserRole.Admin, StringComparison.Ordinal) || string.Equals(user.Role, UserRole.Employee, StringComparison.Ordinal);
    }
}
