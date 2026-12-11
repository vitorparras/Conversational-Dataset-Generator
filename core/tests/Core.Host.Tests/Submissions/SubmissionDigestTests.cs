using System.Text;
using Core.Host.Submissions;
using Core.Ingestion;
using Core.Persistence.Ingestion;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The digest the origin informed (issue 1119): optional, MD5 or SHA-1 with its algorithm, in the shape of the algorithm, kept in lowercase as informed; half of it, or one out of shape,
/// is a problem of the field, and nothing informed is no problem and no digest.
/// </summary>
public sealed class SubmissionDigestTests
{
    private const string Md5 = "0123456789abcdef0123456789abcdef";
    private const string Sha1 = "0123456789abcdef0123456789abcdef01234567";

    [Theory]
    [InlineData("md5", Md5, "md5", Md5)]
    [InlineData("sha1", Sha1, "sha1", Sha1)]
    [InlineData("md5", "  0123456789ABCDEF0123456789ABCDEF ", "md5", Md5)]
    public void DigestInTheShapeOfItsAlgorithmIsKeptWithItInLowercase(string algorithm, string typed, string kept, string digest)
    {
        var request = Request(algorithm, typed);

        Assert.Equal(((string?)null, new DeclaredDigest(kept, digest)), (SubmissionDigest.Problem(request), SubmissionDigest.Of(request)));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "   ")]
    public void NothingInformedIsNoProblemAndNoDigest(string? algorithm, string? typed)
    {
        var request = Request(algorithm, typed);

        Assert.Equal(((string?)null, (DeclaredDigest?)null), (SubmissionDigest.Problem(request), SubmissionDigest.Of(request)));
    }

    [Theory]
    [InlineData(null, Md5, "missing")]
    [InlineData("md5", null, "missing")]
    [InlineData("md5", "  ", "missing")]
    [InlineData("md5", Sha1, "invalid")]
    [InlineData("sha1", Md5, "invalid")]
    [InlineData("md5", "0123456789abcdef0123456789abcdeg", "invalid")]
    [InlineData("sha256", Md5, "invalid")]
    public void DigestHalfInformedOrOutOfTheShapeOfItsAlgorithmIsAProblemAndNoDigest(string? algorithm, string? typed, string code)
    {
        var request = Request(algorithm, typed);

        Assert.Equal((code, (DeclaredDigest?)null), (SubmissionDigest.Problem(request), SubmissionDigest.Of(request)));
    }

    private static SubmissionRequest Request(string? algorithm, string? digest) => new()
    {
        DomainId = 1,
        AuthorId = 1,
        DeclaredForm = MaterialForm.Conversation,
        SourceFormat = "zqx-formato/1",
        OriginUnknown = true,
        Content = new MemoryStream(Encoding.UTF8.GetBytes("zqx")),
        DigestAlgorithm = algorithm,
        DeclaredDigest = digest,
    };
}
