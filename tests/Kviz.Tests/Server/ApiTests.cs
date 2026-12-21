using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Kviz.Web.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Kviz.Tests.Server;

public sealed class AuthTests : IDisposable
{
    private readonly ServerApp _app = new();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task Login_with_the_right_token_returns_ok()
    {
        var response = await _app.CreateClient().PostAsJsonAsync("/api/admin/login", new { token = ServerApp.Token });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"ok":true}""", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("""{"token":"spatny"}""")]
    [InlineData("""{"token":""}""")]
    [InlineData("""{}""")]
    [InlineData("""nejson""")]
    [InlineData("")]
    public async Task Login_with_a_wrong_or_missing_token_returns_401(string body)
    {
        var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        var response = await _app.CreateClient().PostAsync("/api/admin/login", content);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("""{"ok":false,"error":"unauthorized"}""", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_is_rate_limited_per_client_ip()
    {
        var client = _app.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 25; i++)
            statuses.Add((await client.PostAsJsonAsync("/api/admin/login", new { token = "hadam" + i })).StatusCode);

        // A fixed window may roll over once during the loop, so only require that the limit kicks in.
        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
        Assert.Equal(HttpStatusCode.Unauthorized, statuses[0]);
    }

    [Fact]
    public async Task Login_rate_limit_is_partitioned_by_the_cloudflare_client_ip()
    {
        var client = _app.CreateClient();
        for (var i = 0; i < 25; i++)
        {
            var flood = new HttpRequestMessage(HttpMethod.Post, "/api/admin/login") { Content = JsonContent.Create(new { token = "x" }) };
            flood.Headers.Add("CF-Connecting-IP", "203.0.113.9");
            await client.SendAsync(flood);
        }

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/admin/login") { Content = JsonContent.Create(new { token = ServerApp.Token }) };
        request.Headers.Add("CF-Connecting-IP", "198.51.100.7");
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Login_body_over_4096_bytes_is_rejected()
    {
        var body = $$"""{"token":"{{new string('x', 5000)}}"}""";
        var response = await _app.CreateClient().PostAsync("/api/admin/login",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Bearer spatny")]
    [InlineData("Basic " + ServerApp.Token)]
    [InlineData(ServerApp.Token)]
    public async Task Quizzes_without_a_valid_bearer_token_return_401(string? header)
    {
        var client = _app.CreateClient();
        if (header is not null) client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", header);

        var response = await client.GetAsync("/api/quizzes");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("""{"ok":false,"error":"unauthorized"}""", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Quizzes_are_rate_limited_to_60_per_minute_per_client_ip()
    {
        var client = _app.Admin();
        async Task<HttpStatusCode> Get(string ip)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/api/quizzes");
            request.Headers.Add("CF-Connecting-IP", ip);
            return (await client.SendAsync(request)).StatusCode;
        }

        // The window starts with the partition's first request, so 61 quick requests stay in one window.
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 61; i++) statuses.Add(await Get("203.0.113.20"));

        Assert.All(statuses.Take(60), s => Assert.Equal(HttpStatusCode.OK, s));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[60]);
        Assert.Equal(HttpStatusCode.OK, await Get("198.51.100.20"));
    }

    [Fact]
    public async Task Quizzes_with_the_right_token_return_200()
    {
        var response = await _app.Admin().GetAsync("/api/quizzes");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"quizzes":[]}""", await response.Content.ReadAsStringAsync());
    }
}

public sealed class QuizStoreTests : IDisposable
{
    private readonly ServerApp _app = new();

    public void Dispose() => _app.Dispose();

    private async Task<JsonElement[]> List()
    {
        var json = await _app.Admin().GetFromJsonAsync<JsonElement>("/api/quizzes");
        return json.GetProperty("quizzes").EnumerateArray().ToArray();
    }

    private async Task<JsonElement> Single(string slug) => (await List()).Single(q => q.GetProperty("slug").GetString() == slug);

    [Fact]
    public async Task Valid_quiz_is_listed_with_its_summary()
    {
        _app.WriteQuiz("platny", ServerApp.QuizJson("Platný kvíz", questions: 3));

        var quiz = await Single("platny");

        Assert.Equal(
            """{"slug":"platny","title":"Platný kvíz","description":"Popis","questionCount":3,"languages":["cs"],"valid":true,"error":null}""",
            quiz.GetRawText());
    }

    [Fact]
    public async Task Comments_trailing_commas_and_any_property_case_are_accepted()
    {
        _app.WriteQuiz("volny", """
            {
              // comment
              "Title": "Volný zápis",
              "QUESTIONS": [
                { "text": "Q?", "answers": ["A","B","C","D",], "correctIndex": 3, "questionSeconds": 8, "answerSeconds": 600, },
              ],
            }
            """);

        var quiz = await Single("volny");

        Assert.True(quiz.GetProperty("valid").GetBoolean(), quiz.GetProperty("error").GetString());
        Assert.Equal("", quiz.GetProperty("description").GetString());
    }

    private const string BilingualJson = """
        {
          "title": "Test CZ/EN",
          "languages": ["cs", "en"],
          "questions": [
            {
              "text": { "cs": "Kolik je 2 + 2?", "en": "What is 2 + 2?" },
              "answers": [{ "cs": "Tři", "en": "Three" }, "4", { "cs": "Pět", "en": "Five" }, { "cs": "Nula", "en": "Zero" }],
              "correctIndex": 1
            }
          ]
        }
        """;

    [Fact]
    public async Task Bilingual_quiz_is_valid_and_lists_its_languages()
    {
        _app.WriteQuiz("dvojjazycny", BilingualJson);

        var quiz = await Single("dvojjazycny");

        Assert.True(quiz.GetProperty("valid").GetBoolean(), quiz.GetProperty("error").GetString());
        Assert.Equal("""["cs","en"]""", quiz.GetProperty("languages").GetRawText());
    }

    [Theory]
    [InlineData("""{ "cs": "Kolik je 2 + 2?" }""", "Otázka 1: text nemá překlad „en“.")]
    [InlineData("""{ "cs": "Kolik je 2 + 2?", "en": "" }""", "Otázka 1: text (en) musí mít 1 až 200 znaků.")]
    [InlineData("""{ "cs": "A", "en": "B", "de": "C" }""", "Otázka 1: text má jazyk „de“, který kvíz nemá v languages.")]
    public async Task Bilingual_text_needs_every_language(string text, string error)
    {
        _app.WriteQuiz("preklad", BilingualJson.Replace("""{ "cs": "Kolik je 2 + 2?", "en": "What is 2 + 2?" }""", text));

        Assert.Equal(error, (await Single("preklad")).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Bilingual_answer_needs_every_language()
    {
        _app.WriteQuiz("odpoved", BilingualJson.Replace("""{ "cs": "Pět", "en": "Five" }""", """{ "cs": "Pět" }"""));

        Assert.Equal("Otázka 1: odpověď 3 nemá překlad „en“.", (await Single("odpoved")).GetProperty("error").GetString());
    }

    [Theory]
    [InlineData("""["cs", "en", "de"]""", "Kvíz může mít nejvýš 2 jazyky (languages).")]
    [InlineData("""["cs", "cs"]""", "Jazyky (languages) se nesmí opakovat.")]
    [InlineData("""["Czech"]""", "Jazyk „Czech“ musí být dvoupísmenný kód, třeba cs nebo en.")]
    [InlineData("""[]""", "Seznam jazyků (languages) je prázdný.")]
    public async Task Languages_must_be_valid(string languages, string error)
    {
        _app.WriteQuiz("jazyky", BilingualJson.Replace("""["cs", "en"]""", languages));

        Assert.Equal(error, (await Single("jazyky")).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Object_text_in_a_monolingual_quiz_is_rejected()
    {
        var json = ServerApp.QuizJson();
        json["questions"]![1]!["text"] = new JsonObject { ["cs"] = "Ahoj" };
        _app.WriteQuiz("objekt", json);

        Assert.Equal("Otázka 2: text má jazyk „cs“, ale kvíz nemá languages.",
            (await Single("objekt")).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Bilingual_quiz_loads_primary_text_and_translations()
    {
        _app.WriteQuiz("dvojjazycny", BilingualJson);

        var q = _app.Services.GetRequiredService<IQuizStore>().Load("dvojjazycny")!.Questions[0];

        Assert.Equal("Kolik je 2 + 2?", q.Text);
        Assert.Equal(["Tři", "4", "Pět", "Nula"], q.Answers);
        Assert.Equal("What is 2 + 2?", q.Translations!["en"].Text);
        Assert.Equal(["Three", "4", "Five", "Zero"], q.Translations["en"].Answers);
    }

    private const string YesNoJson = """
        {
          "title": "Ano, nebo ne",
          "languages": ["cs", "en"],
          "questions": [
            { "type": "yesno", "text": { "cs": "Je Praha hlavní město?", "en": "Is Prague the capital?" }, "correct": true },
            { "type": "yesno", "text": { "cs": "Je Brno u moře?", "en": "Is Brno by the sea?" }, "correct": false }
          ]
        }
        """;

    [Fact]
    public async Task Yes_no_question_gets_no_and_yes_answers_in_every_language()
    {
        _app.WriteQuiz("anone", YesNoJson);

        Assert.True((await Single("anone")).GetProperty("valid").GetBoolean());
        var quiz = _app.Services.GetRequiredService<IQuizStore>().Load("anone")!;
        var yes = quiz.Questions[0];
        Assert.Equal(QuestionKinds.YesNo, yes.Kind);
        Assert.Equal(["NE", "ANO"], yes.Answers);
        Assert.Equal(1, yes.CorrectIndex);
        Assert.Equal(["NO", "YES"], yes.Translations!["en"].Answers);
        Assert.Equal(0, quiz.Questions[1].CorrectIndex);
    }

    [Theory]
    [InlineData("""{ "type": "yesno", "text": "Q?" }""", "Otázka 1: chybí správná odpověď (correct: true nebo false).")]
    [InlineData("""{ "type": "yesno", "text": "Q?", "correct": true, "answers": ["A","B","C","D"] }""", "Otázka 1: otázka typu yesno nemá answers ani correctIndex.")]
    [InlineData("""{ "type": "slider", "text": "Q?", "correct": true }""", "Otázka 1: neznámý typ „slider“ (povolené choice, yesno).")]
    [InlineData("""{ "text": "Q?", "answers": ["A","B","C","D"], "correctIndex": 0, "correct": true }""", "Otázka 1: correct patří jen k otázce typu yesno.")]
    public async Task Yes_no_rules(string question, string error)
    {
        _app.WriteQuiz("anone", $$"""{ "title": "X", "questions": [ {{question}} ] }""");

        Assert.Equal(error, (await Single("anone")).GetProperty("error").GetString());
    }

    public static TheoryData<string> Violations() =>
    [
        "missing title", "long title", "long description", "no questions", "missing questions", "51 questions",
        "3 answers", "5 answers", "empty answer", "long answer", "correctIndex 4", "correctIndex -1", "missing correctIndex",
        "empty text", "long text", "missing image", "image with a path", "image with a bad extension",
        "questionSeconds 0", "answerSeconds 601",
    ];

    private static void Break(JsonObject quiz, string violation)
    {
        var questions = quiz["questions"]!.AsArray();
        var q2 = questions[1]!.AsObject();
        switch (violation)
        {
            case "missing title": quiz.Remove("title"); break;
            case "long title": quiz["title"] = new string('x', 61); break;
            case "long description": quiz["description"] = new string('x', 201); break;
            case "no questions": questions.Clear(); break;
            case "missing questions": quiz.Remove("questions"); break;
            case "51 questions": quiz["questions"] = ServerApp.QuizJson(questions: 51)["questions"]!.DeepClone(); break;
            case "3 answers": q2["answers"] = new JsonArray("A", "B", "C"); break;
            case "5 answers": q2["answers"] = new JsonArray("A", "B", "C", "D", "E"); break;
            case "empty answer": q2["answers"] = new JsonArray("A", "", "C", "D"); break;
            case "long answer": q2["answers"] = new JsonArray("A", "B", new string('x', 61), "D"); break;
            case "correctIndex 4": q2["correctIndex"] = 4; break;
            case "correctIndex -1": q2["correctIndex"] = -1; break;
            case "missing correctIndex": q2.Remove("correctIndex"); break;
            case "empty text": q2["text"] = "  "; break;
            case "long text": q2["text"] = new string('x', 201); break;
            case "missing image": q2["image"] = "neni.jpg"; break;
            case "image with a path": q2["image"] = "../obr.jpg"; break;
            case "image with a bad extension": q2["image"] = "quiz.json"; break;
            case "questionSeconds 0": q2["questionSeconds"] = 0; break;
            case "answerSeconds 601": q2["answerSeconds"] = 601; break;
            default: throw new ArgumentOutOfRangeException(nameof(violation));
        }
    }

    [Theory]
    [MemberData(nameof(Violations))]
    public async Task Every_rule_violation_makes_the_quiz_invalid_with_a_czech_error(string violation)
    {
        var json = ServerApp.QuizJson("Rozbitý");
        Break(json, violation);
        _app.WriteQuiz("rozbity", json);

        var quiz = await Single("rozbity");

        Assert.False(quiz.GetProperty("valid").GetBoolean());
        var error = quiz.GetProperty("error").GetString();
        Assert.False(string.IsNullOrWhiteSpace(error));
        if (violation is not ("missing title" or "long title" or "long description" or "no questions"
            or "missing questions" or "51 questions"))
            Assert.StartsWith("Otázka 2: ", error);
    }

    [Fact]
    public async Task Error_messages_name_the_problem()
    {
        var json = ServerApp.QuizJson();
        Break(json, "3 answers");
        _app.WriteQuiz("tri", json);
        var json2 = ServerApp.QuizJson();
        Break(json2, "missing title");
        _app.WriteQuiz("bez-nazvu", json2);

        Assert.Equal("Otázka 2: musí mít přesně 4 odpovědi.", (await Single("tri")).GetProperty("error").GetString());
        var untitled = await Single("bez-nazvu");
        Assert.Equal("bez-nazvu", untitled.GetProperty("title").GetString());
        Assert.Contains("title", untitled.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Broken_json_is_invalid_and_uses_the_slug_as_title()
    {
        _app.WriteQuiz("nejson", """{ "title": "X", "questions": [ """);

        var quiz = await Single("nejson");

        Assert.False(quiz.GetProperty("valid").GetBoolean());
        Assert.Equal("nejson", quiz.GetProperty("title").GetString());
        Assert.Equal(0, quiz.GetProperty("questionCount").GetInt32());
        Assert.Contains("JSON", quiz.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Wrong_value_type_is_invalid()
    {
        _app.WriteQuiz("typ", """{ "title": "X", "questions": [ { "text": "Q", "answers": ["A","B","C","D"], "correctIndex": "1" } ] }""");

        Assert.False((await Single("typ")).GetProperty("valid").GetBoolean());
    }

    [Fact]
    public async Task Existing_image_is_valid()
    {
        var json = ServerApp.QuizJson();
        json["questions"]![0]!["image"] = "obr.png";
        var folder = _app.WriteQuiz("s-obrazkem", json);
        File.WriteAllBytes(Path.Combine(folder, "obr.png"), MediaTests.Png);

        Assert.True((await Single("s-obrazkem")).GetProperty("valid").GetBoolean());
    }

    [Fact]
    public async Task Folders_with_other_names_are_skipped_and_the_list_is_sorted_by_title()
    {
        _app.WriteQuiz("zebra", ServerApp.QuizJson("Žirafy"));
        _app.WriteQuiz("ceska", ServerApp.QuizJson("Česko"));
        _app.WriteQuiz("auta", ServerApp.QuizJson("Auta"));
        _app.WriteQuiz("cibule", ServerApp.QuizJson("Cibule"));
        _app.WriteQuiz("_ignorovat", ServerApp.QuizJson("Skrytý"));
        _app.WriteQuiz(".skryty", ServerApp.QuizJson("Skrytý 2"));
        _app.WriteQuiz("Velka", ServerApp.QuizJson("Skrytý 3"));

        var titles = (await List()).Select(q => q.GetProperty("title").GetString()!).ToArray();

        Assert.Equal(["Auta", "Cibule", "Česko", "Žirafy"], titles);
    }

    [UnixFact]
    public async Task Unreadable_quiz_json_is_invalid_and_does_not_break_the_list()
    {
        _app.WriteQuiz("citelny", ServerApp.QuizJson("Čitelný"));
        var folder = _app.WriteQuiz("necitelny", ServerApp.QuizJson("Nečitelný"));
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(Path.Combine(folder, "quiz.json"), UnixFileMode.None);

        var quizzes = await List();

        var broken = quizzes.Single(q => q.GetProperty("slug").GetString() == "necitelny");
        Assert.False(broken.GetProperty("valid").GetBoolean());
        Assert.Equal("Soubor quiz.json nejde přečíst.", broken.GetProperty("error").GetString());
        Assert.True(quizzes.Single(q => q.GetProperty("slug").GetString() == "citelny").GetProperty("valid").GetBoolean());
    }

    [Fact]
    public async Task Folder_without_quiz_json_is_invalid()
    {
        Directory.CreateDirectory(Path.Combine(_app.DataDir, "prazdny"));

        var quiz = await Single("prazdny");

        Assert.False(quiz.GetProperty("valid").GetBoolean());
    }

    [Fact]
    public async Task Changes_on_disk_show_up_without_restart()
    {
        _app.WriteQuiz("zmena", ServerApp.QuizJson("Před"));
        Assert.Equal("Před", (await Single("zmena")).GetProperty("title").GetString());

        _app.WriteQuiz("zmena", ServerApp.QuizJson("Po"));
        Assert.Equal("Po", (await Single("zmena")).GetProperty("title").GetString());
    }

    [Fact]
    public async Task Missing_data_dir_gives_an_empty_list()
    {
        Directory.Delete(_app.DataDir, recursive: true);

        Assert.Empty(await List());
    }
}

public sealed class MediaTests : IDisposable
{
    // 1x1 transparent PNG.
    public static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    private readonly ServerApp _app = new();
    private readonly HttpClient _client;

    public MediaTests()
    {
        var folder = _app.WriteQuiz("obrazky", ServerApp.QuizJson());
        File.WriteAllBytes(Path.Combine(folder, "obr.png"), Png);
        File.WriteAllBytes(Path.Combine(folder, "foto.JPG"), Png);
        File.WriteAllText(Path.Combine(folder, "tajne.txt"), "tajné");
        _client = _app.CreateClient();
    }

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task Existing_image_is_served_with_its_content_type_and_cache()
    {
        var response = await _client.GetAsync("/media/obrazky/obr.png");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("public, max-age=3600", response.Headers.CacheControl?.ToString());
        Assert.Equal(Png, await response.Content.ReadAsByteArrayAsync());
    }

    [UnixFact]
    public async Task Symlinked_image_is_404_even_inside_the_quiz_folder()
    {
        var outside = Path.Combine(_app.DataDir, "venku.png");
        File.WriteAllBytes(outside, Png);
        var folder = Path.Combine(_app.DataDir, "obrazky");
        File.CreateSymbolicLink(Path.Combine(folder, "odkaz.png"), outside);
        File.CreateSymbolicLink(Path.Combine(folder, "vnitrni.png"), Path.Combine(folder, "obr.png"));

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/media/obrazky/odkaz.png")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/media/obrazky/vnitrni.png")).StatusCode);
    }

    [UnixFact]
    public async Task Image_in_a_symlinked_quiz_folder_is_404()
    {
        var real = Directory.CreateTempSubdirectory("kviz-outside-").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(real, "obr.png"), Png);
            Directory.CreateSymbolicLink(Path.Combine(_app.DataDir, "odkazana"), real);

            Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/media/odkazana/obr.png")).StatusCode);
        }
        finally
        {
            Directory.Delete(real, recursive: true);
        }
    }

    [Fact]
    public async Task Upper_case_extension_maps_to_its_type()
    {
        var response = await _client.GetAsync("/media/obrazky/foto.JPG");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/media/obrazky/quiz.json")]
    [InlineData("/media/obrazky/tajne.txt")]
    [InlineData("/media/obrazky/neni.png")]
    [InlineData("/media/obrazky/..%2Fobrazky%2Fquiz.json")]
    [InlineData("/media/obrazky/..%2F..%2Fobr.png")]
    [InlineData("/media/obrazky/%2E%2E")]
    [InlineData("/media/..%2Fobrazky/obr.png")]
    [InlineData("/media/neznamy/obr.png")]
    [InlineData("/media/Obrazky/obr.png")]
    public async Task Anything_but_an_existing_image_is_404(string url)
    {
        var response = await _client.GetAsync(url);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
