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

        var error = Validate(dto, folder, out var languages, out var questions);
        if (error is not null) return (Invalid(slug, dto, error), null);

        var quiz = new Quiz(slug, dto.Title!, dto.Description ?? "", questions!) { Languages = languages! };
        return (new QuizSummary(slug, quiz.Title, quiz.Description, questions!.Count, languages!, true, null), quiz);
    }

    private static QuizSummary Invalid(string slug, QuizDto? dto, string error) => new(
        slug,
        string.IsNullOrWhiteSpace(dto?.Title) ? slug : dto.Title,
        dto?.Description ?? "",
        dto?.Questions?.Count ?? 0,
        dto?.Languages is { Count: > 0 } langs ? langs.Select(l => l ?? "").ToList() : [Quiz.DefaultLanguage],
        false,
        error);

    private static string? Validate(QuizDto dto, string folder,
                                    out List<string>? languages, out List<Question>? questions)
    {
        languages = null;
        questions = null;
        if (string.IsNullOrWhiteSpace(dto.Title)) return "Chybí název kvízu (title).";
        if (dto.Title.Length > 60) return "Název kvízu (title) může mít nejvýš 60 znaků.";
        if (dto.Description is { Length: > 200 }) return "Popis kvízu (description) může mít nejvýš 200 znaků.";
        if (ValidateLanguages(dto.Languages) is { } langError) return langError;
        if (dto.Questions is null || dto.Questions.Count == 0) return "Kvíz nemá žádné otázky (questions).";
        if (dto.Questions.Count > 50) return "Kvíz může mít nejvýš 50 otázek.";

        // Without "languages" a question may not use per-language objects.
        var explicitLanguages = dto.Languages is not null;
        var langs = explicitLanguages ? dto.Languages!.Select(l => l!).ToList() : [Quiz.DefaultLanguage];
        var list = new List<Question>(dto.Questions.Count);
        for (var i = 0; i < dto.Questions.Count; i++)
        {
            if (ValidateQuestion(dto.Questions[i], folder, langs, explicitLanguages, out var question) is { } error)
                return $"Otázka {i + 1}: {error}";
            list.Add(question!);
        }
        languages = langs;
        questions = list;
        return null;
    }

    private static string? ValidateLanguages(List<string?>? languages)
    {
        if (languages is null) return null;
        if (languages.Count == 0) return "Seznam jazyků (languages) je prázdný.";
        if (languages.Count > 2) return "Kvíz může mít nejvýš 2 jazyky (languages).";
        foreach (var lang in languages)
        {
            if (lang is null || !LanguageRegex().IsMatch(lang))
                return $"Jazyk „{lang}“ musí být dvoupísmenný kód, třeba cs nebo en.";
        }
        return languages.Distinct().Count() == languages.Count ? null : "Jazyky (languages) se nesmí opakovat.";
    }

    [GeneratedRegex("^[a-z]{2}$")]
    private static partial Regex LanguageRegex();

    private static string? ValidateQuestion(QuestionDto? q, string folder, List<string> langs, bool explicitLanguages,
                                            out Question? question)
    {
        question = null;
        if (q is null) return "chybí.";
        var multi = langs.Count > 1;
        if (ReadLocalized(q.Text, langs, explicitLanguages, out var text) is { } textError) return textError("text");
        foreach (var (lang, value) in text!)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 200)
            {
                if (multi) return $"text ({lang}) musí mít 1 až 200 znaků.";
                return string.IsNullOrWhiteSpace(value) ? "chybí text otázky." : "text může mít nejvýš 200 znaků.";
            }
        }
        var kind = q.Type ?? QuestionKinds.Choice;
        List<Dictionary<string, string>> answers;
        int correctIndex;
        if (kind == QuestionKinds.YesNo)
        {
            if (q.Answers is not null || q.CorrectIndex is not null) return "otázka typu yesno nemá answers ani correctIndex.";
            if (q.Correct is not { } correct) return "chybí správná odpověď (correct: true nebo false).";
            answers = [langs.ToDictionary(l => l, l => YesNoLabel(l, false)), langs.ToDictionary(l => l, l => YesNoLabel(l, true))];
            correctIndex = correct ? 1 : 0;
        }
        else if (kind == QuestionKinds.Choice)
        {
            if (q.Correct is not null) return "correct patří jen k otázce typu yesno.";
            if (q.Answers is not { Count: 4 }) return "musí mít přesně 4 odpovědi.";
            answers = new List<Dictionary<string, string>>(4);
            for (var a = 0; a < 4; a++)
            {
                if (ReadLocalized(q.Answers[a], langs, explicitLanguages, out var answer) is { } answerError)
                    return answerError($"odpověď {a + 1}");
                foreach (var (lang, value) in answer!)
                {
                    if (string.IsNullOrWhiteSpace(value) || value.Length > 60)
                        return multi ? $"odpověď {a + 1} ({lang}) musí mít 1 až 60 znaků." : $"odpověď {a + 1} musí mít 1 až 60 znaků.";
                }
                answers.Add(answer);
            }
            if (q.CorrectIndex is null) return "chybí správná odpověď (correctIndex).";
            if (q.CorrectIndex is < 0 or > 3) return "correctIndex musí být 0 až 3 (0 = první odpověď).";
            correctIndex = q.CorrectIndex.Value;
        }
        else
        {
            return $"neznámý typ „{kind}“ (povolené choice, yesno).";
        }
        if (q.QuestionSeconds is < 1 or > 600) return "questionSeconds musí být 1 až 600.";
        if (q.AnswerSeconds is < 1 or > 600) return "answerSeconds musí být 1 až 600.";
        if (!string.IsNullOrEmpty(q.Image))
        {
            if (!IsImageName(q.Image))
                return $"obrázek „{q.Image}“ má nepovolený název nebo příponu (povolené .jpg, .jpeg, .png, .webp, .gif).";
            if (!IsPlainFile(folder, Path.Combine(folder, q.Image))) return $"obrázek „{q.Image}“ ve složce kvízu není.";
        }

        var primary = langs[0];
        question = new Question(text[primary], string.IsNullOrEmpty(q.Image) ? null : q.Image,
            answers.Select(a => a[primary]).ToList(), correctIndex, q.QuestionSeconds, q.AnswerSeconds)
        {
            Kind = kind,
            Translations = multi
                ? langs.Skip(1).ToDictionary(l => l, l => new LocalizedQuestion(text[l], answers.Select(a => a[l]).ToList()))
                : null,
        };
        return null;
    }

    private static string YesNoLabel(string lang, bool yes) => lang switch
    {
        "cs" => yes ? "ANO" : "NE",
        "sk" => yes ? "ÁNO" : "NIE",
        "de" => yes ? "JA" : "NEIN",
        "fr" => yes ? "OUI" : "NON",
        _ => yes ? "YES" : "NO",
    };

    // A plain string is the same in every language; an object has one string per quiz language.
    // Returns an error builder that takes the field name ("text", "odpověď 2").
    private static Func<string, string>? ReadLocalized(JsonElement? element, List<string> langs, bool explicitLanguages,
                                                       out Dictionary<string, string>? values)
    {
        values = null;
        if (element is not { } e || e.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            values = langs.ToDictionary(l => l, _ => "");
            return null;
        }
        if (e.ValueKind == JsonValueKind.String)
        {
            var text = e.GetString()!;
            values = langs.ToDictionary(l => l, _ => text);
            return null;
        }
        if (e.ValueKind != JsonValueKind.Object) return field => $"{field} musí být text nebo objekt s jazyky.";

        var map = new Dictionary<string, string>();
        foreach (var prop in e.EnumerateObject())
        {
            if (!explicitLanguages) return field => $"{field} má jazyk „{prop.Name}“, ale kvíz nemá languages.";
            if (!langs.Contains(prop.Name)) return field => $"{field} má jazyk „{prop.Name}“, který kvíz nemá v languages.";
            if (prop.Value.ValueKind != JsonValueKind.String) return field => $"{field} ({prop.Name}) musí být text.";
            map[prop.Name] = prop.Value.GetString()!;
        }
        foreach (var lang in langs)
        {
            if (!map.ContainsKey(lang)) return field => $"{field} nemá překlad „{lang}“.";
        }
        values = map;
        return null;
    }

    private sealed class QuizDto
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        public List<string?>? Languages { get; set; }
        public List<QuestionDto?>? Questions { get; set; }
    }

    private sealed class QuestionDto
    {
        public string? Type { get; set; }
        public JsonElement? Text { get; set; }
        public bool? Correct { get; set; }
        public string? Image { get; set; }
        public List<JsonElement?>? Answers { get; set; }
        public int? CorrectIndex { get; set; }
        public int? QuestionSeconds { get; set; }
        public int? AnswerSeconds { get; set; }
    }
}
