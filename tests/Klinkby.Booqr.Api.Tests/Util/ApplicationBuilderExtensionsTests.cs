using Klinkby.Booqr.Api.Util;

namespace Klinkby.Booqr.Api.Tests.Util;

public class ApplicationBuilderExtensionsTests
{
    [Theory]
    [InlineData("acme.booqr.dk", "acme")]
    [InlineData("ACME.booqr.dk", "acme")]
    public void GIVEN_SingleLabelSubdomain_WHEN_ExtractTenantSlug_THEN_ReturnsLowerCaseSlug(string host, string expected)
    {
        string? actual = ApplicationBuilderExtensions.ExtractTenantSlug(host, "booqr.dk", []);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void GIVEN_EmptyHost_WHEN_ExtractTenantSlug_THEN_ReturnsNull()
    {
        string? actual = ApplicationBuilderExtensions.ExtractTenantSlug(string.Empty, "booqr.dk", []);

        Assert.Null(actual);
    }

    [Theory]
    [InlineData("a.b.booqr.dk")]
    [InlineData(".booqr.dk")]
    public void GIVEN_MultiLabelOrEmptyRemainder_WHEN_ExtractTenantSlug_THEN_ReturnsNull(string host)
    {
        string? actual = ApplicationBuilderExtensions.ExtractTenantSlug(host, "booqr.dk", []);

        Assert.Null(actual);
    }

    [Fact]
    public void GIVEN_ReservedSubdomain_WHEN_ExtractTenantSlug_THEN_ReturnsNull()
    {
        string? actual = ApplicationBuilderExtensions.ExtractTenantSlug("WWW.booqr.dk", "booqr.dk", ["www"]);

        Assert.Null(actual);
    }
}
