using System.Globalization;
using System.Net.Mime;
using Klinkby.Booqr.Application.Commands.CalendarFeeds;
using Klinkby.Booqr.Application.Commands.Employees;
using Klinkby.Booqr.Application.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace Klinkby.Booqr.Api;

internal static class Routing
{
    private const string BaseUrl = "/api";
    private const string IdRoutePattern = "{id:int}";
    private const string BookingIdRoutePattern = "{bookingId:int}";

    internal static void MapApiRoutes(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder baseRoute = app
            .MapGroup(BaseUrl)
            .AddEndpointFilter<RequestMetadataEndPointFilter>()
            .AddEndpointFilter<AuthenticatedRequestEndPointFilter>()
            .AddEndpointFilter<TenantRequiredEndPointFilter>();
        MapOpenApi(baseRoute);
        MapTenant(baseRoute);
        MapActivities(baseRoute);
        MapAuth(baseRoute);
        MapBookings(baseRoute);
        MapCalendarFeeds(baseRoute);
        MapEmployees(baseRoute);
        MapLocations(baseRoute);
        MapServices(baseRoute);
        MapStatistics(baseRoute);
        MapTakeout(baseRoute);
        MapUsers(baseRoute);
        MapVacancies(baseRoute);
    }

    private const string TakeoutSchemaContentType = "application/schema+json";

    private static void MapOpenApi(RouteGroupBuilder baseRoute)
    {
        const string filename = "v1.json";
        baseRoute.MapGet(filename,
                static (HttpContext context, IWebHostEnvironment env, CancellationToken cancellation) =>
                    SendStaticJson(context, env, filename, MediaTypeNames.Application.Json, cancellation))
            .ExcludeFromDescription()
            .WithMetadata(new TenantOptionalAttribute());

        // Takeout document JSON Schema (the $schema target of exported takeout documents).
        const string takeoutSchemaFilename = "takeout-v1.schema.json";
        baseRoute.MapGet(takeoutSchemaFilename,
                static (HttpContext context, IWebHostEnvironment env, CancellationToken cancellation) =>
                    SendStaticJson(context, env, takeoutSchemaFilename, TakeoutSchemaContentType, cancellation))
            .ExcludeFromDescription()
            .WithMetadata(new TenantOptionalAttribute());
    }

    /// <summary>
    ///     Serves a file from the <c>openapi</c> content folder. Callers pass only hardcoded filenames
    ///     (never client input), so no user-controlled path reaches <see cref="Path.Combine(string, string)" />.
    /// </summary>
    private static Task SendStaticJson(HttpContext context, IWebHostEnvironment env, string filename,
        string contentType, CancellationToken cancellation)
    {
        HttpResponse response = context.Response;
        response.ContentType = contentType;
        response.Headers.CacheControl = "public, max-age=86400";
        return response.SendFileAsync(Path.Combine(env.ContentRootPath, "openapi", filename), cancellation);
    }

    /// <summary>
    ///     Anonymous <c>GET /api/my-tenant</c>: resolves the tenant from <see cref="HttpRequest.Host" />
    ///     via <see cref="ITenantRepository" /> (the same slug-extraction rules the tenant-resolution
    ///     middleware applies) and returns public branding, or <c>404 tenant-not-found</c> for an
    ///     unknown, deleted, malformed, reserved, or apex host. Never a redirect — the SPA handles
    ///     that (docs/1-design.md §3 "Frontend contract"). Re-resolves independently (rather than
    ///     reading the already-populated <see cref="ITenantContext" />) so this endpoint has a
    ///     single, explicit source of truth for its own contract and stays correct even if the
    ///     tenant-required filter's opt-out ever changes.
    /// </summary>
    private static void MapTenant(RouteGroupBuilder baseRoute)
    {
        baseRoute.MapGet("my-tenant",
                static async Task<Results<Ok<TenantResponse>, ProblemHttpResult>> (
                    HttpContext context,
                    [FromServices] ITenantRepository tenantRepository,
                    [FromServices] IOptions<TenancySettings> tenancyOptions,
                    CancellationToken cancellation) =>
                {
                    TenancySettings settings = tenancyOptions.Value;
                    var slug = Util.ApplicationBuilderExtensions.ExtractTenantSlug(
                        context.Request.Host.Host, settings.BaseDomain, settings.ReservedSubdomains);

                    Tenant? tenant = slug is null ? null : await tenantRepository.GetBySlug(slug, cancellation);
                    context.SetPrivateCache();
                    return tenant is null
                        ? TenantProblems.NotFound()
                        : TypedResults.Ok(new TenantResponse(tenant.DisplayName, tenant.Slug));
                })
            .WithMetadata(new TenantOptionalAttribute())
            .WithTags("Tenant")
            .WithDescription("Tenant")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("getTenant")
            .WithSummary("Resolve the current tenant's public branding");
    }

    private static void MapActivities(IEndpointRouteBuilder app)
    {
        const string resourceName = "activities";

        RouteGroupBuilder group = app
            .MapGroup(resourceName)
            .WithTags(nameof(Activity))
            .WithDescription(nameof(Activity));

        // The audit log exposes every user's actions in the tenant, so it is admin-only.
        group.MapGet("",
                static (GetActivityCollectionCommand command,
                        [AsParameters] GetActivitiesRequest request,
                        CancellationToken cancellation) =>
                    command.Execute(request, cancellation).ToOk())
            .RequireAuthorization(UserRole.Admin)
            .ProducesValidationProblem()
            .WithName("getActivities")
            .WithSummary("List activities (admin only)");
    }

    private static void MapAuth(IEndpointRouteBuilder app)
    {
        const string resourceName = "auth";

        RouteGroupBuilder group = app
            .MapGroup(resourceName)
            .WithTags("Authentication")
            .WithDescription("Authentication");

        group.MapPost("/login",
                static (LoginCommand command, [FromBody] LoginRequest request, HttpContext context,
                    CancellationToken cancellation) => command
                    .Execute(request.WithRefreshToken(context), cancellation)
                    .ToOk(x => x.AddRefreshTokenCookie(context)))
            .WithMetadata(new TenantOptionalAttribute())
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithName("login")
            .WithSummary("Sign in");

        group.MapPost("/refresh",
                static (RefreshCommand command, HttpContext context, CancellationToken cancellation) => command
                    .Execute(new RefreshRequest().WithRefreshToken(context), cancellation)
                    .ToOk(x => x.AddRefreshTokenCookie(context)))
            .WithMetadata(new TenantOptionalAttribute())
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithName("refresh")
            .WithSummary("Refresh auth token");

        group.MapPost("/logout",
                static (LogoutCommand command, HttpContext context, CancellationToken cancellation) => command
                    .Execute(new LogoutRequest().WithRefreshToken(context), cancellation)
                    .ToOk(x => x.DeleteRefreshTokenCookie(context)))
            .WithMetadata(new TenantOptionalAttribute())
            .WithName("logout")
            .WithSummary("Log out");
    }

    private static void MapBookings(IEndpointRouteBuilder app)
    {
        const string resourceName = "bookings";

        RouteGroupBuilder group = app
            .MapGroup(resourceName)
            .WithTags(nameof(Booking))
            .WithDescription(nameof(Booking));

        group.MapGet(IdRoutePattern,
                static (GetBookingByIdCommand command,
                    [AsParameters] AuthenticatedByIdRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToOk())
            .RequireAuthorization(UserRole.Customer)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .WithName("getBookingById")
            .WithSummary("Get a single booking");

        group.MapPost("",
                static (AddBookingCommand command,
                    [FromBody] AddBookingRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToCreated(resourceName))
            .RequireAuthorization(UserRole.Customer)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status201Created)
            .WithName("addBooking")
            .WithSummary("Add a booking");

        // group.MapPut(IdRoutePattern,
        //         static (UpdateLocationCommand command,
        //                 int id,
        //                 [FromBody] UpdateLocationRequest request,
        //                 CancellationToken cancellation) =>
        //             command.NoContent(request with { Id = id }, user, cancellation))
        //     .RequireAuthorization(UserRole.Admin)
        //     .WithName("").WithSummary("Update a location");

        group.MapDelete(IdRoutePattern,
                static (DeleteBookingCommand command,
                    [AsParameters] AuthenticatedByIdRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToNoContent())
            .RequireAuthorization(UserRole.Customer)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("deleteBooking")
            .WithSummary("Delete a booking");
    }

    /// <summary>
    ///     Anonymous signed-link feed for calendar apps, which cannot send a JWT. Authorization is the
    ///     signed query string itself; every link failure is a uniform 404 (see <see cref="GetCalendarFeedCommand" />).
    /// </summary>
    private static void MapCalendarFeeds(RouteGroupBuilder baseRoute)
    {
        baseRoute.MapGet("calendar-feed.ics",
                static (GetCalendarFeedCommand command,
                        HttpContext context,
                        CancellationToken cancellation) => command
                    .Execute(new GetCalendarFeedRequest(context.Request.QueryString.Value ?? "",
                            context.Request.Host.Host),
                        cancellation)
                    .ToCalendar(context))
            .WithTags("CalendarFeed")
            .WithDescription("CalendarFeed")
            .Produces(StatusCodes.Status200OK, contentType: "text/calendar")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("getCalendarFeed")
            .WithSummary("Get a calendar feed (iCalendar) via a signed link");
    }

    private static void MapEmployees(IEndpointRouteBuilder app)
    {
        const string resourceName = "employees";

        RouteGroupBuilder group = app
            .MapGroup(resourceName)
            .WithTags(nameof(Employee))
            .WithDescription(nameof(Employee));

        group.MapGet("",
                static (GetEmployeeCollectionCommand command,
                        CancellationToken cancellation) =>
                    command.Execute(new PageQuery(), cancellation).ToOk())
            .WithName("getEmployees")
            .WithSummary("List employees");
    }

    private static void MapLocations(IEndpointRouteBuilder app)
    {
        const string resourceName = "locations";

        RouteGroupBuilder group = app
            .MapGroup(resourceName)
            .WithTags(nameof(Location))
            .WithDescription(nameof(Location));

        group.MapGet("",
                static (GetLocationCollectionCommand command,
                        [AsParameters] PageQuery request,
                        CancellationToken cancellation) =>
                    command.Execute(request, cancellation).ToOk())
            .WithName("getLocations")
            .WithSummary("List locations");

        group.MapGet(IdRoutePattern,
                static (GetLocationByIdCommand command,
                        [AsParameters] ByIdRequest request,
                        CancellationToken cancellation) =>
                    command.Execute(request, cancellation).ToOk())
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("getLocationById")
            .WithSummary("Get a single location");

        group.MapPost("",
                static (AddLocationCommand command,
                    [FromBody] AddLocationRequest request, CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToCreated(resourceName))
            .RequireAuthorization(UserRole.Admin)
            .ProducesValidationProblem()
            .WithName("addLocation")
            .WithSummary("Add a location");

        group.MapPut(IdRoutePattern,
                static (UpdateLocationCommand command,
                    int id,
                    [FromBody] UpdateLocationRequest request, CancellationToken cancellation) => command
                    .Execute(request with { Id = id }, cancellation)
                    .ToNoContent())
            .RequireAuthorization(UserRole.Admin)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .WithName("updateLocation")
            .WithSummary("Update a location");

        group.MapDelete(IdRoutePattern,
                static (DeleteLocationCommand command,
                    [AsParameters] AuthenticatedByIdRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToNoContent())
            .RequireAuthorization(UserRole.Admin)
            .ProducesValidationProblem()
            .WithName("deleteLocation")
            .WithSummary("Delete a location");
    }

    private static void MapServices(IEndpointRouteBuilder app)
    {
        const string resourceName = "services";

        RouteGroupBuilder group = app
            .MapGroup(resourceName)
            .WithTags(nameof(Service))
            .WithDescription(nameof(Service));

        group.MapGet("",
                static (GetServiceCollectionCommand command,
                    [AsParameters] PageQuery request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToOk())
            .WithName("getServices")
            .WithSummary("List services");

        group.MapGet(IdRoutePattern,
                static (GetServiceByIdCommand command,
                    [AsParameters] ByIdRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToOk())
            .ProducesValidationProblem()
            .WithName("getServiceById")
            .WithSummary("Get a single service");

        group.MapPost("",
                static (AddServiceCommand command,
                    [FromBody] AddServiceRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToCreated(resourceName))
            .RequireAuthorization(UserRole.Admin)
            .ProducesValidationProblem()
            .WithName("addService")
            .WithSummary("Add a service");

        group.MapPut(IdRoutePattern,
                static (UpdateServiceCommand command,
                    int id,
                    [FromBody] UpdateServiceRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request with { Id = id }, cancellation)
                    .ToNoContent())
            .RequireAuthorization(UserRole.Admin)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .WithName("updateService")
            .WithSummary("Update a service");

        group.MapDelete(IdRoutePattern,
                static (DeleteServiceCommand command,
                    [AsParameters] AuthenticatedByIdRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToNoContent())
            .RequireAuthorization(UserRole.Admin)
            .ProducesValidationProblem()
            .WithName("deleteService")
            .WithSummary("Delete a service");
    }

    private static void MapStatistics(IEndpointRouteBuilder app)
    {
        const string resourceName = "statistics";

        RouteGroupBuilder group = app
            .MapGroup(resourceName)
            .WithTags("Statistics")
            .WithDescription("Statistics");

        group.MapGet("today",
                static (GetTodayStatisticsCommand command,
                    CancellationToken cancellation) => command
                    .Execute(new GetTodayStatisticsRequest(), cancellation)
                    .ToOk())
            .RequireAuthorization(UserRole.Employee)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("getTodayStatistics")
            .WithSummary("Count bookings and contacts created today (staff only)");

        // The overview compares employees, so it is admin-only, enforced server-side.
        group.MapGet("overview",
                static (GetOverviewStatisticsCommand command,
                    HttpContext context,
                    CancellationToken cancellation) =>
                {
                    context.SetNoStore();
                    return command
                        .Execute(new GetOverviewStatisticsRequest(), cancellation)
                        .ToOk();
                })
            .RequireAuthorization(UserRole.Admin)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("getOverviewStatistics")
            .WithSummary("Key business figures for the admin overview page (admin only)");
    }

    private static void MapTakeout(IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app
            .MapGroup("takeout")
            .WithTags("DataTakeout")
            .WithDescription("Takeout");

        // Exports take no client input: Scope is fixed by the route. The request is therefore built here
        // rather than bound, so nothing leaks into the OpenAPI contract. Because it is not a bound argument,
        // AuthenticatedRequestEndPointFilter cannot inject User/TenantId into it, so they are set
        // explicitly (the filter's claim-vs-host tenant guard still runs on the group).
        group.MapGet("",
                static (ExportTakeoutCommand command,
                        ClaimsPrincipal user,
                        [FromServices] ITenantContext tenant,
                        HttpContext context,
                        CancellationToken cancellation) => command
                    .Execute(
                        new ExportTakeoutRequest(TakeoutScope.TenantWorkspace) { User = user, TenantId = tenant.TenantId },
                        cancellation)
                    .ToOk(x => x.AddTakeoutHeaders(context)))
            .RequireAuthorization(UserRole.Admin)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("exportTenantTakeout")
            .WithSummary("Export the tenant workspace (admin only)");

        group.MapGet("me",
                static (ExportTakeoutCommand command,
                        ClaimsPrincipal user,
                        [FromServices] ITenantContext tenant,
                        HttpContext context,
                        CancellationToken cancellation) => command
                    .Execute(
                        new ExportTakeoutRequest(TakeoutScope.CustomerGdpr) { User = user, TenantId = tenant.TenantId },
                        cancellation)
                    .ToOk(x => x.AddTakeoutHeaders(context)))
            .RequireAuthorization(UserRole.Customer)
            .WithName("exportMyTakeout")
            .WithSummary("Export my own data (GDPR portability)");

        // Body is the raw TakeoutDocument (not wrapped). ImportTakeoutRequest is bound via [AsParameters]
        // so AuthenticatedRequestEndPointFilter can inject the user into it; Document binds from the body
        // and DryRun from the query string.
        group.MapPost("",
                static (ImportTakeoutCommand command,
                        [AsParameters] ImportTakeoutRequest request,
                        CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToOk())
            .RequireAuthorization(UserRole.Admin)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("importTakeout")
            .WithSummary("Import a tenant workspace takeout document (admin only)");
    }

    private static void MapUsers(IEndpointRouteBuilder app)
    {
        const string resourceName = "users";

        RouteGroupBuilder group = app
            .MapGroup(resourceName)
            .WithTags(nameof(User))
            .WithDescription(nameof(User));

        group.MapPost("/reset-password",
                static (ResetPasswordCommand command, [FromBody] ResetPasswordRequest request, HttpContext context,
                    CancellationToken cancellation) => command
                    .Execute(request with { Authority = context.GetContextAuthority() }, cancellation)
                    .ToNoContent())
            .ProducesValidationProblem()
            .WithName("resetPassword")
            .WithSummary("Reset password");

        group.MapPost("/change-password",
                static (ChangePasswordCommand command,
                    [FromBody] ChangePasswordRequest request,
                    HttpContext context,
                    CancellationToken cancellation) => command
                    .Execute(request with { QueryString = context.Request.QueryString.Value ?? "" }, cancellation)
                    .ToNoContent())
            .RequireRateLimiting(RateLimitPolicies.ChangePassword)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithName("changePassword")
            .WithSummary("Change password");

        // [AsParameters] would also bind a query-string "authority" into the init-only Authority property,
        // so it is always overwritten here with the host-derived value.
        group.MapGet($"{IdRoutePattern}/calendar-feed-link",
                static (GetCalendarFeedLinkCommand command,
                    [AsParameters] GetCalendarFeedLinkRequest request,
                    HttpContext context,
                    CancellationToken cancellation) => command
                    .Execute(request with { Authority = context.GetContextAuthority() }, cancellation)
                    .ToOk(x =>
                    {
                        context.SetNoStore();
                        return x;
                    }))
            .RequireAuthorization(UserRole.Customer)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("getCalendarFeedLink")
            .WithSummary("Get my signed calendar feed (iCalendar) link");

        group.MapGet($"{IdRoutePattern}/my-bookings",
                static (GetMyBookingsCommand command,
                    [AsParameters] GetMyBookingsRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToOk(x => new CollectionResponse<MyBooking>(x)))
            .RequireAuthorization(UserRole.Customer)
            .ProducesValidationProblem()
            .WithName("getMyBookings")
            .WithSummary("List my bookings");

        group.MapGet($"{IdRoutePattern}/my-bookings/{BookingIdRoutePattern}",
                static (GetMyBookingByIdCommand command,
                    [AsParameters] GetMyBookingByIdRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToOk())
            .RequireAuthorization(UserRole.Customer)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .WithName("getMyBookingById")
            .WithSummary("Get a single my booking item");

        group.MapGet("",
                static (GetUserCollectionCommand command,
                    [AsParameters] GetUserCollectionRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToOk(x => new CollectionResponse<User>(x)))
            .RequireAuthorization(UserRole.Customer)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("getUsers")
            .WithSummary("List users");

        group.MapGet(IdRoutePattern,
                static (GetUserByIdCommand command,
                    [AsParameters] GetUserByIdRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToOk())
            .RequireAuthorization(UserRole.Customer)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("getUserById")
            .WithSummary("Get a single user");

        group.MapPost("",
                static (SignUpCommand command,
                    [FromBody] SignUpRequest request,
                    HttpContext context,
                    CancellationToken cancellation) => command
                    .Execute(request with { Authority = context.GetContextAuthority() }, cancellation)
                    .ToNoContent())
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("addUser")
            .WithSummary("Sign up for a user account");

        group.MapPut(IdRoutePattern,
                static (UpdateUserProfileCommand command,
                    int id,
                    [FromBody] UpdateUserProfileRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request with { Id = id }, cancellation)
                    .ToNoContent())
            .RequireAuthorization(UserRole.Customer)
            .ProducesValidationProblem()
            .WithName("updateUser")
            .WithSummary("Update a user");

        group.MapPut($"{IdRoutePattern}/role",
                static (ChangeUserRoleCommand command,
                    int id,
                    [FromBody] ChangeUserRoleRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request with { Id = id }, cancellation)
                    .ToNoContent())
            .RequireAuthorization(UserRole.Admin)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .WithName("changeUserRole")
            .WithSummary("Change a user's role (admin only)");

        group.MapDelete(IdRoutePattern,
                static (DeleteUserCommand command,
                    [AsParameters] AuthenticatedByIdRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToNoContent())
            .RequireAuthorization(UserRole.Admin)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("deleteUser")
            .WithSummary("Delete a user");
    }

    private static void MapVacancies(IEndpointRouteBuilder app)
    {
        const string resourceName = "vacancies";

        RouteGroupBuilder group = app
            .MapGroup(resourceName)
            .WithTags("Vacancy")
            .WithDescription("Vacancy");

        group.MapGet("",
                static (GetVacancyCollectionCommand command,
                        [AsParameters] GetVacanciesRequest request,
                        CancellationToken cancellation) =>
                    command.Execute(request, cancellation).ToOk())
            .WithName("getVacancies")
            .WithSummary("List vacancies");

        group.MapGet(IdRoutePattern,
                static (GetVacancyByIdCommand command,
                        [AsParameters] ByIdRequest request,
                        CancellationToken cancellation) =>
                    command.Execute(request, cancellation).ToOk())
            .WithName("getVacancyById")
            .WithSummary("Get a single vacancy");

        group.MapPost("",
                static (AddVacancyCommand command,
                    [FromBody] AddVacancyRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToCreated(resourceName))
            .RequireAuthorization(UserRole.Employee)
            .WithName("addVacancy")
            .WithSummary("Add a vacancy");

        // group.MapPut("{id:int}",
        //         static (UpdateVacancyCommand command,
        //                 int id,
        //                 [FromBody] UpdateVacancyRequest request,
        //                 CancellationToken cancellation) =>
        //             command.NoContent(request with { Id = id }, user, cancellation))
        //     .RequireAuthorization(UserRole.Employee)
        //     .WithName().WithSummary("Update a vacancy");
        //
        group.MapDelete(IdRoutePattern,
                static (DeleteVacancyCommand command,
                    [AsParameters] AuthenticatedByIdRequest request,
                    CancellationToken cancellation) => command
                    .Execute(request, cancellation)
                    .ToNoContent())
            .RequireAuthorization(UserRole.Employee)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("deleteVacancy")
            .WithSummary("Delete a vacancy");
    }
}

file static class ResultMapperExtensions
{

    private static CookieOptions CreateRefreshTokenCookieOptions(DateTimeOffset? expires = null)
    {
        return new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/api/auth",
            Expires = expires
        };
    }

    internal static bool DeleteRefreshTokenCookie(this bool result, HttpContext context)
    {
        context.Response.Cookies.Delete(CommandExtensions.RefreshTokenCookieName, CreateRefreshTokenCookieOptions());
        return result;
    }

    internal static OAuthTokenResponse AddRefreshTokenCookie(this OAuthTokenResponse response, HttpContext context)
    {
        context.Response.Cookies.Append(CommandExtensions.RefreshTokenCookieName, response.RefreshToken!,
            CreateRefreshTokenCookieOptions(new DateTimeOffset(response.RefreshTokenExpiration)));
        context.Response.Headers.CacheControl = "no-store";
        return response with { RefreshToken = string.Empty };
    }

    internal static TakeoutDocument AddTakeoutHeaders(this TakeoutDocument document, HttpContext context)
    {
        var date = document.ExportedAt.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.ContentDisposition =
            $"attachment; filename=\"booqr-takeout-{SanitizeSlug(document.TenantSlug)}-{date}.json\"";
        return document;
    }

    /// <summary>Restricts a slug to [a-z0-9-] so it is safe inside a quoted Content-Disposition filename.</summary>
    private static string SanitizeSlug(string slug)
    {
        var sanitized = string.Concat(slug.Where(static c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'));
        return sanitized.Length == 0 ? "tenant" : sanitized;
    }
}
