using System.Text.Json;
using Klinkby.Booqr.Api.Util;
using Klinkby.Booqr.Core;

namespace Klinkby.Booqr.Api.Tests;

public class OverviewSerializationTests
{
    private static readonly JsonSerializerOptions WebOptions =
        new(JsonSerializerDefaults.Web) { TypeInfoResolver = AppJsonSerializerContext.Default };

    [Fact]
    public void GIVEN_WeekOverview_WHEN_Serialize_THEN_WeekStartIsADate()
    {
        var week = new WeekOverview(new DateOnly(2026, 12, 28), 31, 12, 1860, 420);

        var json = JsonSerializer.Serialize(week, WebOptions);

        Assert.Contains("\"weekStart\":\"2026-12-28\"", json, StringComparison.Ordinal);
    }
}
