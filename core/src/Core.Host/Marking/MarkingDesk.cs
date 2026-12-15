using Core.Annotation;
using Core.Annotation.Suggesting;

namespace Core.Host.Marking;

/// <summary>What the routes of annotation work with in memory: the taxonomies the start loaded, the mechanism of suggestion in force and the loads of the form.</summary>
/// <param name="Taxonomies">The taxonomy of each domain, loaded at the start.</param>
/// <param name="Mechanism">The mechanism of suggestion the configuration chose.</param>
/// <param name="Forms">What each load of the form served.</param>
internal sealed record MarkingDesk(TaxonomiesInForce Taxonomies, SuggestionMechanism Mechanism, MarkingForms Forms);
