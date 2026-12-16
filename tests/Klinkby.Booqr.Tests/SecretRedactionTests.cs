using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Assembly = System.Reflection.Assembly;

namespace Klinkby.Booqr.Tests;

/// <summary>
///     Records print every member from the compiler-generated ToString(). Any record that declares a
///     secret-looking string property must therefore define its own PrintMembers that redacts it.
/// </summary>
public class SecretRedactionTests
{
    private const BindingFlags AllDeclared =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static readonly Regex SecretName = new(
        "password|secret|token|key|hash|querystring|connectionstring",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // Names that match the pattern but hold no secret (token *type* is the constant "Bearer").
    private static readonly HashSet<string> Allowlist = new(["TokenType"], StringComparer.Ordinal);

    [Fact]
    public void GIVEN_RecordWithSecretMember_WHEN_Inspected_THEN_DeclaringTypeRedactsToString()
    {
        var offenders = new[] { ArchitectureTestFixture.Core, ArchitectureTestFixture.Application, ArchitectureTestFixture.Infrastructure, ArchitectureTestFixture.Api }
            .Select(Assembly.Load)
            .SelectMany(a => a.GetTypes())
            .Where(IsRecord)
            .SelectMany(t => t.GetProperties(AllDeclared)
                .Where(p => p.PropertyType == typeof(string)
                            && (p.GetMethod?.IsPublic == true || p.GetMethod?.IsAssembly == true)
                            && SecretName.IsMatch(p.Name)
                            && !Allowlist.Contains(p.Name))
                .Select(p => (Type: t, Property: p)))
            .Where(x => !HasUserDefinedPrintMembers(x.Type))
            .Select(x => $"{x.Type.FullName}.{x.Property.Name}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(offenders.Count == 0,
            "Records must declare a user-defined PrintMembers redacting secret members: " +
            string.Join(", ", offenders));
    }

    private static bool IsRecord(Type type) =>
        type.GetMethod("<Clone>$", AllDeclared) is not null;

    private static bool HasUserDefinedPrintMembers(Type type) =>
        type.GetMethods(AllDeclared).Any(m =>
            string.Equals(m.Name, "PrintMembers", StringComparison.Ordinal)
            && m.GetParameters() is [{ ParameterType: var p }]
            && p == typeof(StringBuilder)
            && !m.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false));
}
