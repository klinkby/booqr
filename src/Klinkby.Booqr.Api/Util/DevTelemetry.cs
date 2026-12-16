#if DEBUG
using System.Diagnostics.CodeAnalysis;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Klinkby.Booqr.Api.Util;

/// <summary>
///     OTLP export for local development under the Aspire AppHost. Compiled in Debug only, so none of it
///     reaches the production image, and inert unless an OTLP endpoint is configured.
/// </summary>
[ExcludeFromCodeCoverage]
internal static class DevTelemetry
{
    internal static void AddDevTelemetry(this WebApplicationBuilder builder)
    {
        if (string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            return;
        }

        // For signed links the query string is a bearer credential: keep it out of the request spans
        // (url.query) here, and out of the request log lines below.
        AppContext.SetSwitch("Microsoft.AspNetCore.Hosting.SuppressActivityUrlQuery", true);

        builder.Logging
            .AddOpenTelemetry(static options =>
            {
                options.IncludeFormattedMessage = true;
                options.IncludeScopes = true;
            })
            // The request-line filters in nlog.config do not apply to this provider.
            .AddFilter<OpenTelemetryLoggerProvider>("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

        // The framework and Npgsql emit these natively, so no instrumentation packages are needed.
        builder.Services.AddOpenTelemetry()
            .WithTracing(static tracing => tracing
                .AddSource("Microsoft.AspNetCore", "System.Net.Http", "Npgsql"))
            .WithMetrics(static metrics => metrics
                .AddMeter(
                    "Microsoft.AspNetCore.Hosting",
                    "Microsoft.AspNetCore.Server.Kestrel",
                    "System.Net.Http",
                    "System.Runtime",
                    "Npgsql"))
            .UseOtlpExporter();
    }
}
#endif
