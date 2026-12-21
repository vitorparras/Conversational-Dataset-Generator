using Core.Persistence.Custody;

namespace Core.Persistence.Content.Assigning;

/// <summary>An act of assignment or removal for one person, which the chain records once whatever the number of items.</summary>
/// <param name="Author">Who acts: the system when the rule of the domain does.</param>
/// <param name="About">What the event is about: the item, the campaign opened or the grant written.</param>
/// <param name="DomainId">The domain, which the transaction already declared.</param>
/// <param name="PersonId">The person assigned.</param>
internal sealed record AssignmentAct(CustodyAuthor Author, CustodyItem About, int DomainId, long PersonId)
{
    /// <summary>The one item the act reaches; null when it reaches every item of the person in the domain.</summary>
    internal long? OnlyItem => About.Kind == CustodyItemKind.ItemText ? About.Id : null;
}
