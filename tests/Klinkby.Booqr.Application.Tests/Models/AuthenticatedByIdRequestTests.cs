using Klinkby.Booqr.Application.Models;

namespace Klinkby.Booqr.Application.Tests.Models;

public class AuthenticatedByIdRequestTests
{
    [Theory]
    [ApplicationAutoData]
    public void GIVEN_Int_WHEN_ImplicitlyConverted_THEN_IdIsSet(int id)
    {
        AuthenticatedByIdRequest request = id;

        Assert.Equal(id, request.Id);
    }

    [Theory]
    [ApplicationAutoData]
    public void GIVEN_Int_WHEN_FromInt32_THEN_EqualsImplicitConversion(int id)
    {
        AuthenticatedByIdRequest implicitRequest = id;

        AuthenticatedByIdRequest request = AuthenticatedByIdRequest.FromInt32(id);

        Assert.Equal(implicitRequest, request);
    }
}
