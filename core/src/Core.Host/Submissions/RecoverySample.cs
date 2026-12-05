using System.Text;
using Core.Ingestion;

namespace Core.Host.Submissions;

/// <summary>
/// The fixed synthetic conversation a new installation submits so that the rehearsal of the recovery has something sealed to open (issue 862). The marker it names is the one the fake recognizer
/// answers to, so the sample is analyzed with it and with the real service.
/// </summary>
internal static class RecoverySample
{
    private const string Format = "cdg-conversa/1";

    private const string Conversation = $$"""
        {"formato":"{{Format}}","mensagens":[
        {"id":"m1","remetente":"REMETENTE_A","instante":"2026-01-01T12:00:00Z","texto":"Amostra do ensaio de recuperação com ZQX-FAKE-PERSON."},
        {"id":"m2","remetente":"REMETENTE_B","instante":"2026-01-01T12:01:00Z","texto":"Resposta da amostra com ZQX-FAKE-PERSON."}]}
        """;

    /// <summary>The request that submits the sample, under the most restrictive condition of the installation.</summary>
    /// <param name="domainId">The domain the batch belongs to.</param>
    /// <param name="authorId">The person who opens the batch.</param>
    internal static SubmissionRequest RequestOf(int domainId, long authorId) => new()
    {
        DomainId = domainId,
        AuthorId = authorId,
        DeclaredForm = MaterialForm.Conversation,
        SourceFormat = Format,
        Origin = "amostra sintética do ensaio de recuperação",
        Content = new MemoryStream(Encoding.UTF8.GetBytes(Conversation)),
    };
}
