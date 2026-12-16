using System.Diagnostics;
using System.Net.Sockets;
using System.Reflection;
using Klinkby.Booqr.Api;
using Klinkby.Booqr.Api.Admin;
using Klinkby.Booqr.Api.Worker;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.OpenApi;
using NLog.Web;

var timer = Stopwatch.StartNew();

// Admin mode: same Native-AOT image, started with a leading "admin" argument, runs one
// provisioning/migration command against the database and exits without starting Kestrel or any
// part of the web pipeline (docs/1-design.md "2b. Admin CLI (admin mode)"). Detected before the
// WebApplicationBuilder is created so the admin path never touches tenant/registry HTTP request
// context. Detects the flag and hands the remaining args to AdminRunner, which runs the command
// and returns the process exit code.
if (args.Length > 0 && string.Equals(args[0], "admin", StringComparison.OrdinalIgnoreCase))
{
    return await AdminRunner.RunAsync(args[1..]);
}

// Worker mode: same Native-AOT image, started with a leading "worker" argument, runs the
// cross-tenant scheduled jobs (reminder mail, refresh-token flush) as the booqr_batch
// (BYPASSRLS) role on a generic host - no Kestrel, no JWT, no tenant data sources/master
// secret. See Klinkby.Booqr.Api.Worker.WorkerRunner for the security-boundary rationale.
if (args.Length > 0 && string.Equals(args[0], "worker", StringComparison.OrdinalIgnoreCase))
{
    return await WorkerRunner.RunAsync(args[1..]);
}

// Or API mode:
WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(args);

// Detect if running in OpenAPI document generation mode
// https://learn.microsoft.com/aspnet/core/fundamentals/openapi/aspnetcore-openapi
var isMockServer = string.Equals(Assembly.GetEntryAssembly()?.GetName().Name, "GetDocument.Insider", StringComparison.Ordinal);

ConfigureLogging(builder, isMockServer);
ConfigureServices(builder, isMockServer);

WebApplication app = builder.Build();
ConfigureMiddleware(app, isMockServer);
ConfigureEndpoints(app);

await RunApplicationAsync(app, timer);
return 0;

static void ConfigureLogging(WebApplicationBuilder builder, bool isMockServer)
{
    if (isMockServer)
    {
        return;
    }

    builder.Logging.ClearProviders();
    builder.Host.UseNLog();
#if DEBUG
    builder.AddDevTelemetry();
#endif
}

static void ConfigureServices(WebApplicationBuilder builder, bool isMockServer)
{
    ConfigurationManager configuration = builder.Configuration;
    builder.Services
        .AddApplication(configuration.GetRequiredSection("Application"), isMockServer)
        .AddApi(configuration.GetRequiredSection("Application:Jwt"));

    if (isMockServer)
    {
        builder.Services.AddOpenApi(ConfigureBearerAuthentication);
    }
    else
    {
        builder.Services
            .AddSingleton<TimeProvider>(static _ => TimeProvider.System)
            .AddTenancy(configuration.GetRequiredSection("Infrastructure:Tenancy"))
            .AddApiInfrastructure(configuration.GetRequiredSection("Infrastructure"));
#if DEBUG
        builder.AddDevMailClient();
#endif

        // Finish draining (incl. HAProxy's long-lived H2 connections) inside docker-compose's
        // 5s stop_grace_period, so Kestrel unlinks its unix socket before Docker SIGKILLs us.
        builder.Services.Configure<HostOptions>(static options => options.ShutdownTimeout = TimeSpan.FromSeconds(4.5));

        // CreateSlimBuilder omits the default host-filtering startup filter, so wire it
        // explicitly. The app emits its own authority (e.g. password-reset links) from the
        // Host header, so constrain it here as defense-in-depth instead of trusting the proxy
        // alone. An unset or "*" value allows all hosts (dev); production sets the real host.
        builder.Services.Configure<HostFilteringOptions>(options =>
        {
            var allowedHosts = configuration["AllowedHosts"];
            if (!string.IsNullOrWhiteSpace(allowedHosts) && !string.Equals(allowedHosts, "*", StringComparison.Ordinal))
            {
                options.AllowedHosts = allowedHosts
                    .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            }
        });
        builder.WebHost
            .UseKestrelCore()
            .UseUrls()
            .ConfigureKestrel(options =>
            {
                // Optional Unix socket endpoint (typically for container/proxy scenarios) supporting H2C
                var unixSocketPath = configuration["Kestrel:UnixSocketPath"];
                if (!string.IsNullOrWhiteSpace(unixSocketPath))
                {
                    // HAProxy terminates TLS and forwards every client over h2c with the original
                    // :scheme=https (no URI rewrite in haproxy.cfg); Kestrel otherwise resets those streams
                    // for not matching the cleartext transport (502 "SH", e.g. Google-Calendar-Importer).
                    // Safe: only the trusted proxy reaches this socket.
                    options.AllowAlternateSchemes = true;
                    options.ListenUnixSocket(unixSocketPath, listenOptions =>
                    {
                        listenOptions.Protocols = HttpProtocols.Http2;
                    });
                }
                else
                {
                    // TCP endpoint for direct access (e.g., local/dev) supporting HTTP/1.1
                    options.ListenLocalhost(5000, listenOptions =>
                    {
                        listenOptions.Protocols = HttpProtocols.Http1;
                    });
                }
            });
    }
}

static void ConfigureMiddleware(WebApplication app, bool isMockServer)
{
    if (isMockServer)
    {
        return;
    }

    app.UseHostFiltering();
    app.UseRequestLocalization();
    app.UseTenantResolution();
    app.UseRateLimiter();
    app.UseAuthorization();

    if (app.Environment.IsDevelopment())
    {
        app.UseDeveloperExceptionPage();
    }
    else
    {
        app.UseExceptionHandler(new ExceptionHandlerOptions { AllowStatusCode404Response = true });
    }

    app.UseSecurityHeaders();
}

static void ConfigureEndpoints(WebApplication app)
{
    app.UseStatusCodePages();
    app.MapHealthChecks("/api/health");
    app.MapApiRoutes();
}

// The configured Kestrel unix socket path, or null when unset or on Windows.
static string? GetUnixSocketPath(IConfiguration configuration)
{
    var unixSocketPath = configuration["Kestrel:UnixSocketPath"];
    return string.IsNullOrWhiteSpace(unixSocketPath) || OperatingSystem.IsWindows() ? null : unixSocketPath;
}

// Let a reverse proxy running as another user connect to the unix socket.
static void SetUnixSocketPermissions(string? unixSocketPath)
{
    if (unixSocketPath is null)
    {
        return;
    }

    File.SetUnixFileMode(unixSocketPath,
        UnixFileMode.UserRead | UnixFileMode.UserWrite |
        UnixFileMode.GroupRead | UnixFileMode.GroupWrite |
        UnixFileMode.OtherRead | UnixFileMode.OtherWrite);
}

// The socket lives on a host bind mount, so it outlives the container. Kestrel unlinks it only on
// graceful shutdown; after a SIGKILL/OOM/host crash the stale inode makes bind() fail with
// EADDRINUSE and the container crash-loops. Remove it only if nothing is accepting on it, so a
// live listener is never hijacked (its bind then fails loudly, as it should).
static void RemoveStaleUnixSocket(string? unixSocketPath, ProgramLoggerMessages log)
{
    if (unixSocketPath is null || !File.Exists(unixSocketPath))
    {
        return;
    }

    using Socket probe = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
    try
    {
        probe.Connect(new UnixDomainSocketEndPoint(unixSocketPath));
    }
    catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionRefused)
    {
        File.Delete(unixSocketPath);
        log.StaleSocketRemoved(unixSocketPath);
    }
}

static async Task RunApplicationAsync(WebApplication app, Stopwatch timer)
{
    ProgramLoggerMessages log = new(app.Services.GetRequiredService<ILogger<Program>>());
    var unixSocketPath = GetUnixSocketPath(app.Configuration);

    try
    {
        RemoveStaleUnixSocket(unixSocketPath, log);
        await app.StartAsync();
        SetUnixSocketPermissions(unixSocketPath);
        log.AppLaunch(timer.Elapsed);
        await app.WaitForShutdownAsync();
        log.AppShutdown(timer.Elapsed);
    }
    catch (Exception exception)
    {
        log.AppCrash(exception, timer.Elapsed);
        throw;
    }
    finally
    {
        NLog.LogManager.Shutdown();
    }
}

static void ConfigureBearerAuthentication(OpenApiOptions options)
{
    OpenApiSecuritySchemeReference schemaReference = new(JwtBearerDefaults.AuthenticationScheme);

    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Servers = [new() { Url = "/" }];
        document.Info.Description = "Booqr API";
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>(StringComparer.Ordinal);
        document.Components.SecuritySchemes.Add(
            JwtBearerDefaults.AuthenticationScheme,
            new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Name = JwtBearerDefaults.AuthenticationScheme,
                Scheme = JwtBearerDefaults.AuthenticationScheme,
                BearerFormat = "JWT"
            });
        document.Security ??= [];
        document.Security.Add(new OpenApiSecurityRequirement { [schemaReference] = [] });
        return Task.CompletedTask;
    });

    options.AddOperationTransformer((operation, context, _) =>
    {
        if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAuthorizeData>()
            .Any())
        {
            operation.Security = [new() { { schemaReference, [] } }];
            operation.Responses ??= new OpenApiResponses();
            operation.Responses.Add("401", new OpenApiResponse { Description = "Unauthorized" });

            if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAuthorizeData>()
                .Any(x => x.Roles?.Length != 0))
            {
                operation.Responses.TryAdd("403", new OpenApiResponse { Description = "Forbidden" });
            }
        }

        return Task.CompletedTask;
    });

    // The generator marks [AsParameters] query arrays (e.g. GET /users ?Id=1&Id=2) as required even
    // when nullable, but minimal API binds an absent repeated query value to an empty/null array.
    options.AddOperationTransformer(static (operation, _, _) =>
    {
        foreach (OpenApiParameter parameter in (operation.Parameters ?? []).OfType<OpenApiParameter>())
        {
            if (parameter is { In: ParameterLocation.Query, Required: true }
                && parameter.Schema?.Type?.HasFlag(JsonSchemaType.Array) == true)
            {
                parameter.Required = false;
            }
        }

        return Task.CompletedTask;
    });
}
