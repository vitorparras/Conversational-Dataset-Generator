using Core.Host.Campaigning;
using Core.Persistence.Content.Campaigning;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Core.Host.Tests.Campaigning;

/// <summary>What the form of the campaign sends becomes the declaration, and what is not what a field asks becomes nothing, which the rule then names, instead of a value nobody declared.</summary>
public sealed class CampaignTypedTests
{
    [Fact]
    public void EverythingSentIsDeclared()
    {
        var declared = Typed(
            ("forma", "comment"), ("quem", new StringValues(["3", "5"])), ("dupla", " 20 "), ("piso", "0,70"), ("volta", "5"), ("dias", "7"),
            ("divergencia", new StringValues(["categorias", "dimensoes"])), ("sugestao", "nao"), ("termina", "data"), ("termina-em", "2031-03-04")).Declared();

        Assert.Equivalent(
            new CampaignDeclaration
            {
                Form = "comment",
                People = [3, 5],
                PairPercent = 20,
                FloorPercent = 70,
                RepeatPercent = 5,
                RepeatDays = 7,
                CountsCategories = true,
                CountsAxes = true,
                Suggestion = false,
                Stop = CampaignStop.OnDate,
                StopOn = new DateOnly(2031, 3, 4),
            },
            declared,
            strict: true);
    }

    [Fact]
    public void NothingSentDeclaresNothing() => Assert.Equivalent(new CampaignDeclaration(), Typed().Declared(), strict: true);

    [Theory]
    [InlineData("0", 0)]
    [InlineData("0,7", 70)]
    [InlineData("0.70", 70)]
    [InlineData("1", 100)]
    [InlineData("1,01", null)]
    [InlineData("0,705", null)]
    [InlineData("-0,7", null)]
    [InlineData("70", null)]
    [InlineData("zqx", null)]
    [InlineData("", null)]
    public void FloorIsTakenInHundredthsFromZeroToOne(string typed, int? expected) => Assert.Equal(expected, Typed(("piso", typed)).Declared().FloorPercent);

    [Theory]
    [InlineData("12", 12)]
    [InlineData("101", 101)]
    [InlineData("1,5", null)]
    [InlineData("-1", null)]
    [InlineData("zqx", null)]
    [InlineData("99999999999", null)]
    public void SharesAreWholeNumbers(string typed, int? expected)
    {
        var declared = Typed(("dupla", typed), ("volta", typed)).Declared();

        Assert.Equal((expected, expected), (declared.PairPercent, declared.RepeatPercent));
    }

    [Theory]
    [InlineData("12", 12)]
    [InlineData(" 0 ", 0)]
    [InlineData("366", 366)]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData("1,5", -1)]
    [InlineData("-1", -1)]
    [InlineData("zqx", -1)]
    [InlineData("99999999999", -1)]
    public void DaysThatAreNotAWholeNumberAreNotTakenAsLeftBlank(string typed, int? expected) =>
        Assert.Equal(expected, Typed(("volta", "0"), ("dias", typed)).Declared().RepeatDays);

    [Fact]
    public void WhoIsNotANumberIsNobodyOfTheDomain() => Assert.Equal([0L, 4L], Typed(("quem", new StringValues(["zqx", "4"]))).Declared().People);

    [Theory]
    [InlineData("data", "2031-02-30", CampaignStop.OnDate)]
    [InlineData("todos-decididos", "2031-03-04", CampaignStop.AllDecided)]
    [InlineData("zqx", "2031-03-04", null)]
    public void DateOfTheStopIsTakenOnlyWhenItExistsAndWasChosen(string stop, string day, CampaignStop? expected)
    {
        var declared = Typed(("termina", stop), ("termina-em", day)).Declared();

        Assert.Equal((expected, null), (declared.Stop, declared.StopOn));
    }

    [Fact]
    public void WhatTheReviewShowedIsDeclaredAndNotCarriedAgain()
    {
        var typed = Typed(("dupla", "20"), ("versao-conferida", "zqx-1"), ("itens-conferidos", "zqx-resumo"));

        Assert.Equal(new CampaignReviewed("zqx-1", "zqx-resumo"), typed.Declared().Reviewed);
        Assert.Equal([new("dupla", "20")], typed.Kept);
    }

    [Theory]
    [InlineData("versao-conferida", "zqx-1")]
    [InlineData("itens-conferidos", "zqx-resumo")]
    public void HalfOfWhatTheReviewShowedIsNoReview(string field, string value) => Assert.Null(Typed((field, value)).Declared().Reviewed);

    [Fact]
    public void OnlyTheFieldsOfTheDeclarationAreCarriedToTheOpening()
    {
        var typed = Typed(("quem", new StringValues(["3", "5"])), ("zqx-outro", "1"), ("dupla", "20"));

        Assert.Equal([new("quem", "3"), new("quem", "5"), new("dupla", "20")], typed.Kept);
    }

    private static CampaignTyped Typed(params (string Field, StringValues Value)[] sent) =>
        CampaignTyped.Of(new FormCollection(sent.ToDictionary(field => field.Field, field => field.Value, StringComparer.Ordinal)));
}
