using Core.Ingestion;
using Core.Persistence.Content;

namespace Core.Host.Submissions;

/// <summary>What the person who submits gives the service: where it goes, in which form and format, under which condition, and the stream of the file with the name it came with.</summary>
internal sealed record SubmissionRequest
{
    /// <summary>The domain the batch belongs to.</summary>
    internal required int DomainId { get; init; }

    /// <summary>The person of the session, who is the author of the opening of the batch.</summary>
    internal required long AuthorId { get; init; }

    /// <summary>The form the material is declared as.</summary>
    internal required MaterialForm DeclaredForm { get; init; }

    /// <summary>The format of the file, as a reader names its own.</summary>
    internal required string SourceFormat { get; init; }

    /// <summary>The condition of origin the material comes under; null when none is declared, and the batch then takes the most restrictive one.</summary>
    internal string? Condition { get; init; }

    /// <summary>Where the material came from, in the words of whoever submits; required unless <see cref="OriginUnknown" /> is set, and kept sealed, never in a log or an export.</summary>
    internal string? Origin { get; init; }

    /// <summary>The explicit choice of saying the origin is unknown, which is a valid answer; it excludes <see cref="Origin" />.</summary>
    internal bool OriginUnknown { get; init; }

    /// <summary>The code of the algorithm of the digest the origin informed, <c>md5</c> or <c>sha1</c>; null when none was informed.</summary>
    internal string? DigestAlgorithm { get; init; }

    /// <summary>The digest the origin informed for the file, as typed; kept as informed, never checked against the file.</summary>
    internal string? DeclaredDigest { get; init; }

    /// <summary>The stream of the file; the service reads it and never past the limit.</summary>
    internal required Stream Content { get; init; }

    /// <summary>The name the file came with, which decides nothing, is not kept and is not answered.</summary>
    internal string? ReceivedName { get; init; }

    /// <summary>The request of the fixed synthetic sample of the recovery, under the most restrictive condition of the installation.</summary>
    /// <param name="domainId">The domain the batch belongs to.</param>
    /// <param name="authorId">The person who opens the batch.</param>
    internal static SubmissionRequest OfRecoverySample(int domainId, long authorId) => new()
    {
        DomainId = domainId,
        AuthorId = authorId,
        DeclaredForm = MaterialForm.Conversation,
        SourceFormat = RecoverySample.Format,
        Origin = "amostra sintética do ensaio de recuperação",
        Content = RecoverySample.Open(),
        OfTheRehearsal = true,
    };

    /// <summary>Who the writings of the submission act for: the person who sends it or, for the synthetic sample of the recovery alone, the rehearsal, which no form sets.</summary>
    internal ContentActor Actor => OfTheRehearsal ? ContentActor.Of(SystemWork.RecoveryRehearsal) : ContentActor.Person(AuthorId);

    // Set by the request of the recovery sample only, which the command asks for; the form of the screen builds its request without it (#115).
    private bool OfTheRehearsal { get; init; }
}
