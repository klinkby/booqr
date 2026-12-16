using System.Diagnostics.CodeAnalysis;
using Klinkby.Booqr.Api.Admin;

namespace Klinkby.Booqr.Api.Tests.Admin;

/// <summary>
///     Argument and configuration failures of the admin CLI, which return before any database is
///     contacted. Shares <see cref="AdminConfigEnvironmentGroup" /> because it mutates process environment
///     variables and redirects the process-wide console. The database-backed commands are covered by
///     <c>AdminRunnerIntegrationTests</c> in Klinkby.Booqr.Infrastructure.Tests.
/// </summary>
[Collection(nameof(AdminConfigEnvironmentGroup))]
public sealed class AdminRunnerTests : IDisposable
{
    private const int UsageError = 64;
    private const int Failure = 1;

    private static readonly string[] AdminVariables =
    [
        "BOOQR_ADMIN_CONNECTION_STRING", "BOOQR_MIGRATOR_USERNAME", "BOOQR_MIGRATOR_PASSWORD",
        "BOOQR_TENANT_MASTER_SECRET", "BOOQR_TENANT_MASTER_SECRET_NEW"
    ];

    private readonly Dictionary<string, string?> _originalValues = new(StringComparer.Ordinal);
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Process-wide console writers are borrowed and restored, not owned.")]
    private readonly TextWriter _originalOut = Console.Out;
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Process-wide console writers are borrowed and restored, not owned.")]
    private readonly TextWriter _originalError = Console.Error;
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public AdminRunnerTests()
    {
        foreach (var name in AdminVariables)
        {
            SetEnv(name, null);
            SetEnv(name + "_FILE", null);
        }

        Console.SetOut(_out);
        Console.SetError(_error);
    }

    public void Dispose()
    {
        Console.SetOut(_originalOut);
        Console.SetError(_originalError);
        _out.Dispose();
        _error.Dispose();
        foreach ((var name, var value) in _originalValues)
        {
            Environment.SetEnvironmentVariable(name, value);
        }
    }

    [Fact]
    public async Task GIVEN_NoArguments_WHEN_Run_THEN_UsageError()
    {
        var exitCode = await AdminRunner.RunAsync([]);

        Assert.Equal(UsageError, exitCode);
        Assert.StartsWith("Usage: admin", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GIVEN_NullArguments_WHEN_Run_THEN_Throws()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => AdminRunner.RunAsync(null!));
    }

    [Fact]
    public async Task GIVEN_UnknownCommand_WHEN_Run_THEN_UsageError()
    {
        var command = $"--{Guid.NewGuid():N}";

        var exitCode = await AdminRunner.RunAsync([command]);

        Assert.Equal(UsageError, exitCode);
        Assert.Contains($"Unknown admin command '{command}'", _error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Not_A_Slug")]
    [InlineData("-leading-dash")]
    public async Task GIVEN_InvalidSlug_WHEN_Provision_THEN_UsageErrorWithoutConfig(string? slug)
    {
        string[] args = slug is null ? ["--provision"] : ["--provision", slug];

        var exitCode = await AdminRunner.RunAsync(args);

        Assert.Equal(UsageError, exitCode);
        Assert.Contains("Invalid slug", _error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("abc")]
    public async Task GIVEN_NonIntegerTenantId_WHEN_Deprovision_THEN_UsageError(string? tenantId)
    {
        string[] args = tenantId is null ? ["--deprovision"] : ["--deprovision", tenantId];

        var exitCode = await AdminRunner.RunAsync(args);

        Assert.Equal(UsageError, exitCode);
        Assert.Contains("Must be an integer", _error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--migrate", "Migration failed")]
    [InlineData("--rotate", "Rotation failed")]
    [InlineData("--stats", "Stats failed")]
    [InlineData("--deprovision", "Deprovisioning failed")]
    public async Task GIVEN_MissingConfiguration_WHEN_Command_THEN_FailureNamesVariable(string command, string message)
    {
        string[] args = string.Equals(command, "--deprovision", StringComparison.Ordinal) ? [command, "1"] : [command];

        var exitCode = await AdminRunner.RunAsync(args);

        Assert.Equal(Failure, exitCode);
        var error = _error.ToString();
        Assert.Contains(message, error, StringComparison.Ordinal);
        Assert.Contains("BOOQR_ADMIN_CONNECTION_STRING", error, StringComparison.Ordinal);
    }

    private void SetEnv(string name, string? value)
    {
        _originalValues.TryAdd(name, Environment.GetEnvironmentVariable(name));
        Environment.SetEnvironmentVariable(name, value);
    }
}
