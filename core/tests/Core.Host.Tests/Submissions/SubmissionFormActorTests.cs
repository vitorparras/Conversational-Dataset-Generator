using System.Text;
using Core.Host.Endpoints;
using Core.Persistence.Content;
using Microsoft.AspNetCore.Http;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// A sending through the screen acts for the person signed in, whatever fields it carries: no field of the form names an actor, so a request cannot declare a work of the system,
/// which only the command of the recovery sample does (#115).
/// </summary>
public sealed class SubmissionFormActorTests
{
    private const string Boundary = "zqx-fronteira";

    [Fact]
    public async Task FieldsThatNameAWorkOfTheSystemLeaveTheSendingActingForThePersonSignedIn()
    {
        var context = new DefaultHttpContext();
        context.Request.ContentType = $"multipart/form-data; boundary={Boundary}";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(Form(
            ("domain", "1"), ("actor", "system:recovery_rehearsal"), ("Actor", "system:recovery_rehearsal"), ("OfTheRehearsal", "true"), ("app.actor", "system:copy"))));

        var read = await SubmissionForm.ReadAsync(context.Request, 7, TestContext.Current.CancellationToken);

        Assert.Equal(ContentActor.Person(7), read!.Request.Actor);
    }

    private static string Form(params (string Name, string Value)[] fields) =>
        string.Concat(fields.Select(field => $"--{Boundary}\r\nContent-Disposition: form-data; name=\"{field.Name}\"\r\n\r\n{field.Value}\r\n")) + $"--{Boundary}--\r\n";
}
