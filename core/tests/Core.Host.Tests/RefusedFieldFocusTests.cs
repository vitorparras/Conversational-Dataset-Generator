using System.Text.RegularExpressions;
using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>
/// The field the server refused takes the focus of the keyboard on the forms that set a password (issue #1149): the change of the own password and the registration of a person. Only that
/// field asks for the focus, it is the one marked invalid and it points at its message; with nothing refused, the first field has it.
/// </summary>
public sealed class RefusedFieldFocusTests
{
    private static readonly Regex Focusing = new(@"<(?:input|select|textarea) [^>]*\bautofocus\b[^>]*>", RegexOptions.None, TimeSpan.FromSeconds(1));

    [Theory]
    [InlineData(PasswordScreen.Problem.None, "senha-atual")]
    [InlineData(PasswordScreen.Problem.Refused, "senha-atual")]
    [InlineData(PasswordScreen.Problem.EmptyReplacement, "senha-nova")]
    [InlineData(PasswordScreen.Problem.WeakReplacement, "senha-nova")]
    [InlineData(PasswordScreen.Problem.Mismatch, "senha-repetida")]
    [InlineData(PasswordScreen.Problem.NotWritten, "senha-atual")]
    public async Task TheChangeOfThePasswordGivesTheFocusToTheFieldRefused(PasswordScreen.Problem shown, string field)
    {
        var page = await ScreenPattern.RenderAsync(typeof(PasswordScreen), new Dictionary<string, object?> { [nameof(PasswordScreen.Shown)] = shown });

        Assert.Contains($"id=\"{field}\"", Assert.Single(Focusing.Matches(page)).Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWeakNewPasswordIsTheFieldInvalidWithItsMessageBoundToIt()
    {
        var page = await ScreenPattern.RenderAsync(typeof(PasswordScreen), new Dictionary<string, object?> { [nameof(PasswordScreen.Shown)] = PasswordScreen.Problem.WeakReplacement });

        var input = Assert.Single(Focusing.Matches(page)).Value;
        Assert.Contains("aria-invalid=\"true\"", input, StringComparison.Ordinal);
        Assert.Contains("aria-describedby=\"senha-nova-erro\"", input, StringComparison.Ordinal);
        Assert.Matches(new Regex("id=\"senha-nova-erro\"[^>]*>[^<]*pelo menos 15 caracteres", RegexOptions.None, TimeSpan.FromSeconds(1)), page);
    }

    [Theory]
    [InlineData(null, "pessoa-nome")]
    [InlineData(OperatorFormScreen.NameField, "pessoa-nome")]
    [InlineData(OperatorFormScreen.FunctionField, "pessoa-funcao")]
    [InlineData(OperatorFormScreen.SecretField, "pessoa-senha")]
    [InlineData(AccountEmailScreen.EmailField, "pessoa-email")]
    public async Task TheRegistrationGivesTheFocusToTheFieldRefused(string? refused, string field)
    {
        var page = await ScreenPattern.RenderAsync(typeof(OperatorFormScreen), new Dictionary<string, object?>
        {
            [nameof(OperatorFormScreen.ErrorField)] = refused,
            [nameof(OperatorFormScreen.ErrorReason)] = refused is null ? null : "Recusado.",
        });

        Assert.Contains($"id=\"{field}\"", Assert.Single(Focusing.Matches(page)).Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWeakInitialPasswordIsTheFieldInvalidWithItsMessageBoundToIt()
    {
        const string Weak = "A senha precisa ter pelo menos 15 caracteres e não pode ser uma das senhas comuns.";
        var page = await ScreenPattern.RenderAsync(typeof(OperatorFormScreen), new Dictionary<string, object?>
        {
            [nameof(OperatorFormScreen.ErrorField)] = OperatorFormScreen.SecretField,
            [nameof(OperatorFormScreen.ErrorReason)] = Weak,
        });

        var input = Assert.Single(Focusing.Matches(page)).Value;
        Assert.Contains("id=\"pessoa-senha\"", input, StringComparison.Ordinal);
        Assert.Contains("aria-invalid=\"true\"", input, StringComparison.Ordinal);
        Assert.Contains("aria-describedby=\"pessoa-senha-erro\"", input, StringComparison.Ordinal);
        Assert.Matches(new Regex($"id=\"pessoa-senha-erro\"[^>]*>[^<]*{Regex.Escape(Weak)}", RegexOptions.None, TimeSpan.FromSeconds(1)), page);
    }
}
