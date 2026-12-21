namespace Kviz.Web.Game;

public static class Scoring
{
    public static int BasePoints(TimeSpan elapsed, TimeSpan limit)
    {
        var limitTicks = limit.Ticks;
        if (limitTicks <= 0) return 100;
        var elapsedTicks = Math.Clamp(elapsed.Ticks, 0, limitTicks);

        // round(100 * remaining / limit) with halves away from zero, in exact integer math.
        var numerator = 100 * (limitTicks - elapsedTicks);
        var rounded = (2 * numerator + limitTicks) / (2 * limitTicks);
        return (int)Math.Max(10, rounded);
    }

    public static int StreakBonus(int streak) => streak == 3 || (streak >= 5 && streak % 5 == 0) ? 10 * streak : 0;

    public static int Points(int basePoints, int streak) => basePoints + StreakBonus(streak);
}
