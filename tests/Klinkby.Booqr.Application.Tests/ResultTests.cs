namespace Klinkby.Booqr.Application.Tests;

public class ResultTests
{
    [Theory]
    [ApplicationAutoData]
    public void GIVEN_SameSuccessValue_WHEN_Compared_THEN_EqualWithSameHashCode(int value)
    {
        Result<int> left = value;
        Result<int> right = value;

        Assert.True(left == right);
        Assert.False(left != right);
        Assert.True(left.Equals((object)right));
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    [Theory]
    [ApplicationAutoData]
    public void GIVEN_SuccessAndFault_WHEN_Compared_THEN_NotEqual(int value)
    {
        Result<int> success = value;
        Result<int> fault = Problem.NotFound;

        Assert.True(success != fault);
        Assert.False(success.Equals((object)fault));
        Assert.NotEqual(success.GetHashCode(), fault.GetHashCode());
    }

    [Fact]
    public void GIVEN_DefaultResult_WHEN_GetHashCode_THEN_Zero()
    {
        Result<int> result = default;

        Assert.Equal(0, result.GetHashCode());
    }
}
