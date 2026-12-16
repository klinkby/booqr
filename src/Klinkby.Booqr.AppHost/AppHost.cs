using Aspire.Hosting.Dotnet;

const string apiProject = "../Klinkby.Booqr.Api/Klinkby.Booqr.Api.csproj";
const string databaseName = "booqr";

IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

// Generated once and kept in user secrets: provisioning derives the tenant role passwords from it, so it
// must be the same in every run and for both the admin CLI and the API.
IResourceBuilder<ParameterResource> masterSecret = builder.AddParameter(
    "tenant-master-secret",
    new GenerateParameterDefault { MinLength = 64, Special = false },
    secret: true,
    persist: true);

// Persistent: survives AppHost restarts, so only the first start pays for initdb. Same image as
// redist/docker-compose.yml; the initdb scripts run in POSTGRES_DB.
#pragma warning disable ASPIREPERSISTENCE001 // WithPersistentLifetime is experimental
IResourceBuilder<PostgresServerResource> postgres = builder.AddPostgres("postgres")
    .WithImageTag("19-alpine3.25")
    .WithEnvironment("POSTGRES_DB", databaseName)
    .WithInitFiles("../../redist/initdb")
    .WithPersistentLifetime();
#pragma warning restore ASPIREPERSISTENCE001

// No credentials: every consumer connects as its own role, never as the superuser.
EndpointReference endpoint = postgres.Resource.PrimaryEndpoint;
ReferenceExpression connectionString = ReferenceExpression.Create(
    $"Host={endpoint.Property(EndpointProperty.Host)};Port={endpoint.Property(EndpointProperty.Port)};Database={databaseName}");

IResourceBuilder<DotnetProjectResource> migrate = AddAdmin("migrate", "--migrate")
    .WaitFor(postgres);

// Started by hand once per new database: provisioning fails if the slug already exists.
AddAdmin("provision-dev", "--provision", "dev", "admin@example.com")
    .WaitForCompletion(migrate)
    .WithExplicitStart();

// The port is fixed in the API's Program.cs, hence no proxy in front of it.
builder.AddDotnetProject("api", apiProject, IgnoreProjectEndpoints)
    .WithHttpEndpoint(port: 5000, targetPort: 5000, isProxied: false)
    .WithHttpHealthCheck("/api/health")
    .DisableForwardedHeaders()
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    // appsettings.json also binds *:8080; keep that off the network and clear of port conflicts.
    .WithEnvironment("Kestrel__Endpoints__Http__Url", "http://127.0.0.1:0")
    .WithEnvironment("AllowedHosts", "localhost;*.localhost")
    .WithEnvironment("Infrastructure__Tenancy__BaseDomain", "localhost")
    .WithEnvironment("Infrastructure__Tenancy__PublicBaseAddress", "http://localhost:5000")
    .WithEnvironment("DevMail__LogOnly", "true")
    .WithEnvironment("Infrastructure__TenantDataSources__BaseConnectionString", connectionString)
    .WithEnvironment("Infrastructure__TenantDataSources__MasterSecret", masterSecret)
    .WithEnvironment("Infrastructure__Registry__ConnectionString", connectionString)
    // Unknown tenants are cached too; keep it short so a newly provisioned one shows up at once.
    .WithEnvironment("Infrastructure__Registry__CacheTtl", "00:00:01")
    .WaitForCompletion(migrate);

await builder.Build().RunAsync();

IResourceBuilder<DotnetProjectResource> AddAdmin(string name, params string[] command) =>
    builder.AddDotnetProject(name, apiProject, IgnoreProjectEndpoints)
        .WithArgs(["admin", .. command])
        .WithEnvironment("BOOQR_ADMIN_CONNECTION_STRING", connectionString)
        .WithEnvironment("BOOQR_MIGRATOR_USERNAME", "booqr_migrator")
        // Placeholder that redist/initdb/01-control-plane.sql creates the role with.
        .WithEnvironment("BOOQR_MIGRATOR_PASSWORD", "changeme_booqr_migrator")
        .WithEnvironment("BOOQR_TENANT_MASTER_SECRET", masterSecret);

static void IgnoreProjectEndpoints(ProjectResourceOptions options)
{
    options.ExcludeLaunchProfile = true;
    options.ExcludeKestrelEndpoints = true;
}
