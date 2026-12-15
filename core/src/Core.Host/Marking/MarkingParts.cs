using Core.Annotation;
using Core.Host.Endpoints;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;

namespace Core.Host.Marking;

/// <summary>What an annotation is recorded with, by the route and by the screen alike.</summary>
/// <param name="Store">Writes the annotation with its event.</param>
/// <param name="Assignments">Says whether the item is assigned to the person.</param>
/// <param name="Reading">Opens the text a span is measured on, the reading recorded.</param>
/// <param name="Forms">What each load of the form served.</param>
/// <param name="Taxonomy">The version in force in the domain of the session.</param>
internal sealed record MarkingParts(Annotations Store, Assignments Assignments, ReadingDesk Reading, MarkingForms Forms, Taxonomy Taxonomy);
