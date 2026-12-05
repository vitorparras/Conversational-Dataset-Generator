using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The page that makes the first person of the installation (issue 759), open because nobody can have a session yet. Once someone is registered its address is answered as one that does not exist.
/// The code and the passwords are read from the body of the post and are never written back; a refusal is the same page with the name typed.
/// </summary>
internal static class FirstOperatorEndpoint
{
    /// <summary>Takes the route away from a request when the offer is closed, before any gate looks at it, so that every method gets what an address nobody serves gets.</summary>
    internal static void Use(IApplicationBuilder app) =>
        _ = app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(ScreenPaths.FirstOperator, StringComparison.OrdinalIgnoreCase)
                && !await context.RequestServices.GetRequiredService<FirstOperatorOffer>().OpenAsync(context.RequestAborted).ConfigureAwait(false))
            {
                context.SetEndpoint(null);
            }

            await next(context).ConfigureAwait(false);
        });

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.FirstOperator, Form).WithMetadata(new SessionOpen("the page that makes the first person, when nobody can have a session"));
        _ = endpoints.MapPost(ScreenPaths.FirstOperator, CreateAsync).WithMetadata(new SessionOpen("the form that makes the first person, when nobody can have a session"));
    }

    private static RazorComponentResult<ScreenFrame> Form(HttpContext context) => ScreenResult.Of(context, typeof(FirstOperatorScreen), FirstOperatorScreen.Title);

    private static async Task<IResult> CreateAsync(HttpContext context, [FromServices] FirstOperatorOffer offer)
    {
        var form = await RequestReader.FormAsync(context);
        var name = ValueOf(form, FirstOperatorScreen.NameField);
        var password = ValueOf(form, FirstOperatorScreen.SecretField);
        if (password != ValueOf(form, FirstOperatorScreen.RepeatField))
        {
            return Refused(context, name, new OperatorRefused(FirstOperatorScreen.RepeatField, PasswordChangeWords.Mismatch), StatusCodes.Status400BadRequest);
        }

        var made = await offer.CreateAsync(ValueOf(form, FirstOperatorScreen.CodeField), name, password, context.RequestAborted);
        if (made is null)
        {
            return Refused(context, name, new OperatorRefused(FirstOperatorScreen.CodeField, FirstOperatorScreen.WrongCode), StatusCodes.Status400BadRequest);
        }

        // The loser of a race may meet the chain busy instead of the person the winner made; once someone is registered it is told what any late comer is told.
        if (made.Outcome is PersonOutcome.Done or PersonOutcome.RegistryNotEmpty || (made.Outcome == PersonOutcome.ChainBusy && !await offer.OpenAsync(context.RequestAborted)))
        {
            return PageRedirect.Of(context, ScreenPaths.SignIn);
        }

        var (refusal, status) = OperatorAnswer.RefusalOf(made);
        return Refused(context, name, refusal, status);
    }

    private static RazorComponentResult<ScreenFrame> Refused(HttpContext context, string name, OperatorRefused refusal, int status)
    {
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(FirstOperatorScreen.Name)] = name,
            [nameof(FirstOperatorScreen.ErrorField)] = refusal.Field,
            [nameof(FirstOperatorScreen.ErrorReason)] = refusal.Reason,
        };
        var page = ScreenResult.Of(context, typeof(FirstOperatorScreen), FirstOperatorScreen.Title, screen);
        page.StatusCode = status;
        return page;
    }

    private static string ValueOf(IFormCollection? form, string field) => form is null ? string.Empty : form[field].ToString();
}
