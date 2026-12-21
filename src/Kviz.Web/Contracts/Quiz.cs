namespace Kviz.Web.Contracts;

// Text and Answers are in Languages[0]; Translations hold the other quiz languages.
public sealed record Quiz(string Slug, string Title, string Description, IReadOnlyList<Question> Questions)
{
    public IReadOnlyList<string> Languages { get; init; } = [DefaultLanguage];

    public const string DefaultLanguage = "cs";
}

public sealed record Question(string Text, string? Image, IReadOnlyList<string> Answers,
                              int CorrectIndex, int? QuestionSeconds, int? AnswerSeconds)
{
    public IReadOnlyDictionary<string, LocalizedQuestion>? Translations { get; init; }
    public string Kind { get; init; } = QuestionKinds.Choice;
}

// YesNo questions have two answers: 0 = NO (red, cross), 1 = YES (green, circle).
public static class QuestionKinds { public const string Choice = "choice", YesNo = "yesno"; }

public sealed record LocalizedQuestion(string Text, IReadOnlyList<string> Answers);

public sealed record QuizSummary(string Slug, string Title, string Description,
                                 int QuestionCount, IReadOnlyList<string> Languages, bool Valid, string? Error);
