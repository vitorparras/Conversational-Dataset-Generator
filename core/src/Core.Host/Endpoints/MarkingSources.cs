using Core.Host.Marking;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>What the screen of annotation reads and shows its form from, each from the services of the host; a host without them shows the text with no form to fill.</summary>
internal sealed record MarkingSources([FromServices] ReadingDesk? Desk = null, [FromServices] MarkingDesk? Marking = null, [FromServices] OpenedForms? Opened = null);
