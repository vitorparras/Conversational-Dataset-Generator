using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Submissions;
using Core.Ingestion;
using Core.Persistence.Ingestion;
using Core.Platform.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using SubmissionFields = Core.Host.Screens.SubmissionFields;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The page of the submission when the sending met another one at the same time (escopo na issue #1116): the answer is 503, a trouble of the host and not of the file, and the page says
/// nothing was kept and the file can be sent again. A batch the database did not open because the domain does not exist or is not granted is answered as a route that does not
/// exist. The outcome of the service is given to the reply as the host gives it, with no database.
/// </summary>
public sealed class SubmissionCollidedReplyTests
{
    private const string Sending = "/zqx-envio-1116";

    [Fact]
    public async Task ASendingThatCollidedIsAnswered503WithThePageThatSaysToSendAgain()
    {
        var (status, page) = await AnsweredAsync(new SubmissionOutcome { Kind = SubmissionKind.Collided });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Contains(SubmissionTexts.Collided, page, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BatchOutcome.WithoutGrant)]
    [InlineData(BatchOutcome.DomainUnknown)]
    public async Task BatchNotOpenedForTheDomainIsAnsweredAsARouteThatDoesNotExist(BatchOutcome failure)
    {
        var (status, page) = await AnsweredAsync(new SubmissionOutcome { Kind = SubmissionKind.NotRecorded, Failure = failure });

        Assert.Equal((HttpStatusCode.NotFound, true), (status, WebUtility.HtmlDecode(page).Contains(NotFoundScreen.Title, StringComparison.Ordinal)));
    }

    private static async Task<(HttpStatusCode Status, string Page)> AnsweredAsync(SubmissionOutcome outcome)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var address = HostProcess.FreePlainAddress();
        var builder = CompositionRoot.ClosedBuilder(address.GetLeftPart(UriPartial.Authority));
        CompositionRoot.Compose(builder, ClosedConfiguration.Load(new ConfigurationSchema([HostConfiguration.Section])).View, fileLog: null);
        await using var app = builder.Build();
        _ = app.MapPost(Sending, (HttpContext context) => Reply(context, outcome)).WithMetadata(new SessionOpen("the test of the reply to a sending"));
        await app.StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = address };

        using var response = await client.PostAsync(new Uri(Sending, UriKind.Relative), content: null, cancellationToken);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private static IResult Reply(HttpContext context, SubmissionOutcome outcome) =>
        BatchSubmissionReply.Refused(
            context,
            new SubmissionFields.Choices([new ChoiceGroup.Option("1", "Zqx")], ["zqx-formato/1"], ["zqx"], 1),
            new SubmissionRead(
                new SubmissionRequest { DomainId = 1, AuthorId = 1, DeclaredForm = MaterialForm.Conversation, SourceFormat = "zqx-formato/1", Content = Stream.Null },
                HasFile: true),
            outcome);
}
