using Core.Persistence.People;

namespace Core.Persistence.Tests.People;

/// <summary>A new password has at least fifteen characters, each Unicode code point counted once, and is none of the common passwords of the list, in any case.</summary>
public sealed class PasswordRuleTests
{
    private const string WeakWords = "A senha precisa ter pelo menos 15 caracteres e não pode ser uma das senhas comuns.";

    // Each emoji below is one code point and two UTF-16 units.
    private const string Emoji = "\U0001F511";

    [Fact]
    public void FifteenCharactersOutsideTheListAreAdmitted() =>
        Assert.Null(PasswordRule.Judge("zqx-senha-15-cp"));

    [Fact]
    public void AVeryLongPasswordOutsideTheListIsAdmitted() =>
        Assert.Null(PasswordRule.Judge(string.Concat(Enumerable.Repeat("zqx-senha-longa-", 64))));

    [Fact]
    public void FourteenCharactersAreRefusedAsWeak() =>
        AssertWeak(PasswordRule.Judge("zqx-senha-14cp"));

    [Fact]
    public void FourteenCodePointsAreRefusedEvenWhenTheyTakeMoreUnits() =>
        AssertWeak(PasswordRule.Judge(string.Concat(Enumerable.Repeat(Emoji, 14))));

    [Fact]
    public void FifteenCodePointsOutsideTheBasicPlaneAreAdmitted() =>
        Assert.Null(PasswordRule.Judge(string.Concat(Enumerable.Repeat(Emoji, 15))));

    [Fact]
    public void PasswordOfTheListIsRefusedAsWeak() =>
        AssertWeak(PasswordRule.Judge("senhasenhasenha"));

    [Fact]
    public void PasswordOfTheListInAnotherCaseIsRefusedAsWeak() =>
        AssertWeak(PasswordRule.Judge("QwertyuiopAsdfgh"));

    [Fact]
    public void EmptyPasswordIsRefusedAsEmpty()
    {
        var refusal = PasswordRule.Judge(string.Empty);

        Assert.NotNull(refusal);
        Assert.Equal((PersonOutcome.PasswordInvalid, "A senha não pode ser vazia."), (refusal.Outcome, refusal.Refusal));
    }

    private static void AssertWeak(PersonResult? refusal)
    {
        Assert.NotNull(refusal);
        Assert.Equal((PersonOutcome.PasswordInvalid, WeakWords, null), (refusal.Outcome, refusal.Refusal, refusal.PersonId));
    }
}
