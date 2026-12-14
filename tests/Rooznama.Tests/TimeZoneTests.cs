using Rooznama.Services;
using Xunit;

namespace Rooznama.Tests;

public sealed class TimeZoneTests
{
    [Fact]
    public void An_id_in_either_form_finds_the_same_zone()
    {
        var iana = TimeZones.Find("Asia/Tehran");
        var windows = TimeZones.Find("Iran Standard Time");
        Assert.NotNull(iana);
        Assert.Equal(iana!.BaseUtcOffset, windows!.BaseUtcOffset);
        Assert.Equal("Asia/Tehran", TimeZones.ToIana("Iran Standard Time"));
        Assert.Equal("Asia/Tehran", TimeZones.ToIana("Asia/Tehran"));
        Assert.Null(TimeZones.Find("Mars/Olympus"));
        Assert.Null(TimeZones.Find(""));
    }

    [Fact]
    public void A_time_moves_between_zones()
    {
        var tehran = TimeZones.Find("Asia/Tehran")!;
        var utc = TimeZoneInfo.Utc;
        Assert.Equal(new DateTime(2026, 12, 8, 6, 30, 0), TimeZones.Convert(new DateTime(2026, 12, 8, 10, 0, 0), tehran, utc));
        Assert.Equal(new DateTime(2026, 12, 8, 10, 0, 0), TimeZones.Convert(new DateTime(2026, 12, 8, 6, 30, 0), utc, tehran));
    }

    [Fact]
    public void An_unknown_zone_leaves_the_time_alone()
    {
        var t = new DateTime(2026, 12, 8, 10, 0, 0);
        Assert.Equal(t, TimeZones.ToLocal(t, "Mars/Olympus"));
        Assert.Equal(t, TimeZones.FromLocal(t, null));
    }
}
