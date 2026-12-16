using Klinkby.Booqr.Api.Admin;
using Npgsql;

namespace Klinkby.Booqr.Api.Tests.Admin;

/// <summary>Serialises every test that mutates process environment variables.</summary>
[CollectionDefinition(nameof(AdminConfigEnvironmentGroup), DisableParallelization = true)]
public sealed class AdminConfigEnvironmentGroup
{
}

[Collection(nameof(AdminConfigEnvironmentGroup))]
public sealed class AdminConfigTests : IDisposable
{
    private const string ConnectionStringVar = "BOOQR_ADMIN_CONNECTION_STRING";
    private const string MigratorUsernameVar = "BOOQR_MIGRATOR_USERNAME";
    private const string MigratorPasswordVar = "BOOQR_MIGRATOR_PASSWORD";
    private const string MasterSecretVar = "BOOQR_TENANT_MASTER_SECRET";
    private const string NewMasterSecretVar = "BOOQR_TENANT_MASTER_SECRET_NEW";

    private readonly Dictionary<string, string?> _originalValues = new(StringComparer.Ordinal);
    private readonly List<string> _tempFiles = [];

    public AdminConfigTests()
    {
        // Ensure no ambient *_FILE indirection leaks into the fixed-name variables.
        foreach (string name in new[] { ConnectionStringVar, MigratorUsernameVar, MigratorPasswordVar, MasterSecretVar, NewMasterSecretVar })
        {
            SetEnv(name + "_FILE", null);
        }
    }

    public void Dispose()
    {
        foreach ((string name, string? value) in _originalValues)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        foreach (string file in _tempFiles)
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void GIVEN_VariableSet_WHEN_Require_THEN_ReturnsValue()
    {
        string name = UniqueName();
        string value = Guid.NewGuid().ToString("N");
        SetEnv(name, value);

        string actual = AdminConfig.Require(name);

        Assert.Equal(value, actual);
    }

    [Fact]
    public void GIVEN_NeitherVariableNorFileSet_WHEN_Require_THEN_Throws()
    {
        string name = UniqueName();

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => AdminConfig.Require(name));

        Assert.Contains(name, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_VariableAndFileBothSet_WHEN_Require_THEN_Throws()
    {
        string name = UniqueName();
        SetEnv(name, Guid.NewGuid().ToString("N"));
        SetEnv(name + "_FILE", WriteTempFile(Guid.NewGuid().ToString("N")));

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => AdminConfig.Require(name));

        Assert.Contains("not both", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_FileWithTrailingNewlines_WHEN_Require_THEN_ReadsValueAndTrimsNewlines()
    {
        string name = UniqueName();
        string value = Guid.NewGuid().ToString("N");
        SetEnv(name + "_FILE", WriteTempFile(value + "\r\n\n"));

        string actual = AdminConfig.Require(name);

        Assert.Equal(value, actual);
    }

    [Fact]
    public void GIVEN_FileMissing_WHEN_Require_THEN_ThrowsInvalidOperationExceptionWrappingIOException()
    {
        string name = UniqueName();
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing.txt");
        SetEnv(name + "_FILE", path);

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => AdminConfig.Require(name));

        Assert.IsAssignableFrom<IOException>(ex.InnerException);
    }

    [Fact]
    public void GIVEN_FileContainsOnlyNewlines_WHEN_Require_THEN_Throws()
    {
        string name = UniqueName();
        SetEnv(name + "_FILE", WriteTempFile("\r\n"));

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => AdminConfig.Require(name));

        Assert.Contains("is empty", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_SecretShorterThan32Bytes_WHEN_MasterSecret_THEN_Throws()
    {
        SetEnv(MasterSecretVar, new string('a', 31));

        Assert.Throws<InvalidOperationException>(AdminConfig.MasterSecret);
    }

    [Fact]
    public void GIVEN_SecretOf32Bytes_WHEN_MasterSecret_THEN_ReturnsValue()
    {
        string secret = Guid.NewGuid().ToString("N");
        SetEnv(MasterSecretVar, secret);

        Assert.Equal(secret, AdminConfig.MasterSecret());
    }

    [Fact]
    public void GIVEN_FifteenTwoByteChars_WHEN_MasterSecret_THEN_CountsBytesNotChars()
    {
        // 15 two-byte characters is 30 UTF-8 bytes: too short even though it has 15 characters.
        SetEnv(MasterSecretVar, new string('é', 15));

        Assert.Throws<InvalidOperationException>(AdminConfig.MasterSecret);
    }

    [Fact]
    public void GIVEN_SecretOf16TwoByteChars_WHEN_MasterSecret_THEN_ReturnsValue()
    {
        // 16 two-byte characters is exactly 32 UTF-8 bytes.
        string secret = new('é', 16);
        SetEnv(MasterSecretVar, secret);

        Assert.Equal(secret, AdminConfig.MasterSecret());
    }

    [Fact]
    public void GIVEN_NewSecretEqualToCurrent_WHEN_NewMasterSecret_THEN_Throws()
    {
        string secret = Guid.NewGuid().ToString("N");
        SetEnv(MasterSecretVar, secret);
        SetEnv(NewMasterSecretVar, secret);

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(AdminConfig.NewMasterSecret);

        Assert.Contains(NewMasterSecretVar, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void GIVEN_NewSecretDiffersFromCurrent_WHEN_NewMasterSecret_THEN_ReturnsNewValue()
    {
        string newSecret = Guid.NewGuid().ToString("N");
        SetEnv(MasterSecretVar, Guid.NewGuid().ToString("N"));
        SetEnv(NewMasterSecretVar, newSecret);

        Assert.Equal(newSecret, AdminConfig.NewMasterSecret());
    }

    [Fact]
    public void GIVEN_WeakCurrentSecretAndStrongNewSecret_WHEN_NewMasterSecret_THEN_ReturnsNewValue()
    {
        // The current secret is not length-checked on rotation, so a weak legacy secret can be rotated away.
        string newSecret = Guid.NewGuid().ToString("N");
        SetEnv(MasterSecretVar, "weak");
        SetEnv(NewMasterSecretVar, newSecret);

        Assert.Equal(newSecret, AdminConfig.NewMasterSecret());
    }

    [Fact]
    public void GIVEN_NewSecretTooShort_WHEN_NewMasterSecret_THEN_Throws()
    {
        SetEnv(MasterSecretVar, Guid.NewGuid().ToString("N"));
        SetEnv(NewMasterSecretVar, "short");

        Assert.Throws<InvalidOperationException>(AdminConfig.NewMasterSecret);
    }

    [Fact]
    public void GIVEN_CredentialsSet_WHEN_MigratorConnectionString_THEN_ContainsUsernameAndPassword()
    {
        string database = Guid.NewGuid().ToString("N");
        string username = $"migrator_{Guid.NewGuid():N}";
        string password = Guid.NewGuid().ToString("N");
        SetEnv(ConnectionStringVar, $"Host=localhost;Database={database}");
        SetEnv(MigratorUsernameVar, username);
        SetEnv(MigratorPasswordVar, password);

        NpgsqlConnectionStringBuilder actual = new(AdminConfig.MigratorConnectionString());

        Assert.Equal(username, actual.Username);
        Assert.Equal(password, actual.Password);
        Assert.Equal(database, actual.Database);
    }

    [Fact]
    public void GIVEN_PasswordMissing_WHEN_MigratorConnectionString_THEN_Throws()
    {
        SetEnv(ConnectionStringVar, $"Host=localhost;Database={Guid.NewGuid():N}");
        SetEnv(MigratorUsernameVar, Guid.NewGuid().ToString("N"));
        SetEnv(MigratorPasswordVar, null);

        Assert.Throws<InvalidOperationException>(AdminConfig.MigratorConnectionString);
    }

    [Fact]
    public void GIVEN_ConnectionStringSet_WHEN_BaseConnectionString_THEN_ReturnsValueWithoutCredentials()
    {
        string value = $"Host=localhost;Database={Guid.NewGuid():N}";
        SetEnv(ConnectionStringVar, value);

        Assert.Equal(value, AdminConfig.BaseConnectionString());
    }

    private static string UniqueName() => $"BOOQR_TEST_{Guid.NewGuid():N}";

    /// <summary>Sets a variable for this test and remembers its original value for restoration.</summary>
    private void SetEnv(string name, string? value)
    {
        _originalValues.TryAdd(name, Environment.GetEnvironmentVariable(name));
        Environment.SetEnvironmentVariable(name, value);
    }

    private string WriteTempFile(string content)
    {
        string path = Path.Combine(Path.GetTempPath(), $"booqr-admin-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, content);
        _tempFiles.Add(path);
        return path;
    }
}
