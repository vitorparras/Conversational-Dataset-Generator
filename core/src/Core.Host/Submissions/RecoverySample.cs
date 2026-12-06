using System.Text;

namespace Core.Host.Submissions;

/// <summary>
/// The fixed synthetic conversation a new installation submits so that the rehearsal of the recovery has something sealed to open (issue 862). The marker it names is the one the fake recognizer
/// answers to, so the sample is analyzed with it and with the real service.
/// </summary>
internal static class RecoverySample
{
    internal const string Format = "cdg-conversa/1";

    // Not interpolated: the pinned semgrep cannot parse an interpolated raw string.
    private const string Material = /*lang=json,strict*/ """
        {"formato":"cdg-conversa/1","mensagens":[
        {"id":"m1","remetente":"REMETENTE_A","instante":"2026-01-01T12:00:00Z","texto":"Amostra do ensaio de recuperação com ZQX-FAKE-PERSON."},
        {"id":"m2","remetente":"REMETENTE_B","instante":"2026-01-01T12:01:00Z","texto":"Resposta da amostra com ZQX-FAKE-PERSON."}]}
        """;

    /// <summary>The conversation as the stream of a file.</summary>
    internal static MemoryStream Open() => new(Encoding.UTF8.GetBytes(Material));
}
