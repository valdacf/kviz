namespace Kviz.Web.Contracts;

public static class ErrorCodes
{
    public const string Unauthorized = "unauthorized";
    public const string QuizNotFound = "quiz_not_found";
    public const string SessionExists = "session_exists";
    public const string NoSession = "no_session";
    public const string BadPhase = "bad_phase";
    public const string NoPlayers = "no_players";
    public const string UnknownPlayer = "unknown_player";
    public const string BadCode = "bad_code";
    public const string GameOver = "game_over";
    public const string NicknameInvalid = "nickname_invalid";
    public const string NicknameTaken = "nickname_taken";
    public const string GameFull = "game_full";
    public const string NotAttached = "not_attached";
    public const string StaleQuestion = "stale_question";
    public const string BadChoice = "bad_choice";
    public const string AlreadyAnswered = "already_answered";
}
