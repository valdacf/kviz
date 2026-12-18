namespace Kviz.Web.Contracts;

public sealed record Quiz(string Slug, string Title, string Description, IReadOnlyList<Question> Questions);
public sealed record Question(string Text, string? Image, IReadOnlyList<string> Answers,
                              int CorrectIndex, int? QuestionSeconds, int? AnswerSeconds);
public sealed record QuizSummary(string Slug, string Title, string Description,
                                 int QuestionCount, bool Valid, string? Error);
