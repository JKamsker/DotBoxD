using DotArena.Engine.Rules;

namespace DotArena.Tests.Engine.Rules;

public sealed class StrengthBandsTests
{
    [Theory]
    [InlineData(100, 84, StrengthBands.Weaker)]
    [InlineData(100, 85, StrengthBands.Similar)]
    [InlineData(100, 100, StrengthBands.Similar)]
    [InlineData(100, 115, StrengthBands.Similar)]
    [InlineData(100, 116, StrengthBands.Stronger)]
    [InlineData(200, 169, StrengthBands.Weaker)]
    [InlineData(200, 170, StrengthBands.Similar)]
    [InlineData(200, 230, StrengthBands.Similar)]
    [InlineData(200, 231, StrengthBands.Stronger)]
    public void Within_fifteen_percent_is_similar(int observer, int target, int expected)
        => Assert.Equal(expected, StrengthBands.Compare(observer, target));

    [Theory]
    [InlineData(0, 0, StrengthBands.Weaker)] // observer counts as 1; 0 < 0.85
    [InlineData(0, 1, StrengthBands.Similar)]
    [InlineData(-5, 2, StrengthBands.Stronger)]
    [InlineData(100, -5, StrengthBands.Weaker)]
    public void Non_positive_inputs_are_clamped(int observer, int target, int expected)
        => Assert.Equal(expected, StrengthBands.Compare(observer, target));

    [Fact]
    public void Extreme_values_do_not_overflow()
    {
        Assert.Equal(StrengthBands.Similar, StrengthBands.Compare(int.MaxValue, int.MaxValue));
        Assert.Equal(StrengthBands.Weaker, StrengthBands.Compare(int.MaxValue, 1));
        Assert.Equal(StrengthBands.Stronger, StrengthBands.Compare(1, int.MaxValue));
    }
}
