using Klinkby.Booqr.Api.Admin;

namespace Klinkby.Booqr.Infrastructure.Tests.Services;

public sealed class ScramVerifierTests
{
    [Fact]
    public void GIVEN_FixedSalt_WHEN_Create_THEN_ReturnsKnownVerifier()
    {
        var salt = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();

        var actual = ScramVerifier.Create("pencil", salt);

        Assert.Equal("SCRAM-SHA-256$4096:AAECAwQFBgcICQoLDA0ODw==$zHCdol2044/ZyWzPLi7oxApCkamKw9Z+E4U/QApd/5Y=:dd5peBOitVnLNFu7VmwP+HiDaaw4OUCv396eVCWhYiE=", actual);
    }

    [Fact]
    public void GIVEN_NoSalt_WHEN_CreateTwice_THEN_VerifiersDifferWithScramPrefix()
    {
        var first = ScramVerifier.Create("pencil");
        var second = ScramVerifier.Create("pencil");

        Assert.NotEqual(first, second, StringComparer.Ordinal);
        Assert.StartsWith("SCRAM-SHA-256$4096:", first, StringComparison.Ordinal);
        Assert.StartsWith("SCRAM-SHA-256$4096:", second, StringComparison.Ordinal);
    }
}
