using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Submissions;
using Core.Ingestion;
using Core.Platform.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using SubmissionFields = Core.Host.Screens.SubmissionFields;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The page of the submission when the sending met another one at the same time (escopo na issue #1116): the answer is 503, a trouble of the host and not of the file, and the page says
/// nothing was kept and the file can be sent again. The outcome of the service is given to the reply as the host gives it, with no database.
/// </summary>
public sealed class SubmissionCollidedReplyTests
{
    private const string Sending = "/zqx-envio-1116";

    [Fact]
    public async Task ASendingThatCollidedIsAnswered503WithThePageThatSaysToSendAgain()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var address = HostProcess.FreePlainAddress();
        var builder = CompositionRoot.ClosedBuilder(address.GetLeftPart(UriPartial.Authority));
        CompositionRoot.Compose(builder, ClosedConfiguration.Load(new ConfigurationSchema([HostConfiguration.Section])).View, fileLog: null);
        await using var app = builder.Build();
        _ = app.MapPost(Sending, Collided).WithMetadata(new SessionOpen("the test of the collided sending"));
        await app.StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = address };

        using var response = await client.PostAsync(new Uri(Sending, UriKind.Relative), content: null, cancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains(SubmissionTexts.Collided, await response.Content.ReadAsStringAsync(cancellationToken), StringComparison.Ordinal);
    }

    private static IResult Collided(HttpContext context) =>
        BatchSubmissionReply.Refused(
            context,
            new SubmissionFields.Choices([new ChoiceGroup.Option("1", "Zqx")], ["zqx-formato/1"], ["zqx"], 1),
            new SubmissionRead(
                new SubmissionRequest { DomainId = 1, AuthorId = 1, DeclaredForm = MaterialForm.Conversation, SourceFormat = "zqx-formato/1", Content = Stream.Null },
                HasFile: true),
            new SubmissionOutcome { Kind = SubmissionKind.Collided });
}
