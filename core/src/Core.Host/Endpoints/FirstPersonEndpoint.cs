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
internal static class FirstPersonEndpoint
{
    /// <summary>Takes the route away from a request when the offer is closed, before any gate looks at it, so that every method gets what an address nobody serves gets.</summary>
    internal static void Use(IApplicationBuilder app) =>
        _ = app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(ScreenPaths.FirstPerson, StringComparison.OrdinalIgnoreCase)
                && !await context.RequestServices.GetRequiredService<FirstPersonOffer>().OpenAsync(context.RequestAborted).ConfigureAwait(false))
            {
                context.SetEndpoint(null);
            }

            await next(context).ConfigureAwait(false);
        });

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.FirstPerson, Form).WithMetadata(new SessionOpen("the page that makes the first person, when nobody can have a session"));
        _ = endpoints.MapPost(ScreenPaths.FirstPerson, CreateAsync).WithMetadata(new SessionOpen("the form that makes the first person, when nobody can have a session"));
    }

    private static RazorComponentResult<ScreenFrame> Form(HttpContext context) => ScreenResult.Of(context, typeof(FirstPersonScreen), FirstPersonScreen.Title);

    private static async Task<IResult> CreateAsync(HttpContext context, [FromServices] FirstPersonOffer offer)
    {
        var form = await RequestReader.FormAsync(context);
        var name = ValueOf(form, FirstPersonScreen.NameField);
        var password = ValueOf(form, FirstPersonScreen.SecretField);
        if (password != ValueOf(form, FirstPersonScreen.RepeatField))
        {
            return Refused(context, name, new OperatorRefused(FirstPersonScreen.RepeatField, PasswordChangeWords.Mismatch), StatusCodes.Status400BadRequest);
        }

        var made = await offer.CreateAsync(ValueOf(form, FirstPersonScreen.CodeField), name, password, context.RequestAborted);
        if (made is null)
        {
            return Refused(context, name, new OperatorRefused(FirstPersonScreen.CodeField, FirstPersonScreen.WrongCode), StatusCodes.Status400BadRequest);
        }

        if (made.Outcome is PersonOutcome.Done or PersonOutcome.RegistryNotEmpty)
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
            [nameof(FirstPersonScreen.Name)] = name,
            [nameof(FirstPersonScreen.ErrorField)] = refusal.Field,
            [nameof(FirstPersonScreen.ErrorReason)] = refusal.Reason,
        };
        var page = ScreenResult.Of(context, typeof(FirstPersonScreen), FirstPersonScreen.Title, screen);
        page.StatusCode = status;
        return page;
    }

    private static string ValueOf(IFormCollection? form, string field) => form is null ? string.Empty : form[field].ToString();
}
