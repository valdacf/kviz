using Kviz.Web.Contracts;

namespace Kviz.Tests.Game;

public sealed class GameEngineLanguageTests
{
    private static Quiz BilingualQuiz() =>
        new("dvojjazycny", "Test CZ/EN", "",
        [
            new Question("Kolik je 2 + 2?", null, ["Tři", "4", "Pět", "Nula"], 1, null, null)
            {
                Translations = new Dictionary<string, LocalizedQuestion>
                {
                    ["en"] = new("What is 2 + 2?", ["Three", "4", "Five", "Zero"]),
                },
            },
        ])
        { Languages = ["cs", "en"] };

    [Fact]
    public void State_carries_quiz_languages_and_question_translations()
    {
        var h = new GameHarness().WithSession(BilingualQuiz());
        var pepa = h.Join("Pepa");
        Assert.Equal(["cs", "en"], h.Admin.Quiz!.Languages);

        h.Ok(h.Engine.Start());
        var reading = h.Engine.GetPlayerState(pepa.Id)!.Question!;
        Assert.Equal("What is 2 + 2?", reading.Translations!["en"].Text);
        Assert.Null(reading.Translations["en"].Answers);

        h.Advance(10);
        var answering = h.Admin.Question!;
        Assert.Equal("Kolik je 2 + 2?", answering.Text);
        Assert.Equal(["Three", "4", "Five", "Zero"], answering.Translations!["en"].Answers);
    }

    [Fact]
    public void Monolingual_quiz_has_one_language_and_no_translations()
    {
        var h = new GameHarness().WithSession();
        h.Join("Pepa");
        h.Ok(h.Engine.Start());

        Assert.Equal(["cs"], h.Admin.Quiz!.Languages);
        Assert.Null(h.Admin.Question!.Translations);
    }

    [Fact]
    public void Yes_no_question_has_two_answers_and_its_kind()
    {
        var quiz = new Quiz("anone", "Ano/ne", "",
            [new Question("Je Praha hlavní město?", null, ["NE", "ANO"], 1, null, null) { Kind = QuestionKinds.YesNo }]);
        var h = new GameHarness().WithSession(quiz);
        h.Join("Pepa");
        h.Ok(h.Engine.Start());
        h.Advance(10);

        Assert.Equal(QuestionKinds.YesNo, h.Admin.Question!.Kind);
        Assert.Equal(ErrorCodes.BadChoice, h.Engine.Answer("conn-Pepa", 0, 2).Error);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 1));
        Assert.Equal([0, 1], h.Admin.Question!.AnswerCounts);
    }

    [Fact]
    public void Peek_returns_the_quiz_languages_for_the_join_screen()
    {
        var h = new GameHarness().WithSession(BilingualQuiz());

        var peek = h.Engine.Peek(h.Code);

        Assert.True(peek.Ok);
        Assert.Equal(["cs", "en"], peek.Languages);
    }
}
