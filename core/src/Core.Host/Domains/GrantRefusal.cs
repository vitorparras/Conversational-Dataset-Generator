namespace Core.Host.Domains;

/// <summary>Why a grant, a renewal or a revocation was not written: the field it is about, none when it is about the whole, and the words; a conflict with the state answers 409.</summary>
/// <param name="Field">The name of the field refused; none when the refusal is about the whole.</param>
/// <param name="Reason">What is said, with its lead.</param>
/// <param name="Conflict">Whether the state of the grants refused it, not what was typed.</param>
public sealed record GrantRefusal(string? Field, string Reason, bool Conflict)
{
    internal const string GranteeField = "pessoa";
    internal const string FunctionField = "funcao";
    internal const string UntilField = "ate";
    internal const string PurposeField = "finalidade";
    internal const string TermField = "termo";
    internal const string Granting = "Nada foi concedido";
    internal const string Renewing = "Nada foi renovado";

    internal int Status => Conflict ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest;

    internal static GrantRefusal At(string? field, string lead, string reason, bool conflict = false) => new(field, $"{lead}: {reason}", conflict);
}
