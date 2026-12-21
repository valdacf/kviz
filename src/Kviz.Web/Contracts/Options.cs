namespace Kviz.Web.Contracts;

public sealed class AdminOptions
{
    public string Token { get; set; } = "zmen-me";
}

public sealed class GameOptions
{
    // The TV lobby grows its grid in steps 8 -> 16 -> 32 -> 64 slots, so this is not configurable.
    public const int MaxPlayers = 64;

    public int QuestionSeconds { get; set; } = 10;
    public int AnswerSeconds { get; set; } = 30;
    public int RevealSeconds { get; set; } = 3;
    public int ScoresSeconds { get; set; } = 10;
}

public sealed class QuizOptions
{
    public string DataDir { get; set; } = "data/kvizy";
}
