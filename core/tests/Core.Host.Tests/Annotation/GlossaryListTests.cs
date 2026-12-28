using Core.Host.Screens;
using Core.Persistence.Content.Glossary;

namespace Core.Host.Tests.Annotation;

/// <summary>The list of the glossary rendered as the server renders it, before any route: what each entry shows, which ones the filter and the search leave, and what it says when none is left.</summary>
public sealed class GlossaryListTests
{
    private static readonly DateTimeOffset Before = new(2026, 12, 1, 22, 30, 0, TimeSpan.FromHours(-3));
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<GlossaryEntry> Entries =
    [
        new(7, Now, "zqx-alfa", "zqx-dominio-7", "zqx-contexto-7", "zqx-exemplo-7") { CommonMeaning = "zqx-comum-7", Distinction = "zqx-distincao-7", Replaces = new(4, Before) },
        new(5, Before, "zqx-beta", "zqx-dominio-5", "zqx-contexto-5", "zqx-exemplo-5"),
        new(4, Before, "zqx-alfa", "zqx-dominio-4", "zqx-contexto-4", "zqx-exemplo-4") { ReplacedBy = new(7, Now) },
    ];

    [Fact]
    public async Task EntryShowsBothSensesAndTheDistinction()
    {
        var page = await RenderAsync(withReplaced: false, term: null);

        Assert.Equal(2, Listed(page));
        Assert.Contains("<h3>zqx-alfa</h3>", page, StringComparison.Ordinal);
        Assert.All(
            (string[])["<dt>No domínio</dt><dd>zqx-dominio-7</dd>", "<dt>No uso comum</dt><dd>zqx-comum-7</dd>", "<dt>Distinção</dt><dd>zqx-distincao-7</dd>", "<dt>Contexto</dt><dd>zqx-contexto-7</dd>", "<dt>Exemplo sintético</dt><dd>zqx-exemplo-7</dd>"],
            fact => Assert.Contains(fact, Squeezed(page), StringComparison.Ordinal));
        Assert.Equal(1, page.Split("<dt>No uso comum</dt>").Length - 1);
        Assert.Matches("Desde <time [^>]+>10/12/2026", page);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExampleWithheldIsNotShownAndOnlyTheCurationIsTold(bool told)
    {
        GlossaryEntry[] entries = [new(7, Now, "zqx-alfa", "zqx-dominio-7", "zqx-contexto-7", string.Empty) { ExampleWithheld = true }];

        var page = Squeezed(await ScreenPattern.RenderAsync(typeof(GlossaryList), Given(new GlossaryList.View(entries, WithReplaced: false, Term: null) { TellsWithheld = told })));

        Assert.Equal(told, page.Contains("<dt>Exemplo sintético</dt><dd>Exemplo retirado: aparece no material.</dd>", StringComparison.Ordinal));
        Assert.Equal(told, page.Contains("Exemplo", StringComparison.Ordinal));
        Assert.Contains("zqx-contexto-7", page, StringComparison.Ordinal);
    }

    public static TheoryData<GlossaryEntryCheck, bool, string[]> Checks => new()
    {
        { new(GlossaryEntryState.Checking, 0, 0, 0), false, ["Em conferência: ainda não começou"] },
        { new(GlossaryEntryState.Checking, 1500, 12_400, 0), false, ["Em conferência: 1.500 de 12.400 itens"] },
        { new(GlossaryEntryState.Refused, 10, 10, 0), false, ["Recusado", GlossaryCheckMark.ExampleFound, "/glossario?trocar=7"] },
        { new(GlossaryEntryState.Refused, 10, 10, 1), false, ["Recusado", "1 item do material não pôde ser aberto,", "/glossario?trocar=7"] },
        { new(GlossaryEntryState.Refused, 5000, 5000, 1200), false, ["Recusado", "1.200 itens do material não puderam ser abertos,", "/glossario?trocar=7"] },
        { new(GlossaryEntryState.Holds, 10, 10, 0), false, ["Valendo"] },
        { new(GlossaryEntryState.Holds, 10, 10, 0), true, ["Valendo", "Mudança em conferência", GlossaryCheckMark.HoldsMeanwhile] },
    };

    [Theory]
    [MemberData(nameof(Checks))]
    public async Task OnlyTheCurationIsToldHowTheCheckGoes(GlossaryEntryCheck check, bool changing, string[] said)
    {
        GlossaryEntry[] entries = [Entries[1] with { Id = 7, Check = check, ChangeInCheck = changing }];

        var curating = await ShownAsync(entries, told: true);
        var annotating = await ShownAsync(entries, told: false);

        Assert.All(said, text => Assert.Contains(text, curating, StringComparison.Ordinal));
        Assert.All(said, text => Assert.DoesNotContain(text, annotating, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(GlossaryEntryState.Checking, 1)]
    [InlineData(GlossaryEntryState.Refused, 0)]
    [InlineData(GlossaryEntryState.Holds, 0)]
    public async Task OnlyTheProgressIsALiveRegion(GlossaryEntryState state, int regions)
    {
        var page = await ShownAsync([Entries[1] with { Check = new(state, 1, 2, 0) }], told: true);

        Assert.Equal(regions, page.Split("role=\"status\"").Length - 1);
    }

    [Theory]
    [InlineData("ZQX-BETA", 1)]
    [InlineData("zqx-outro", 2)]
    public async Task RefusedEntryLeavesTheListOnceItsTermIsWrittenAgain(string later, int listed)
    {
        GlossaryEntry[] entries = [Entries[1] with { Id = 9, Term = later }, Entries[1] with { Check = new(GlossaryEntryState.Refused, 1, 1, 0) }];

        Assert.Equal(listed, Listed(await ShownAsync(entries, told: true)));
    }

    [Fact]
    public async Task ReplacedEntryIsListedOnlyWhenAskedAndLeadsToTheOneInForce()
    {
        var inForce = await RenderAsync(withReplaced: false, term: null);
        var every = await RenderAsync(withReplaced: true, term: null);

        Assert.DoesNotContain("zqx-dominio-4", inForce, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"#verbete-4\"", inForce, StringComparison.Ordinal);
        Assert.Matches("Substitui o verbete de <time [^>]+>02/12/2026", inForce);
        Assert.Equal(3, Listed(every));
        Assert.Contains("href=\"#verbete-4\"", every, StringComparison.Ordinal);
        Assert.Contains("href=\"#verbete-7\"", every, StringComparison.Ordinal);
        Assert.Contains("action=\"/zqx?substituidos=true#glossario\"", every, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchAndFilterBothSendBackTheOpeningOfTheForm()
    {
        var page = await ScreenPattern.RenderAsync(
            typeof(GlossaryList), new Dictionary<string, object?>(Given(new GlossaryList.View(Entries, WithReplaced: false, Term: null)), StringComparer.Ordinal) { [nameof(GlossaryList.Opening)] = "zqx-abertura" });

        Assert.Equal(2, page.Split("<form ").Length - 1);
        Assert.All(page.Split("<form ")[1..], form => Assert.Contains($"name=\"{MaterialText.OpeningKey}\" value=\"zqx-abertura\"", form, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("ZQX-ALFA")]
    [InlineData("zqx-dominio-7")]
    [InlineData("zqx-comum-7")]
    [InlineData("zqx-distincao-7")]
    [InlineData("zqx-contexto-7")]
    [InlineData("zqx-exemplo-7")]
    public async Task SearchLooksInEveryTextWhateverItsCase(string term)
    {
        var page = await RenderAsync(withReplaced: false, term);

        Assert.Equal(1, Listed(page));
        Assert.Contains("id=\"verbete-7\"", page, StringComparison.Ordinal);
        Assert.Contains($"1 verbete com “{term}”.", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchThatFindsNothingSaysWhatWasSearchedAndHowToClearIt()
    {
        var page = await RenderAsync(withReplaced: false, term: "zqx-dominio-4");

        Assert.Equal(0, Listed(page));
        Assert.Contains("Nenhum verbete com “zqx-dominio-4”.", page, StringComparison.Ordinal);
        Assert.Contains("<a href=\"/zqx#glossario\">Limpar a busca</a>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Nenhum verbete registrado.", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GlossaryThatCannotBeReadIsNotSaidToBeEmpty()
    {
        var page = await ScreenPattern.RenderAsync(typeof(GlossaryList), Given(new GlossaryList.View(null, WithReplaced: false, Term: null)));

        Assert.Contains(GlossaryList.Unread, page, StringComparison.Ordinal);
        Assert.DoesNotContain("Nenhum verbete", page, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task OnlyTheCurationIsToldThatTheCheckStoppedEvenWhenTheGlossaryCannotBeRead(bool curating, bool stopped, bool said)
    {
        foreach (var entries in new[] { Entries, null })
        {
            var page = await ScreenPattern.RenderAsync(typeof(GlossaryList), Given(new GlossaryList.View(entries, WithReplaced: false, Term: null) { TellsWithheld = curating, CheckStopped = stopped }));

            Assert.Equal(said, page.Contains(GlossaryList.Stopped, StringComparison.Ordinal));
            Assert.Equal(said, page.Contains("notice--pending", StringComparison.Ordinal));
            Assert.Equal(entries is null, page.Contains(GlossaryList.Unread, StringComparison.Ordinal));
        }
    }

    private static Task<string> RenderAsync(bool withReplaced, string? term) => ScreenPattern.RenderAsync(typeof(GlossaryList), Given(new GlossaryList.View(Entries, withReplaced, term)));

    private static Task<string> ShownAsync(GlossaryEntry[] entries, bool told) =>
        ScreenPattern.RenderAsync(typeof(GlossaryList), Given(new GlossaryList.View(entries, WithReplaced: false, Term: null) { TellsWithheld = told }));

    private static Dictionary<string, object?> Given(GlossaryList.View shown) => new(StringComparer.Ordinal) { [nameof(GlossaryList.Shown)] = shown, [nameof(GlossaryList.Action)] = "/zqx" };

    private static int Listed(string page) => page.Split("<li id=\"verbete-").Length - 1;

    // The markup without the white space between its elements.
    private static string Squeezed(string page) => string.Join(string.Empty, page.Split('\n').Select(line => line.Trim()));
}
