using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The registration of a person by the screen (#599), with the optional e-mail address (#635): the form calls the administration of the people, and a refusal is the same form again with the
/// error bound to its field and what was typed, never the password; a registration takes the browser to the list filtered by the name just registered.
/// </summary>
internal static class OperatorRegistration
{
    /// <summary>The password is read from the body of the post and goes to the registration, nowhere else: not to the page, the address nor the log.</summary>
    internal static async Task<IResult> RegisterAsync(
        HttpContext context, [FromServices] OperatorAdministration? staff, [FromServices] PersonEmails? emails)
    {
        if (staff is null || RequestReader.SessionOf(context) is not { } author)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var form = await RequestReader.FormAsync(context);
        var (name, function, email) = (ValueOf(form, OperatorFormScreen.NameField), ValueOf(form, OperatorFormScreen.FunctionField), AccountEmailEndpoint.Typed(form));
        if (email is { } given && !PersonEmails.IsAddress(given))
        {
            return Refused(context, name, function, email, new OperatorRefused(AccountEmailScreen.EmailField, AccountEmailScreen.Invalid), StatusCodes.Status400BadRequest);
        }

        var (made, password) = await staff.RegisterAsync(author, new NewPerson(name, function), ValueOf(form, OperatorFormScreen.SecretField), context.RequestAborted);
        var registered = OperatorAnswer.Registered(made, password);
        if (registered.Refusal is not { } refusal)
        {
            if (emails is not null)
            {
                await emails.SetAsync(registered.Id!.Value, email, context.RequestAborted);
            }

            RegisteredNotice.Issue(context.Response, registered.Id!.Value);
            return PageRedirect.Of(context, $"{ScreenPaths.Operators}?{OperatorsScreen.NameKey}={Uri.EscapeDataString(name)}");
        }

        return Refused(context, name, function, email, refusal, registered.Status);
    }

    /// <summary>The form again, with what was typed, never the password, and the refusal at its field.</summary>
    private static RazorComponentResult<ScreenFrame> Refused(HttpContext context, string name, string function, string? email, OperatorRefused refusal, int status)
    {
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(OperatorFormScreen.Name)] = name,
            [nameof(OperatorFormScreen.Function)] = function,
            [nameof(OperatorFormScreen.Email)] = email,
            [nameof(OperatorFormScreen.ErrorField)] = refusal.Field,
            [nameof(OperatorFormScreen.ErrorReason)] = refusal.Reason,
        };
        var page = ScreenResult.Of(context, typeof(OperatorFormScreen), OperatorFormScreen.Title, screen);
        page.StatusCode = status;
        return page;
    }

    private static string ValueOf(IFormCollection? form, string field) => form is null ? string.Empty : form[field].ToString();
}
