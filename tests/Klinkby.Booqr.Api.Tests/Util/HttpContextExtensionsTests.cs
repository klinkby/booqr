using Klinkby.Booqr.Api.Models;
using Klinkby.Booqr.Api.Util;
using Klinkby.Booqr.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Klinkby.Booqr.Api.Tests.Util;

public class HttpContextExtensionsTests
{
    [Fact]
    public void GIVEN_NoRequestCultureFeature_WHEN_SetContentLanguage_THEN_NoLanguageHeadersAreWritten()
    {
        var context = new DefaultHttpContext();

        context.SetContentLanguage();

        Assert.False(context.Response.Headers.ContainsKey(HeaderNames.Vary));
        Assert.False(context.Response.Headers.ContainsKey(HeaderNames.ContentLanguage));
    }

    [Fact]
    public void GIVEN_RequestCulture_WHEN_SetContentLanguage_THEN_VaryAndContentLanguageAreWritten()
    {
        var context = new DefaultHttpContext();
        context.Features.Set<IRequestCultureFeature>(new RequestCultureFeature(new RequestCulture("da-DK"), null));

        context.SetContentLanguage();

        Assert.Equal(HeaderNames.AcceptLanguage, context.Response.Headers.Vary.ToString());
        Assert.Equal("da-DK", context.Response.Headers.ContentLanguage.ToString());
    }

    [Fact]
    public void GIVEN_NoTenant_WHEN_GetContextAuthority_THEN_ReturnsRequestSchemeAndHost()
    {
        var context = CreateContext(new FakeTenantContext(hasTenant: false));
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("localhost:8080");

        string actual = context.GetContextAuthority();

        Assert.Equal("http://localhost:8080", actual);
    }

    [Fact]
    public void GIVEN_Tenant_WHEN_GetContextAuthority_THEN_ReturnsTenantSubdomainUnderBaseDomain()
    {
        var context = CreateContext(new FakeTenantContext(hasTenant: true));

        string actual = context.GetContextAuthority();

        Assert.Equal("https://acme.booqr.test", actual);
    }

    [Fact]
    public void GIVEN_PublicBaseAddress_WHEN_GetContextAuthority_THEN_UsesItAndIgnoresRequestHost()
    {
        var context = CreateContext(new FakeTenantContext(hasTenant: true), new Uri("http://localhost:5000"));
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("evil.test");

        string actual = context.GetContextAuthority();

        Assert.Equal("http://acme.localhost:5000", actual);
    }

    private static DefaultHttpContext CreateContext(ITenantContext tenantContext, Uri? publicBaseAddress = null)
    {
        ServiceProvider services = new ServiceCollection()
            .AddSingleton(tenantContext)
            .AddSingleton(Options.Create(new TenancySettings
            {
                BaseDomain = "booqr.test",
                ReservedSubdomains = [],
                PublicBaseAddress = publicBaseAddress
            }))
            .BuildServiceProvider();
        return new DefaultHttpContext { RequestServices = services };
    }

    private sealed class FakeTenantContext(bool hasTenant) : ITenantContext
    {
        public int TenantId => 1;
        public string DbRole => "t_1";
        public string Slug => "acme";
        public string DisplayName => "Acme";
        public bool HasTenant => hasTenant;
    }
}
