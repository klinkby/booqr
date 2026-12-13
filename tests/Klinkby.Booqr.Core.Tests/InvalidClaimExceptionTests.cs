using Klinkby.Booqr.Core.Exceptions;
using AutoFixture.Xunit3;

namespace Klinkby.Booqr.Tests;

public class InvalidClaimExceptionTests
{
    [Fact]
    public void GIVEN_NoArguments_WHEN_Constructed_THEN_IsInvalidOperationWithDefaultMessage()
    {
        var ex = new InvalidClaimException();

        Assert.IsAssignableFrom<InvalidOperationException>(ex);
        Assert.Null(ex.InnerException);
        Assert.False(string.IsNullOrEmpty(ex.Message));
    }

    [Theory]
    [AutoData]
    public void GIVEN_Message_WHEN_Constructed_THEN_MessageIsSet(string message)
    {
        var ex = new InvalidClaimException(message);

        Assert.Equal(message, ex.Message);
        Assert.Null(ex.InnerException);
    }

    [Theory]
    [AutoData]
    public void GIVEN_MessageAndInner_WHEN_Constructed_THEN_BothAreSet(string message, FormatException inner)
    {
        var ex = new InvalidClaimException(message, inner);

        Assert.Equal(message, ex.Message);
        Assert.Same(inner, ex.InnerException);
    }
}
