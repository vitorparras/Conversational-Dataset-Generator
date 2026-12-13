using Core.Host.Screens;
using Core.Persistence.People;

namespace Core.Host.Tests;

/// <summary>
/// The words of a grant ending (#596): what the grant says, read when the notice is shown; a notice whose grant can no longer be read still says that an access is ending, and the page of
/// the notices shows it instead of falling.
/// </summary>
public sealed class NoticeTextTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void EndingGrantSaysWhoWhereUntilWhenSinceWhenAndWhatFor()
    {
        var grant = new EndingGrant("zqx-dominio", "zqx-pessoa", "Anotação", new(2026, 11, 2, 15, 0, 0, TimeSpan.Zero), new(2026, 12, 20, 0, 0, 0, TimeSpan.Zero), "zqx-finalidade");

        var text = NoticeText.Of(new PersonNotice(1, NoticeCode.GrantEnding, SessionsEnded: null, Created, grant));

        Assert.Equal("O acesso de zqx-pessoa a zqx-dominio como Anotação termina em 19/12/2026. Vale desde 02/11/2026, para a finalidade: zqx-finalidade.", text);
    }

    [Fact]
    public void EndingNoticeWhoseGrantCannotBeReadStillSaysAnAccessIsEnding()
    {
        var text = NoticeText.Of(new PersonNotice(1, NoticeCode.GrantEnding, SessionsEnded: null, Created, Grant: null));

        Assert.Equal("Um acesso que você acompanha está perto do fim, mas a concessão não pôde ser lida.", text);
    }
}
