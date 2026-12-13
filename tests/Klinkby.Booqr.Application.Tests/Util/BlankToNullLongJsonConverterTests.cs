using System.Text.Json;
using System.Text.Json.Serialization;
using Klinkby.Booqr.Application.Util;

namespace Klinkby.Booqr.Application.Tests.Util;

public class BlankToNullLongJsonConverterTests
{
    private sealed record Dto([property: JsonConverter(typeof(BlankToNullLongJsonConverter))] long? Phone);

    [Theory]
    [AutoData]
    public void GIVEN_NumericString_WHEN_Read_THEN_ReturnsParsedNumber(uint value)
    {
        Dto? actual = JsonSerializer.Deserialize<Dto>($"{{\"Phone\":\"{value}\"}}");

        Assert.Equal((long)value, actual?.Phone);
    }

    [Theory]
    [AutoData]
    public void GIVEN_JsonNumber_WHEN_Read_THEN_ReturnsNumber(uint value)
    {
        Dto? actual = JsonSerializer.Deserialize<Dto>($"{{\"Phone\":{value}}}");

        Assert.Equal((long)value, actual?.Phone);
    }

    [Theory]
    [InlineData("{\"Phone\":\"\"}")]
    [InlineData("{\"Phone\":\"   \"}")]
    [InlineData("{\"Phone\":null}")]
    public void GIVEN_BlankOrNullValue_WHEN_Read_THEN_ReturnsNull(string json)
    {
        Dto? actual = JsonSerializer.Deserialize<Dto>(json);

        Assert.NotNull(actual);
        Assert.Null(actual.Phone);
    }

    [Theory]
    [InlineData("{\"Phone\":\"abc\"}")]
    [InlineData("{\"Phone\":\"12-34\"}")]
    public void GIVEN_NonNumericString_WHEN_Read_THEN_ThrowsJsonException(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dto>(json));
    }

    [Theory]
    [AutoData]
    public void GIVEN_Number_WHEN_Written_THEN_WritesJsonNumber(uint value)
    {
        string json = JsonSerializer.Serialize(new Dto(value));

        Assert.Equal($"{{\"Phone\":{value}}}", json);
    }

    [Fact]
    public void GIVEN_Null_WHEN_Written_THEN_WritesJsonNull()
    {
        string json = JsonSerializer.Serialize(new Dto(null));

        Assert.Equal("{\"Phone\":null}", json);
    }
}
