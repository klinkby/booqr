using Klinkby.Booqr.Core;

namespace Klinkby.Booqr.Tests;

public class SecretRedactionTests
{
    private const string Sentinel = "S3NT1NEL";

    [Fact]
    public void GIVEN_User_WHEN_ToString_THEN_PasswordHashIsRedacted()
    {
        var user = new User("a@b.dk", $"{Sentinel}-PasswordHash", "Admin", "Visible Name", 12345678);

        var text = user.ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("PasswordHash = ***", text, StringComparison.Ordinal);
        Assert.Contains("a@b.dk", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_PartialUser_WHEN_ToString_THEN_PasswordHashIsRedacted()
    {
        var user = new PartialUser(1) { Email = "a@b.dk", PasswordHash = $"{Sentinel}-PasswordHash" };

        var text = user.ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("PasswordHash = ***", text, StringComparison.Ordinal);
        Assert.Contains("a@b.dk", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_RefreshToken_WHEN_ToString_THEN_HashAndReplacedByAreRedacted()
    {
        var token = new RefreshToken(
            $"{Sentinel}-Hash", Guid.NewGuid(), 4242, DateTime.UnixEpoch, DateTime.UnixEpoch,
            ReplacedBy: $"{Sentinel}-ReplacedBy");

        var text = token.ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("Hash = ***", text, StringComparison.Ordinal);
        Assert.Contains("ReplacedBy = ***", text, StringComparison.Ordinal);
        Assert.Contains("UserId = 4242", text, StringComparison.Ordinal);
    }
}
