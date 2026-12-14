using Rooznama.Services;
using Xunit;

namespace Rooznama.Tests;

public sealed class EventColorsTests
{
    [Fact]
    public void The_colours_are_Googles_eleven_with_unique_ids_and_valid_hex()
    {
        Assert.Equal(11, EventColors.All.Count);
        Assert.Equal(Enumerable.Range(1, 11).Select(i => i.ToString()).OrderBy(x => x), EventColors.All.Select(c => c.Id).OrderBy(x => x));
        Assert.All(EventColors.All, c => Assert.Matches("^#[0-9A-F]{6}$", c.Hex));
    }

    [Fact]
    public void No_colour_or_an_unknown_id_is_drawn_in_the_default_colour()
    {
        Assert.Equal(EventColors.DefaultHex, EventColors.HexOf(null));
        Assert.Equal(EventColors.DefaultHex, EventColors.HexOf("99"));
        Assert.Equal("#D50000", EventColors.HexOf("11"));
    }
}
