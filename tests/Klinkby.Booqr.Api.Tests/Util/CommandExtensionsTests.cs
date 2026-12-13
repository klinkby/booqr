using AutoFixture.Xunit3;
using Klinkby.Booqr.Api.Models;
using Klinkby.Booqr.Api.Util;
using Klinkby.Booqr.Application;
using Klinkby.Booqr.Core;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Klinkby.Booqr.Api.Tests.Util;

public class CommandExtensionsTests
{
    [Fact]
    public async Task GIVEN_SuccessfulList_WHEN_ToOk_THEN_ReturnsOkWithCollectionResponse()
    {
        List<Timestamped> items = [new Timestamped(), new Timestamped()];
        Task<List<Timestamped>> command = Task.FromResult(items);

        var actual = await command.ToOk();

        Ok<CollectionResponse<Timestamped>> ok = Assert.IsType<Ok<CollectionResponse<Timestamped>>>(actual.Result);
        Assert.Same(items, ok.Value?.Items);
    }

    [Theory]
    [AutoData]
    public async Task GIVEN_SuccessfulCreate_WHEN_ToCreated_THEN_ReturnsCreatedWithLocation(int id)
    {
        Task<Result<int>> command = Task.FromResult<Result<int>>(id);

        var actual = await command.ToCreated("bookings");

        Created<CreatedResponse> created = Assert.IsType<Created<CreatedResponse>>(actual.Result);
        Assert.Equal($"bookings/{id}", created.Location);
        Assert.Equal(id, created.Value.Id);
    }

    [Fact]
    public async Task GIVEN_FailedCreate_WHEN_ToCreated_THEN_ReturnsProblem()
    {
        Task<Result<int>> command = Task.FromResult<Result<int>>(Problem.NotFound);

        var actual = await command.ToCreated("bookings");

        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(actual.Result);
        Assert.Equal(Problem.NotFound.HttpStatusCode, problem.ProblemDetails.Status);
    }

    [Fact]
    public async Task GIVEN_SuccessfulDelete_WHEN_ToNoContent_THEN_ReturnsNoContent()
    {
        Task<Result<bool>> command = Task.FromResult<Result<bool>>(true);

        var actual = await command.ToNoContent();

        Assert.IsType<NoContent>(actual.Result);
    }
}
