using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Kviz.Web.Contracts;
using Microsoft.Extensions.Options;

namespace Kviz.Web.Quizzes;

// Reads quizzes from Quiz:DataDir on every call; there is deliberately no cache (03-architektura.md §4).
public sealed partial class FileQuizStore : IQuizStore
{
    public const string QuizFileName = "quiz.json";

    public static readonly IReadOnlyDictionary<string, string> ImageContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".webp"] = "image/webp",
            [".gif"] = "image/gif",
        };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly StringComparer TitleComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("cs-CZ"), ignoreCase: true);

    private readonly QuizOptions _options;
    private readonly IWebHostEnvironment _env;

    public FileQuizStore(IOptions<QuizOptions> options, IWebHostEnvironment env)
    {
        _options = options.Value;
        _env = env;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex SlugRegex();

    [GeneratedRegex("^[A-Za-z0-9._-]+$")]
    private static partial Regex FileRegex();

    private string DataDir => Path.GetFullPath(Path.Combine(_env.ContentRootPath, _options.DataDir));

    public IReadOnlyList<QuizSummary> List()
    {
        if (!Directory.Exists(DataDir)) return [];
        return Directory.EnumerateDirectories(DataDir)
            .Select(Path.GetFileName)
            .Where(slug => slug is not null && SlugRegex().IsMatch(slug))
            .Select(slug => Read(slug!).Summary)
            .OrderBy(q => q.Title, TitleComparer)
            .ThenBy(q => q.Slug, StringComparer.Ordinal)
            .ToList();
    }

    public Quiz? Load(string slug)
    {
        if (string.IsNullOrEmpty(slug) || !SlugRegex().IsMatch(slug)) return null;
        if (!Directory.Exists(Path.Combine(DataDir, slug))) return null;
        return Read(slug).Quiz;
    }

    public string? ResolveMediaPath(string slug, string file)
    {
        if (string.IsNullOrEmpty(slug) || string.IsNullOrEmpty(file)) return null;
        if (!SlugRegex().IsMatch(slug) || !IsImageName(file)) return null;

        var folder = Path.Combine(DataDir, slug);
        var path = Path.GetFullPath(Path.Combine(folder, file));
        if (!path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return null;
        return IsPlainFile(folder, path) ? path : null;
    }

    // Symlinks could point anywhere (rsync -l keeps them), so neither the quiz folder nor the image may be a link.
    private static bool IsPlainFile(string folder, string path)
    {
        var file = new FileInfo(path);
        return file.Exists && file.LinkTarget is null && new DirectoryInfo(folder).LinkTarget is null;
    }

    private static bool IsImageName(string file) =>
        FileRegex().IsMatch(file) && ImageContentTypes.ContainsKey(Path.GetExtension(file));

    private (QuizSummary Summary, Quiz? Quiz) Read(string slug)
    {
        var folder = Path.Combine(DataDir, slug);
        var file = Path.Combine(folder, QuizFileName);
        if (!File.Exists(file)) return (Invalid(slug, null, "Chybí soubor quiz.json."), null);

        QuizDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<QuizDto>(File.ReadAllText(file), JsonOptions);
        }
        catch (JsonException ex)
        {
            var where = ex.LineNumber is { } line ? $" (řádek {line + 1}" + (ex.Path is { Length: > 1 } p ? $", {p})" : ")") : "";
            return (Invalid(slug, null, $"Soubor quiz.json není platný JSON{where}."), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (Invalid(slug, null, "Soubor quiz.json nejde přečíst."), null);
        }

        if (dto is null) return (Invalid(slug, null, "Soubor quiz.json je prázdný."), null);

        var error = Validate(dto, folder);
        if (error is not null) return (Invalid(slug, dto, error), null);

        var questions = dto.Questions!.Select(q => new Question(
            q!.Text!, string.IsNullOrEmpty(q.Image) ? null : q.Image, q.Answers!.Select(a => a!).ToList(),
            q.CorrectIndex!.Value, q.QuestionSeconds, q.AnswerSeconds)).ToList();
        var quiz = new Quiz(slug, dto.Title!, dto.Description ?? "", questions);
        return (new QuizSummary(slug, quiz.Title, quiz.Description, questions.Count, true, null), quiz);
    }

    private static QuizSummary Invalid(string slug, QuizDto? dto, string error) => new(
        slug,
        string.IsNullOrWhiteSpace(dto?.Title) ? slug : dto.Title,
        dto?.Description ?? "",
        dto?.Questions?.Count ?? 0,
        false,
        error);

    private static string? Validate(QuizDto dto, string folder)
    {
        if (string.IsNullOrWhiteSpace(dto.Title)) return "Chybí název kvízu (title).";
        if (dto.Title.Length > 60) return "Název kvízu (title) může mít nejvýš 60 znaků.";
        if (dto.Description is { Length: > 200 }) return "Popis kvízu (description) může mít nejvýš 200 znaků.";
        if (dto.Questions is null || dto.Questions.Count == 0) return "Kvíz nemá žádné otázky (questions).";
        if (dto.Questions.Count > 50) return "Kvíz může mít nejvýš 50 otázek.";

        for (var i = 0; i < dto.Questions.Count; i++)
        {
            if (ValidateQuestion(dto.Questions[i], folder) is { } error) return $"Otázka {i + 1}: {error}";
        }
        return null;
    }

    private static string? ValidateQuestion(QuestionDto? q, string folder)
    {
        if (q is null) return "chybí.";
        if (string.IsNullOrWhiteSpace(q.Text)) return "chybí text otázky.";
        if (q.Text.Length > 200) return "text může mít nejvýš 200 znaků.";
        if (q.Answers is not { Count: 4 }) return "musí mít přesně 4 odpovědi.";
        for (var a = 0; a < 4; a++)
        {
            var answer = q.Answers[a];
            if (string.IsNullOrWhiteSpace(answer) || answer.Length > 60)
                return $"odpověď {a + 1} musí mít 1 až 60 znaků.";
        }
        if (q.CorrectIndex is null) return "chybí správná odpověď (correctIndex).";
        if (q.CorrectIndex is < 0 or > 3) return "correctIndex musí být 0 až 3 (0 = první odpověď).";
        if (q.QuestionSeconds is < 1 or > 600) return "questionSeconds musí být 1 až 600.";
        if (q.AnswerSeconds is < 1 or > 600) return "answerSeconds musí být 1 až 600.";
        if (!string.IsNullOrEmpty(q.Image))
        {
            if (!IsImageName(q.Image))
                return $"obrázek „{q.Image}“ má nepovolený název nebo příponu (povolené .jpg, .jpeg, .png, .webp, .gif).";
            if (!IsPlainFile(folder, Path.Combine(folder, q.Image))) return $"obrázek „{q.Image}“ ve složce kvízu není.";
        }
        return null;
    }

    private sealed class QuizDto
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        public List<QuestionDto?>? Questions { get; set; }
    }

    private sealed class QuestionDto
    {
        public string? Text { get; set; }
        public string? Image { get; set; }
        public List<string?>? Answers { get; set; }
        public int? CorrectIndex { get; set; }
        public int? QuestionSeconds { get; set; }
        public int? AnswerSeconds { get; set; }
    }
}
