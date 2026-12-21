namespace Kviz.Web.Contracts;

public sealed record OpResult(bool Ok, string? Error = null)
{
    public static readonly OpResult Success = new(true);
    public static OpResult Fail(string error) => new(false, error);
}
public sealed record JoinResult(bool Ok, string? Error, string? PlayerId, string? Secret);
public sealed record PeekResult(bool Ok, string? Error, string? QuizTitle, IReadOnlyList<string>? Languages = null);
