using Kviz.Web.Game;

namespace Kviz.Tests.Game;

public sealed class ScoringTests
{
    private static readonly TimeSpan Limit30 = TimeSpan.FromSeconds(30);

    [Theory]
    [InlineData(0, 100)]
    [InlineData(30000, 10)]
    [InlineData(45000, 10)]
    [InlineData(-5000, 100)]
    [InlineData(27000, 10)]
    [InlineData(26700, 11)]
    [InlineData(15000, 50)]
    public void BasePoints_boundaries(int elapsedMs, int expected)
    {
        Assert.Equal(expected, Scoring.BasePoints(TimeSpan.FromMilliseconds(elapsedMs), Limit30));
    }

    [Fact]
    public void BasePoints_rounds_half_away_from_zero()
    {
        // 100 * (1000 - 5) / 1000 = 99.5 -> 100; 100 * (1000 - 15) / 1000 = 98.5 -> 99
        Assert.Equal(100, Scoring.BasePoints(TimeSpan.FromMilliseconds(5), TimeSpan.FromSeconds(1)));
        Assert.Equal(99, Scoring.BasePoints(TimeSpan.FromMilliseconds(15), TimeSpan.FromSeconds(1)));
    }

    // A one-off bonus of 10 points per streak length, paid at streak 3 and at every multiple of 5.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(3, 30)]
    [InlineData(4, 0)]
    [InlineData(5, 50)]
    [InlineData(6, 0)]
    [InlineData(9, 0)]
    [InlineData(10, 100)]
    [InlineData(15, 150)]
    [InlineData(20, 200)]
    [InlineData(25, 250)]
    public void StreakBonus_by_streak(int streak, int expected)
    {
        Assert.Equal(expected, Scoring.StreakBonus(streak));
    }

    [Theory]
    [InlineData(59, 1, 59)]
    [InlineData(59, 3, 89)]
    [InlineData(100, 4, 100)]
    [InlineData(10, 10, 110)]
    public void Points_add_the_streak_bonus_to_the_base(int basePoints, int streak, int expected)
    {
        Assert.Equal(expected, Scoring.Points(basePoints, streak));
    }
}
