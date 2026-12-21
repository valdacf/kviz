namespace Kviz.Web.Contracts;

public sealed record GameState(
    long Seq, long ServerNow, string Phase, string? Code, QuizInfo? Quiz,
    long? PhaseStartedAt, long? Deadline,
    IReadOnlyList<PlayerInfo> Players, QuestionView? Question,
    IReadOnlyList<RoundResult>? Round, MeView? Me);

public sealed record QuizInfo(string Slug, string Title, int QuestionCount, IReadOnlyList<string> Languages);

public sealed record PlayerInfo(string Id, string Nickname, int Avatar, bool Connected, bool Answered,
                                int Total, int Rank, int Streak, int BestStreak, int CorrectCount);

public sealed record QuestionView(int Index, string Text, string? ImageUrl,
                                  IReadOnlyList<string>? Answers, int? CorrectIndex,
                                  IReadOnlyList<int>? AnswerCounts,
                                  IReadOnlyDictionary<string, LocalizedQuestionView>? Translations, string Kind);

public sealed record LocalizedQuestionView(string Text, IReadOnlyList<string>? Answers);

public sealed record RoundResult(string PlayerId, int? Choice, bool Correct, int BasePoints, int Bonus,
                                 int Points, int Streak, int Total, int Rank, int PreviousRank);

public sealed record MeView(string Id, string Nickname, int Avatar, int? Choice);
