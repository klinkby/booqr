using System.Diagnostics.CodeAnalysis;

namespace Klinkby.Booqr.Application.Commands.Services;

public record AddServiceRequest(
    [property: Required]
    [property: StringLength(0xff)]
    string Name,
    TimeSpan Duration,
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "Performance")]
    int[]? Employees,
    [property: StringLength(2000)]
    string? Description = null
) : AuthenticatedRequest;

public sealed class AddServiceCommand(
    IServiceRepository services,
    IEmployeeServiceRepository employeeServiceRepository,
    ITransaction transaction,
    IActivityRecorder activityRecorder,
    ILogger<AddServiceCommand> logger)
    : AddCommand<AddServiceRequest, Service>(services, activityRecorder, logger)
{
    public override async Task<Result<int>> Execute(AddServiceRequest query, CancellationToken cancellation = default)
    {
        await transaction.Begin(cancellation);
        try
        {
            var newId = await AddItem(query, cancellation);
            if (query.Employees != null)
            {
                await employeeServiceRepository.Assign(newId, query.Employees, cancellation);
            }

            await transaction.Commit(cancellation);
            return newId;
        }
        catch
        {
            await transaction.Rollback(cancellation);
            throw;
        }
    }

    protected override Service Map(AddServiceRequest query) =>
        new(query.Name, query.Duration, [], query.Description);
}
