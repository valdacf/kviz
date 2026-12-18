using Kviz.Web.Game;

namespace Kviz.Tests.Game;

public sealed class ScoringTests
{
    private static readonly TimeSpan Limit30 = TimeSpan.FromSeconds(30);

    // Rows of the example table in 01-zadani.md §4.3 (limit 30 s); wrong or missing answers score 0 without Scoring.
    [Theory]
    [InlineData(3000, 1, 90, 0, 90)]
    [InlineData(15000, 2, 50, 50, 75)]
    [InlineData(28500, 3, 10, 100, 20)]
    [InlineData(6000, 4, 80, 200, 240)]
    [InlineData(900, 1, 97, 0, 97)]
    [InlineData(12400, 2, 59, 50, 89)]
    public void Example_table_rows(int elapsedMs, int streak, int expectedBase, int expectedBonus, int expectedPoints)
    {
        var basePoints = Scoring.BasePoints(TimeSpan.FromMilliseconds(elapsedMs), Limit30);

        Assert.Equal(expectedBase, basePoints);
        Assert.Equal(expectedBonus, Scoring.BonusPercent(streak));
        Assert.Equal(expectedPoints, Scoring.Points(basePoints, streak));
    }

    [Fact]
    public void Example_table_totals_add_up()
    {
        int[] points =
        [
            Scoring.Points(Scoring.BasePoints(TimeSpan.FromSeconds(3), Limit30), 1),
            Scoring.Points(Scoring.BasePoints(TimeSpan.FromSeconds(15), Limit30), 2),
            Scoring.Points(Scoring.BasePoints(TimeSpan.FromSeconds(28.5), Limit30), 3),
            Scoring.Points(Scoring.BasePoints(TimeSpan.FromSeconds(6), Limit30), 4),
            0,
            Scoring.Points(Scoring.BasePoints(TimeSpan.FromSeconds(0.9), Limit30), 1),
            Scoring.Points(Scoring.BasePoints(TimeSpan.FromSeconds(12.4), Limit30), 2),
            0,
        ];

        Assert.Equal(611, points.Sum());
    }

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

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 50)]
    [InlineData(3, 100)]
    [InlineData(4, 200)]
    [InlineData(5, 300)]
    [InlineData(10, 800)]
    public void BonusPercent_by_streak(int streak, int expected)
    {
        Assert.Equal(expected, Scoring.BonusPercent(streak));
    }

    [Theory]
    [InlineData(59, 2, 89)]
    [InlineData(11, 2, 17)]
    [InlineData(100, 1, 100)]
    [InlineData(100, 10, 900)]
    [InlineData(0, 5, 0)]
    public void Points_round_half_up(int basePoints, int streak, int expected)
    {
        Assert.Equal(expected, Scoring.Points(basePoints, streak));
    }
}
