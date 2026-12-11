using System.Text;
using System.Text.Json.Serialization;

namespace Klinkby.Booqr.Application.Models;

public abstract record RefreshTokenDto
{
    [property: JsonIgnore]
    public string? RefreshToken { get; set; }

    // Redacts secrets from the compiler-generated ToString().
    protected virtual bool PrintMembers(StringBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Append("RefreshToken = ").Append("***");
        return true;
    }
}
