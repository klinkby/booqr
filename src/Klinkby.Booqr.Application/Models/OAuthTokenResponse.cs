using System.Text;
using System.Text.Json.Serialization;

namespace Klinkby.Booqr.Application.Models;

public sealed record OAuthTokenResponse(
    [property: JsonPropertyName("access_token")]
    string AccessToken,
    [property: JsonPropertyName("expires_in")]
    int ExpiresIn,
    [property: JsonIgnore]
    DateTime RefreshTokenExpiration,
    [property: JsonPropertyName("token_type")]
    string TokenType = "Bearer"
)
    : RefreshTokenDto
{
    // Redacts secrets from the compiler-generated ToString().
    protected override bool PrintMembers(StringBuilder builder)
    {
        if (base.PrintMembers(builder))
        {
            builder.Append(", ");
        }

        builder.Append("AccessToken = ").Append("***");
        builder.Append(", ");
        builder.Append("ExpiresIn = ").Append(ExpiresIn);
        builder.Append(", ");
        builder.Append("RefreshTokenExpiration = ").Append(RefreshTokenExpiration);
        builder.Append(", ");
        builder.Append("TokenType = ").Append(TokenType);
        return true;
    }
}
