using Klinkby.Booqr.Application.Commands.CalendarFeeds;

namespace Klinkby.Booqr.Application.Tests;

public class SecretRedactionTests
{
    private const string Sentinel = "S3NT1NEL";

    [Fact]
    public void GIVEN_RefreshRequest_WHEN_ToString_THEN_RefreshTokenIsRedacted()
    {
        var text = new RefreshRequest { RefreshToken = $"{Sentinel}-RefreshToken" }.ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("RefreshToken = ***", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_LogoutRequest_WHEN_ToString_THEN_RefreshTokenIsRedacted()
    {
        var text = new LogoutRequest { RefreshToken = $"{Sentinel}-RefreshToken" }.ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("RefreshToken = ***", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_LoginRequest_WHEN_ToString_THEN_PasswordAndInheritedRefreshTokenAreRedacted()
    {
        var text = new LoginRequest("a@b.dk", $"{Sentinel}-Password") { RefreshToken = $"{Sentinel}-RefreshToken" }
            .ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("Password = ***", text, StringComparison.Ordinal);
        Assert.Contains("RefreshToken = ***", text, StringComparison.Ordinal);
        Assert.Contains("Email = a@b.dk", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_ChangePasswordRequest_WHEN_ToString_THEN_PasswordAndQueryStringAreRedacted()
    {
        var text = new ChangePasswordRequest($"{Sentinel}-Password", $"{Sentinel}-QueryString").ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("Password = ***", text, StringComparison.Ordinal);
        Assert.Contains("QueryString = ***", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_GetCalendarFeedRequest_WHEN_ToString_THEN_QueryStringIsRedacted()
    {
        var text = new GetCalendarFeedRequest($"{Sentinel}-QueryString", "acme.booqr.dk").ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("QueryString = ***", text, StringComparison.Ordinal);
        Assert.Contains("Host = acme.booqr.dk", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_OAuthTokenResponse_WHEN_ToString_THEN_AccessAndRefreshTokensAreRedacted()
    {
        var text = new OAuthTokenResponse($"{Sentinel}-AccessToken", 3600, DateTime.UnixEpoch)
        {
            RefreshToken = $"{Sentinel}-RefreshToken"
        }.ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("AccessToken = ***", text, StringComparison.Ordinal);
        Assert.Contains("RefreshToken = ***", text, StringComparison.Ordinal);
        Assert.Contains("ExpiresIn = 3600", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_JwtSettings_WHEN_ToString_THEN_KeyIsRedacted()
    {
        var text = new JwtSettings { Key = $"{Sentinel}-Key", Issuer = "issuer.example", Audience = "aud" }.ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("Key = ***", text, StringComparison.Ordinal);
        Assert.Contains("Issuer = issuer.example", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_PasswordSettings_WHEN_ToString_THEN_HmacKeyIsRedacted()
    {
        var text = new PasswordSettings { HmacKey = $"{Sentinel}-HmacKey", ResetPath = "/reset-visible" }.ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("HmacKey = ***", text, StringComparison.Ordinal);
        Assert.Contains("ResetPath = /reset-visible", text, StringComparison.Ordinal);
    }
}
