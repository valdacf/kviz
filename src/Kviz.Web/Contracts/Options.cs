namespace Kviz.Web.Contracts;

public sealed class AdminOptions
{
    public string Token { get; set; } = "zmen-me";
}

public sealed class GameOptions
{
    // The UI has exactly 8 player slots and 8 score rows, so this is not configurable.
    public const int MaxPlayers = 8;

    public int QuestionSeconds { get; set; } = 10;
    public int AnswerSeconds { get; set; } = 30;
    public int RevealSeconds { get; set; } = 3;
    public int ScoresSeconds { get; set; } = 10;
}

public sealed class QuizOptions
{
    public string DataDir { get; set; } = "data/kvizy";
}
