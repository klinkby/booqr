using System.Globalization;

namespace Klinkby.Booqr.Application.Util;

internal static class EmbeddedResourceExtensions
{
    public static Message ComposeMessage(this EmbeddedResource template, string toEmail, string subject, string tenantName,
        Dictionary<string, string> replacements)
    {
        replacements["tenantName"] = tenantName;
        return Message.From(
            toEmail,
            subject,
            Handlebars.Replace(template.ReadToEnd(), replacements));
    }

    /// <summary>
    ///     Composes a mail to <paramref name="user" /> with a signed link to the change-password page that
    ///     expires after <paramref name="timeoutHours" />.
    /// </summary>
    public static Message ComposePasswordLinkMessage(this EmbeddedResource template, User user, string subject,
        int timeoutHours, string authority, PasswordSettings settings, IExpiringQueryString expiringQueryString,
        string tenantName) =>
        template.ComposeMessage(
            user.Email,
            subject,
            tenantName,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["name"] = user.Name ?? user.Email,
                ["resetlink"] = authority
                                + settings.ResetPath
                                + expiringQueryString.Create(
                                    TimeSpan.FromHours(timeoutHours),
                                    user.GetPasswordResetParameters()),
                ["expiryhours"] = timeoutHours.ToString(CultureInfo.InvariantCulture)
            });

    /// <summary>Composes the password reset mail, shared by password reset and sign-up of a known email.</summary>
    public static Message ComposePasswordResetMessage(this User user, string authority, PasswordSettings settings,
        IExpiringQueryString expiringQueryString, string tenantName) =>
        EmbeddedResource.Properties_PasswordReset_handlebars.ComposePasswordLinkMessage(
            user, MailResources.ResetPasswordSubject, settings.ResetTimeoutHours, authority, settings,
            expiringQueryString, tenantName);

    private static string ReadToEnd(this EmbeddedResource embeddedResource)
    {
        using StreamReader reader = embeddedResource.GetReader();
        return reader.ReadToEnd();
    }
}
