using System.Globalization;
using Microsoft.Extensions.Primitives;

namespace Klinkby.Booqr.Api.Filters;

/// <summary>
///     Read If-None-Match header for GET requests, If-Match for PUT, PATCH, MERGE requests
///     and store in IETagProvider scoped service.
///     Checks controller response for ETag and respond Not-Modified if there's a match.
/// </summary>
internal sealed class RequestMetadataEndPointFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        HttpContext httpContext = context.HttpContext;
        DateTime? version = GetVersion(httpContext);

        var response = await next(context);
        if (response is null)
        {
            httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
            return null;
        }

        Timestamped? timestamped = response as Timestamped
                                   ?? ((response as INestedHttpResult)?.Result as IValueHttpResult)?.Value as Timestamped;
        if (timestamped is null)
            return response;
        return TrySetETagResponse(httpContext.Response, timestamped, version) ? null : response;
    }

    private static DateTime? GetVersion(HttpContext httpContext)
    {
        HttpRequest httpRequest = httpContext.Request;
        StringValues headerValue = httpRequest.Method switch
        {
            "GET" => httpRequest.Headers.IfNoneMatch,
            "PUT" or "PATCH" or "MERGE" => httpRequest.Headers.IfMatch,
            _ => default
        };

        // https://ercanerdogan.medium.com/using-scoped-services-in-middleware-pitfalls-solutions-and-testing-in-asp-net-core-b79871ea0999
        var etagProvider = (RequestMetadata)httpContext.RequestServices.GetRequiredService<IRequestMetadata>();
        etagProvider.TraceId = httpContext.TraceIdentifier;

        DateTime? version = long.TryParse(headerValue, CultureInfo.InvariantCulture, out var ticks)
            ? new DateTime(ticks, DateTimeKind.Utc)
            : null;
        etagProvider.Version = version;
        return version;
    }

    private static bool TrySetETagResponse(HttpResponse httpResponse, Timestamped timestamped, DateTime? version)
    {
        DateTime etagValue = timestamped.Modified;
        if (etagValue == version)
        {
            httpResponse.StatusCode = StatusCodes.Status304NotModified;
            return true;
        }

        httpResponse.Headers.Append("ETag", timestamped.ETag);
        return false;
    }
}
