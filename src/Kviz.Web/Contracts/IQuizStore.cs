namespace Kviz.Web.Contracts;

public interface IQuizStore
{
    IReadOnlyList<QuizSummary> List();                    // sorted by Title; invalid quizzes use the slug as Title when title is unreadable
    Quiz? Load(string slug);                              // null = missing or invalid
    string? ResolveMediaPath(string slug, string file);   // absolute path to the image, or null
}
