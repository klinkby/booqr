using Klinkby.Booqr.Infrastructure.Models;

namespace Klinkby.Booqr.Infrastructure.Tests.Models;

public class SecretRedactionTests
{
    private const string Sentinel = "S3NT1NEL";

    [Fact]
    public void GIVEN_RegistrySettings_WHEN_ToString_THEN_ConnectionStringAndPasswordAreRedacted()
    {
        var text = new RegistrySettings
        {
            ConnectionString = $"{Sentinel}-ConnectionString",
            RegistryPassword = $"{Sentinel}-RegistryPassword",
            RegistryUsername = "registry_visible"
        }.ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("ConnectionString = ***", text, StringComparison.Ordinal);
        Assert.Contains("RegistryPassword = ***", text, StringComparison.Ordinal);
        Assert.Contains("RegistryUsername = registry_visible", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_BatchSettings_WHEN_ToString_THEN_ConnectionStringAndPasswordAreRedacted()
    {
        var text = new BatchSettings
        {
            ConnectionString = $"{Sentinel}-ConnectionString",
            BatchPassword = $"{Sentinel}-BatchPassword",
            BatchUsername = "batch_visible"
        }.ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("ConnectionString = ***", text, StringComparison.Ordinal);
        Assert.Contains("BatchPassword = ***", text, StringComparison.Ordinal);
        Assert.Contains("BatchUsername = batch_visible", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_InfrastructureSettings_WHEN_ToString_THEN_MailClientApiKeyIsRedacted()
    {
        var text = new InfrastructureSettings
        {
            MailClientApiKey = $"{Sentinel}-MailClientApiKey",
            MailClientAccount = "account_visible",
            MailClientFromAddress = "from@example.com"
        }.ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("MailClientApiKey = ***", text, StringComparison.Ordinal);
        Assert.Contains("MailClientAccount = account_visible", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_TenantDataSourceSettings_WHEN_ToString_THEN_MasterSecretAndConnectionStringAreRedacted()
    {
        var text = new TenantDataSourceSettings
        {
            BaseConnectionString = $"{Sentinel}-BaseConnectionString",
            MasterSecret = $"{Sentinel}-MasterSecret",
            MaxPoolSize = 7
        }.ToString();

        Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
        Assert.Contains("BaseConnectionString = ***", text, StringComparison.Ordinal);
        Assert.Contains("MasterSecret = ***", text, StringComparison.Ordinal);
        Assert.Contains("MaxPoolSize = 7", text, StringComparison.Ordinal);
    }
}
