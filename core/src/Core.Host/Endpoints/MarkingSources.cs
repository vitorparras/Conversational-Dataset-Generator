using Core.Host.Marking;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Content.Reporting;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>What the screen of annotation reads, shows its form and records from, each from the services of the host; a host without them shows the text with no form to fill.</summary>
internal sealed record MarkingSources(
    [FromServices] ReadingDesk? Desk = null, [FromServices] MarkingDesk? Marking = null, [FromServices] OpenedForms? Opened = null, [FromServices] Annotations? Store = null,
    [FromServices] Assignments? Assignments = null, [FromServices] AnnotationDrafts? Drafts = null, [FromServices] CodebookDesk? Codebook = null,
    [FromServices] PersonalDataReports? Reports = null, [FromServices] ILogger<MarkingSources>? Log = null, [FromServices] Campaigns? Campaigns = null);
