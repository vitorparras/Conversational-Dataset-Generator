using System.Globalization;
using Core.Host.Domains;
using Core.Persistence.People;

namespace Core.Host.Screens;

/// <summary>
/// The words of each notice, fixed by its code: no detail of the chain reaches a notice, only the code, the number the act ended, and, for a grant ending (#596), what the grant it points to
/// says, read when the notice is shown, or, when it can no longer be read, that one is ending.
/// </summary>
internal static class NoticeText
{
    internal static string Of(PersonNotice notice) => notice.Code switch
    {
        NoticeCode.PasswordReset => PasswordReset(notice.SessionsEnded ?? 0),
        NoticeCode.DomainReadOnly => "A escrita nos domínios foi suspensa porque a cadeia de custódia não conferiu na última verificação. A leitura continua.",

        NoticeCode.GrantEnding => notice.Grant is { } grant ? GrantEnding(grant) : "Um acesso que você acompanha está perto do fim, mas a concessão não pôde ser lida.",
        _ => throw new ArgumentOutOfRangeException(nameof(notice), notice.Code, "The notice has a code the screen has no words for."),
    };

    private static string GrantEnding(EndingGrant grant) =>
        $"O acesso de {grant.Person} a {grant.Domain} como {grant.Function} termina em {GrantLine.Shown(GrantLine.LastDayOf(grant.ExpiresAt))}. "
        + $"Vale desde {GrantLine.Shown(DateOnly.FromDateTime(grant.GrantedAt.UtcDateTime))}" + (grant.Purpose is { } purpose ? $", para a finalidade: {purpose}." : ".");

    private static string PasswordReset(int ended) => "Sua senha foi reposta por quem administra o sistema. " + (ended switch
    {
        0 => "Nenhuma sessão estava aberta.",
        1 => "1 sessão aberta foi encerrada.",
        _ => string.Create(CultureInfo.InvariantCulture, $"{ended} sessões abertas foram encerradas."),
    });
}
