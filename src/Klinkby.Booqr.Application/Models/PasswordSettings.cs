using System.Text;
using Microsoft.Extensions.Options;

namespace Klinkby.Booqr.Application.Models;

/// <summary>
/// Represents the configuration settings for password handling.
/// </summary>
public sealed record PasswordSettings
{
    [Required]
    public required string HmacKey { get; set; }

    /// <summary>
    /// Gets or sets the path used for password reset operations. Defaults to "change-password".
    /// </summary>
    [Required]
    public string ResetPath { get; set; } = "/change-password";

    /// <summary>
    /// Gets or sets the timeout duration for password reset tokens. Defaults to 2 hours.
    /// </summary>
    [Required, Range(1, Int32.MaxValue)]
    public int ResetTimeoutHours { get; set; } = 2;

    /// <summary>
    /// Gets or sets the timeout duration for sign-up tokens. Defaults to 24 hours.
    /// </summary>
    [Required, Range(1, Int32.MaxValue)]
    public int SignUpTimeoutHours { get; set; } = 24;

    /// <summary>
    /// Gets or sets the lifetime in days of a signed iCal calendar feed link. Defaults to 365 days.
    /// </summary>
    [Required, Range(1, 3650)]
    public int CalendarFeedTimeoutDays { get; set; } = 365;

    // Redacts secrets from the compiler-generated ToString().
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("HmacKey = ").Append("***");
        builder.Append(", ");
        builder.Append("ResetPath = ").Append(ResetPath);
        builder.Append(", ");
        builder.Append("ResetTimeoutHours = ").Append(ResetTimeoutHours);
        builder.Append(", ");
        builder.Append("SignUpTimeoutHours = ").Append(SignUpTimeoutHours);
        builder.Append(", ");
        builder.Append("CalendarFeedTimeoutDays = ").Append(CalendarFeedTimeoutDays);
        return true;
    }
}


[OptionsValidator]
internal sealed partial class ValidatePasswordSettings : IValidateOptions<PasswordSettings>;
