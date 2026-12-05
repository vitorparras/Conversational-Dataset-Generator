using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>
/// The first person made by the screen (issue 759), in process and over a real database: only with the code of the start, once, and afterwards the address answers as one that does not exist.
/// </summary>
public sealed class FirstPersonPageTests
{
    private const string Missing = "/zqx-nao-existe-7590";
    private const string Html = "text/html";

    [Fact]
    public async Task Ca1AnotherCodeMakesNobodyAndGivesBackTheNameAlone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: false, cancellationToken);
        var wrong = $"ZQX{Guid.NewGuid():N}";

        var refused = await CreateAsync(entry, wrong, cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(FirstPersonScreen.WrongCode, refused.Text, StringComparison.Ordinal);
        Assert.Contains($"value=\"{entry.Name}\"", refused.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(wrong, refused.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(entry.Password, refused.Text, StringComparison.Ordinal);
        Assert.Equal(["0"], await PeopleAsync(entry));
    }

    [Fact]
    public async Task Ca3TheCodeMakesTheAdministratorWhoThenEntersAndIsInNoAddressPageNorChain()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: false, cancellationToken);

        var made = await CreateAsync(entry, $" {entry.Code.ToUpperInvariant()} ", cancellationToken);
        var entered = await PostAsync(entry, ScreenPaths.SignIn, [(SignInScreen.NameField, entry.Name), (SignInScreen.SecretField, entry.Password)], cancellationToken);

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.SignIn), (made.Status, made.Location));
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Home), (entered.Status, entered.Location));
        var kept = await entry.Database.FirstColumnAsOwnerAsync("SELECT to_jsonb(e)::text FROM public.custody_event e UNION ALL SELECT to_jsonb(c)::text FROM public.person_change c");
        Assert.NotEmpty(kept);
        Assert.DoesNotContain(entry.Code, string.Concat(made.Location, made.Text, entered.Text, string.Concat(kept)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Ca3ARefusalSpendsNoCode()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: false, cancellationToken);

        var mismatch = await CreateAsync(entry, entry.Code, cancellationToken, repeated: "zqx-outra");
        var blank = await PostAsync(entry, ScreenPaths.FirstPerson, [(FirstPersonScreen.CodeField, entry.Code), (FirstPersonScreen.NameField, entry.Name)], cancellationToken);
        var made = await CreateAsync(entry, entry.Code, cancellationToken);

        Assert.Equal([HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.SeeOther], [mismatch.Status, blank.Status, made.Status]);
        Assert.Equal(["1"], await PeopleAsync(entry));
    }

    [Theory]
    [InlineData("GET", true)]
    [InlineData("GET", false)]
    [InlineData("POST", true)]
    [InlineData("POST", false)]
    [InlineData("PUT", false)]
    public async Task Ca2WithSomeoneRegisteredTheAddressAnswersAsOneThatDoesNotExist(string method, bool asPage)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: true, cancellationToken);

        foreach (var identifier in new[] { null, entry.Host.SeedSession() })
        {
            var closed = await AskAsync(entry, new Asked(method, ScreenPaths.FirstPerson, asPage, identifier), cancellationToken);
            var missing = await AskAsync(entry, new Asked(method, Missing, asPage, identifier), cancellationToken);

            Assert.Equal(missing, closed);
            Assert.Equal(asPage && identifier is null ? HttpStatusCode.SeeOther : HttpStatusCode.NotFound, closed.Status);
        }
    }

    [Fact]
    public async Task Ca3TheCodeUsedIsWorthNothingEvenIfTheRegistryIsEmptiedWhileTheHostRuns()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var entry = await EntryPagesHost.StartAsync(withPerson: false, cancellationToken);
        _ = await CreateAsync(entry, entry.Code, cancellationToken);

        await entry.Database.ExecuteAsSuperuserAsync("SET session_replication_role = replica; DELETE FROM public.person");
        var again = await AskAsync(entry, new Asked("GET", ScreenPaths.FirstPerson, AsPage: false, Identifier: null), cancellationToken);
        _ = await CreateAsync(entry, entry.Code, cancellationToken);

        Assert.Equal((HttpStatusCode.NotFound, "0"), (again.Status, Assert.Single(await PeopleAsync(entry))));
    }

    private static Task<IReadOnlyList<string>> PeopleAsync(EntryPagesHost entry) => entry.Database.FirstColumnAsOwnerAsync("SELECT count(*)::text FROM public.person");

    private static Task<Answer> CreateAsync(EntryPagesHost entry, string code, CancellationToken cancellationToken, string? repeated = null) =>
        PostAsync(
            entry,
            ScreenPaths.FirstPerson,
            [
                (FirstPersonScreen.CodeField, code), (FirstPersonScreen.NameField, entry.Name),
                (FirstPersonScreen.SecretField, entry.Password), (FirstPersonScreen.RepeatField, repeated ?? entry.Password),
            ],
            cancellationToken);

    private static async Task<Answer> PostAsync(EntryPagesHost entry, string route, (string Name, string Value)[] fields, CancellationToken cancellationToken)
    {
        var form = new HttpRequestMessage(HttpMethod.Post, new Uri(route, UriKind.Relative)) { Content = new FormUrlEncodedContent(fields.ToDictionary(field => field.Name, field => field.Value)) };
        form.Headers.Accept.ParseAdd(Html);
        using var response = await entry.Host.SendAsync(form, identifier: null, encrypted: true, cancellationToken);
        return await AnswerOfAsync(response, cancellationToken);
    }

    private static async Task<Answer> AskAsync(EntryPagesHost entry, Asked asked, CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(new HttpMethod(asked.Method), new Uri(asked.Route, UriKind.Relative));
        request.Headers.Accept.ParseAdd(asked.AsPage ? Html : "application/json");
        request.Content = asked.Method == "GET" ? null : new FormUrlEncodedContent([new("zqx", "1")]);
        using var response = await entry.Host.SendAsync(request, asked.Identifier, encrypted: true, cancellationToken);
        return await AnswerOfAsync(response, cancellationToken);
    }

    private static async Task<Answer> AnswerOfAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        new(response.StatusCode, response.Headers.Location?.OriginalString, await response.Content.ReadAsStringAsync(cancellationToken));

    private sealed record Asked(string Method, string Route, bool AsPage, string? Identifier);

    private sealed record Answer(HttpStatusCode Status, string? Location, string Text);
}
