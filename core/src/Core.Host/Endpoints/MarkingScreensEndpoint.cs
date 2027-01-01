using System.Globalization;
using Core.Annotation;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Content.Reading;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Core.Host.Endpoints;

/// <summary>
/// The screen that reads an item to annotate (issue 126), for the annotation of the domain of work: the material of the item in its shape, by blocks of a fixed size (P22), the block,
/// the search, the order and the author posted by the forms the region swaps (P23, decision 0051), as the stock reads its item. The address shows the outline and opens no text, so
/// that a page opened again, from the history or a reload, records no reading nobody asked for. Every item whose text a post shows, or searches, is a reading the chain records before
/// the text is opened. Only an item in the queue of the person is reached, and one they recorded leaves it; the rest of its material comes along as context. The form beside the text
/// posts here too, and records through the same way as the route of annotation.
/// </summary>
internal static class MarkingScreensEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.MarkingItem, PageAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Annotation));
        _ = endpoints.MapPost(ScreenPaths.MarkingItem, ReadAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Annotation));
        _ = endpoints.MapGet(ScreenPaths.MarkingCriteria, CriteriaAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Annotation));
        _ = endpoints.MapGet(ScreenPaths.MarkingGlossary, GlossaryAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Annotation));
        _ = endpoints.MapPost(ScreenPaths.MarkingGlossary, GlossaryAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Annotation));
    }

    private static Task<IResult> PageAsync(long id, HttpContext context, [AsParameters] MarkingSources sources) => ShowAsync(id, context, sources, form: null);

    private static async Task<IResult> ReadAsync(long id, HttpContext context, [AsParameters] MarkingSources sources) =>
        await RequestReader.FormAsync(context) is { } form ? await ShowAsync(id, context, sources, form) : ScreenResult.NotFound(context);

    // An item not in the queue of the person, of another domain or of a batch not accepted answers as an address that does not exist, and reads nothing; telling one from none would tell of what is not theirs.
    private static async Task<IResult> ReachingAsync(long id, HttpContext context, MarkingSources sources, Func<Reached, Task<IResult>> step)
    {
        if (sources.Desk is not { } desk)
        {
            return ScreenResult.Unavailable(context);
        }

        var active = await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync);
        if (id <= 0 || active is not { Id: var domain } || RequestReader.SessionOf(context) is not { } reader)
        {
            return ScreenResult.NotFound(context);
        }

        var (outline, reach) = await desk.ReachedAsync(reader, domain, id, context.RequestAborted);
        var open = sources.Campaigns is { } campaigns ? await campaigns.CurrentAsync(new CampaignAct(domain, reader), context.RequestAborted) : null;
        var target = new ServedForm(reader, domain, id) { DraftCookie = sources.Opened is { } forms ? DraftCookie.NameOf(forms.Secret, reader, id) : null, Campaign = open?.Id, Suggests = open is { Suggests: true } };
        if (outline is not null)
        {
            return await step(new Reached(desk, target, outline) { WholeAlone = reach == ItemReach.ForTheWhole });
        }

        var form = await RequestReader.FormAsync(context);
        if (form is not null && form[MaterialText.ActKey] == MarkingForm.RecordAct && await RecordedBeforeAsync(context, sources, target, form) is { } before)
        {
            return before;
        }

        if (await GivenBackAsync(context, sources, target, form) is { } given)
        {
            return given;
        }

        await ScreenGate.RefusedAsync(context, AccessRefusal.NotReached);
        return ScreenResult.NotFound(context);
    }

    // A form the person opened in an earlier campaign, whose item the open one did not give them: what they marked comes back, with nothing read, and nothing said of whose the item is.
    private static async Task<IResult?> GivenBackAsync(HttpContext context, MarkingSources sources, ServedForm target, IFormCollection? form)
    {
        if (form is null || form[MaterialText.ActKey] != MarkingForm.RecordAct
            || await MarkingFormPost.OfAnotherCampaignAsync(sources, target, form) is not { } marked)
        {
            return null;
        }

        var page = ScreenResult.Of(
            context, typeof(MarksGivenBackScreen), MarkingScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(MarksGivenBackScreen.Shown)] = marked });
        page.StatusCode = StatusCodes.Status409Conflict;
        return page;
    }

    // The decisions of criterion in force now, in the place of the text of the item, which this address never opens; the form beside them is the one the page already has.
    private static Task<IResult> CriteriaAsync(long id, HttpContext context, [AsParameters] MarkingSources sources) => ReachingAsync(id, context, sources, async reached =>
    {
        var (target, shown) = await ClosedAsync(reached, form: null, context.RequestAborted);
        var read = sources.Codebook is { } desk ? await desk.ReadCriteriaAsync(target.Reader, target.Domain, context.RequestAborted) : null;
        var criteria = new CriteriaList.View(read, context.Request.Query.ContainsKey(CriteriaList.ReplacedKey)) { At = sources.Codebook?.Time.GetUtcNow() ?? default };
        return Shown(context, shown with { Form = await FormOfAsync(context, sources, target, form: null), Criteria = criteria });
    });

    // The glossary in the place of the text of the item, as the decisions are; what is searched in it is posted, and the form the page already has is then named by the post. Only the list
    // of words asked for a doubt opens the texts of the items of the person in the block, and a post of it sent again raises nothing.
    private static Task<IResult> GlossaryAsync(long id, HttpContext context, [AsParameters] MarkingSources sources) => ReachingAsync(id, context, sources, async reached =>
    {
        var form = await RequestReader.FormAsync(context);
        var asked = MarkingDoubt.IsAsked(form);
        var (target, shown) = await ClosedAsync(reached, asked ? form : null, context.RequestAborted);
        shown = shown with { Form = await FormOfAsync(context, sources, target, form), Glossary = await GlossaryScreensEndpoint.ConsultedAsync(context, sources.Codebook, target.Domain) };
        if (!asked || shown.Form is not { } opened)
        {
            return Shown(context, shown with { View = MarkingAsked.AtLastBlock(shown.View, shown.Form?.Read), DoubtRaised = context.Request.Query.ContainsKey(MarkingDoubt.RaisedMark) });
        }

        return await ReadingAsync(context, sources, target, form!, shown, async current => await MarkingDoubt.AnsweredAsync(sources, target, opened.Read, form!, context.RequestAborted) switch
        {
            null => ScreenResult.NotFound(context),
            DoubtWords.Standing.Raised => PageRedirect.Of(context, MarkingDoubt.RaisedAddressOf(id, opened.Opening)),
            DoubtWords.Standing.FunctionLost => Shown(context, current with { Doubt = DoubtWords.Standing.FunctionLost }),
            { } doubt => await OpenedAsync(context, sources, target, current with { Doubt = doubt }),
        });
    });

    // The page of the item with no text opened, and whom and what the form of the page is for.
    private static async Task<(ServedForm Target, Page Shown)> ClosedAsync(Reached reached, IFormCollection? form, CancellationToken cancellationToken)
    {
        var (desk, asked, outline) = reached;
        var all = outline.Parts.Select(part => part.ItemId).ToList();
        var view = MarkingAsked.ViewOf(asked.Item ?? 0, outline, form);
        var shown = MarkingSupport.ShownIn(view).ToList();
        var mine = await desk.MineAmongAsync(asked.Reader, asked.Domain, shown, cancellationToken);
        view = view with { Readings = await desk.ReadingsAsync(asked.Reader, asked.Domain, (all, view.Target), cancellationToken) ?? 0, ReadOnly = [.. shown.Except(mine)] };
        return (asked with { Material = WholeMaterialRule.Admits(view.Form, view.Total) ? view.BatchId : null }, new Page(view, null, all) { WholeAlone = reached.WholeAlone });
    }

    // The form the page already has, named by what either of its forms posts or by the address a region is swapped by, with the draft kept of it; a page loaded by its address waits for the
    // last sending the browser made of the item. A swap asked by the script takes only the region, and the boxes of the page stay as they were.
    private static async Task<MarkingForm.View?> FormOfAsync(HttpContext context, MarkingSources sources, ServedForm target, IFormCollection? form)
    {
        var opening = form is null ? context.Request.Query[MaterialText.OpeningKey].FirstOrDefault() : form[MaterialText.OpeningKey].Concat(form[MarkingForm.OpeningField]).FirstOrDefault();
        if (MarkingFormPage.Reopen(sources, target, opening) is not { } view)
        {
            return null;
        }

        var whole = context.Request.Headers["Sec-Fetch-Dest"] != "empty";
        var awaited = whole && form is null && !await DraftCookie.ArrivedAsync(context, sources, target, view.Read.Orders);
        view = await MarkingDraftEndpoint.ResumedAsync(sources, target, view with { Awaited = awaited }, LevelAsked(context), context.RequestAborted) ?? view;
        if (whole || view.Read.Of(view.Read.Whole).Showed is null)
        {
            view.Read.Shows(view.Given);
        }

        return await ShownAsync(sources, target, view with { Removed = form?.ContainsKey(SupportList.RemoveField) is true }, context.RequestAborted);
    }

    // The form as it may be shown: what is recorded is judged by the taxonomy in force, and only the examples withheld are left out of it.
    private static async Task<MarkingForm.View> ShownAsync(MarkingSources sources, ServedForm target, MarkingForm.View view, CancellationToken cancellationToken) =>
        sources.Codebook is { } desk ? view with { InForce = (await desk.ShownAsync(target.Domain, view.InForce, cancellationToken)).Shown } : view;

    // The level the notice of the marks kept at the other one leads to.
    private static bool? LevelAsked(HttpContext context) => context.Request.Query[MarkingForm.LevelField].ToString() switch
    {
        MarkingForm.WholeLevel => true,
        MarkingForm.ItemLevel => false,
        _ => null,
    };

    // A post whose page saw fewer readings than the chain holds was sent again, by a reload or a resubmission: it answers 409 with the outline and the button, and reads nothing.
    private static Task<IResult> ShowAsync(long id, HttpContext context, MarkingSources sources, IFormCollection? form) => ReachingAsync(id, context, sources, async reached =>
    {
        var (target, shown) = await ClosedAsync(reached, form, context.RequestAborted);
        if (form is not null && string.Equals(form[MaterialText.ActKey], MarkingForm.RecordAct, StringComparison.Ordinal))
        {
            var posted = await PostedAsync(context, sources, target, form);
            return posted is { Recorded: null, Refused: null } && await RecordedBeforeAsync(context, sources, target, form) is { } before ? before : Answer(context, shown, form, posted);
        }

        // A piece of the support removed from its list shows the page again, as a load of it: what was marked is kept first, under the same opening, and no text is opened.
        var removed = form?.ContainsKey(SupportList.RemoveField) is true;
        if (removed && await MarkingDraftEndpoint.KeepSentAsync(sources, target, form!, context.RequestAborted) is not (DraftOutcome.Kept or DraftOutcome.Superseded))
        {
            return ScreenResult.Unavailable(context);
        }

        shown = shown with { Form = await FormOfAsync(context, sources, target, form) };
        if (form is null || removed)
        {
            return Shown(context, shown with { Reported = context.Request.Query.ContainsKey(MarkingReport.SentMark) });
        }

        if (shown.Form is { } opened && MarkingReport.IsAsked(form))
        {
            switch (await MarkingReport.AnsweredAsync(sources, target, opened.Read, form, context.RequestAborted))
            {
                case null:
                    return ScreenResult.NotFound(context);
                case { Standing: ReportRegion.Standing.WithoutGrant }:
                    return ScreenResult.WithoutGrant(context, ReportRegion.WithoutGrant);
                case { Standing: ReportRegion.Standing.Sent }:
                    return PageRedirect.Of(context, MarkingReport.SentAddressOf(id, opened.Opening));
                case { } report:
                    shown = shown with { Report = report };
                    break;
            }
        }

        return await ReadingAsync(context, sources, target, form, shown, current => OpenedAsync(context, sources, target, current));
    });

    // What reads the texts asked by a post, after the ones of the person on the material that came before: of two posts of the same page at once, the second finds the readings of the first.
    // Without a count the person lost the grant since the gate: the opening refuses it, and nothing says the page was sent again.
    private static Task<IResult> ReadingAsync(HttpContext context, MarkingSources sources, ServedForm target, IFormCollection form, Page shown, Func<Page, Task<IResult>> read)
    {
        return sources.Opened is { } opened ? opened.ReadingAsync(target.Reader, shown.View.BatchId, StepAsync) : StepAsync();
        async Task<IResult> StepAsync()
        {
            var readings = await sources.Desk!.ReadingsAsync(target.Reader, target.Domain, (shown.Items, shown.View.Target), context.RequestAborted);
            var current = shown with { View = shown.View with { Readings = readings ?? shown.View.Readings } };
            return readings is null || IsOfThisPage(form, current) ? await read(current) : Repeated(context, current);
        }
    }

    private static bool IsOfThisPage(IFormCollection form, Page shown) =>
        long.TryParse(form[MaterialText.SeenKey], NumberStyles.None, CultureInfo.InvariantCulture, out var seen) && seen == shown.View.Readings;

    // The page stops sending the draft when the form is sent, so what was refused is kept here, as it was marked.
    private static async Task<MarkingFormPost.Posted?> PostedAsync(HttpContext context, MarkingSources sources, ServedForm target, IFormCollection form)
    {
        var posted = await MarkingFormPost.RecordAsync(sources, target, form);
        if (posted?.Refused is not { } refused || sources.Opened is not { } opened)
        {
            return posted?.Refused is { } given ? posted with { Refused = await ShownAsync(sources, target, given, context.RequestAborted) } : posted;
        }

        refused = await ShownAsync(sources, target, refused, context.RequestAborted);

        // A form given back under a new opening goes on from what the page had shown; of one no longer known, every mark is of the page, and none of another page is taken away.
        var before = MarkingSupport.ReadOf(sources, target, form);
        refused.Read.GoesOnFrom(before);

        // Another tab may have kept marks while this one waited.
        var sending = new DraftJoin.Sending(Place: null, refused.Read, refused.Given, MarkingSupport.SentOf(form)) { Cut = before, Undrafted = refused.Given.Support };
        var joined = await opened.KeepingAsync(target.Reader, target.Item, () => DraftJoin.JoinedAsync(sources, target, sending, context.RequestAborted));
        var read = refused.Read.Of(joined.Given.Whole);
        read.Showed = joined.Given;
        refused = refused with { Given = joined.Given, Unkept = read.Unkept, Apart = MarkingDraftEndpoint.ApartOf(joined.Drafts, joined.Given.Whole, refused.InForce) };
        return posted with { Refused = await MarkingSupport.CheckedAsync(sources, target, refused, context.RequestAborted) };
    }

    private static RazorComponentResult<ScreenFrame> Repeated(HttpContext context, Page shown)
    {
        var page = Shown(context, shown with { View = shown.View with { Repeated = true } });
        page.StatusCode = StatusCodes.Status409Conflict;
        return page;
    }

    // The annotation recorded leads to the list, which a reload never posts again; one refused gives the form back beside the outline, and opens no text.
    private static IResult Answer(HttpContext context, Page shown, IFormCollection form, MarkingFormPost.Posted? posted)
    {
        if (posted is null)
        {
            return ScreenResult.Unavailable(context);
        }

        if (posted.Recorded is { } recorded)
        {
            return RecordedAs(context, form, recorded);
        }

        if (posted.Refused is not { } refused)
        {
            return ScreenResult.NotFound(context);
        }

        var page = Shown(context, shown with { Form = refused });
        page.StatusCode = refused.Refused switch
        {
            MarkingForm.Problem.NotRecorded => StatusCodes.Status503ServiceUnavailable,
            MarkingForm.Problem.AnotherRecorded or MarkingForm.Problem.OtherPageMarked or MarkingForm.Problem.NoCampaign or MarkingForm.Problem.OtherCampaign => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest,
        };
        return page;
    }

    // The texts the post asked for, each a reading the chain records before the text is opened.
    // The clearances are read before the texts: one written meanwhile is then refused at the recording, and never recorded with limits of other words.
    private static async Task<IResult> OpenedAsync(HttpContext context, MarkingSources sources, ServedForm target, Page shown)
    {
        var (reader, domain, view, desk) = (target.Reader, target.Domain, shown.View, sources.Desk!);
        var offered = shown switch
        {
            { Report: not null } => await MarkingSupport.ClearancesAsync(sources, target, MarkingSupport.ShownIn(view), context.RequestAborted),
            { Doubt: not null } => await MarkingSupport.ClearancesAsync(
                sources, target, await desk.MineAmongAsync(reader, domain, MarkingSupport.ShownIn(view), context.RequestAborted), context.RequestAborted),
            _ => await MarkingSupport.OfferedAsync(sources, target, view, context.RequestAborted),
        };
        var (first, last) = view.Searched ? view.Reach : (view.Block, view.Block);
        var opened = Enumerable.Range(first, last - first + 1).SelectMany(block => MaterialBlocks.In(view.Parts, block));

        // The words of a doubt are shown without the texts beside them, and what is not shown is neither opened nor recorded as read.
        var asked = opened.Where(part => !part.Emptied && (shown.Doubt is null || offered.ContainsKey(part.ItemId))).Select(part => part.ItemId);
        var read = await desk.OpenAsync(reader, domain, [.. asked], context.RequestAborted);
        shown.Form?.Read.Add(read?.Items.Where(item => item.Text is not null).Select(item => item.RowId) ?? []);
        var texts = (read?.Items ?? []).ToDictionary(item => item.RowId);
        if (read is not null && shown.Form is { } form)
        {
            form.Read.Block = (view.Block, view.ByNewest, view.Author);
            if (shown.Doubt is not null)
            {
                form.Read.Doubtable = offered;
            }
            else if (shown.Report is null)
            {
                MarkingSupport.Show(form, offered, texts);
            }
            else
            {
                form.Read.Reportable = MarkingReport.CutOf(offered, texts);
            }
        }

        // The list of words opens only what is of the person, so an item lost since the post came in would leave it empty instead of refused.
        var lost = shown.Doubt is not null && (await desk.MineAmongAsync(reader, domain, [view.Target], context.RequestAborted)).Count == 0;
        return read?.Outcome switch
        {
            ContentReadOutcome.Read when lost => ScreenResult.NotFound(context),
            null or ContentReadOutcome.NotRecorded or ContentReadOutcome.KeyLossDeclared or ContentReadOutcome.LabelMissing => ScreenResult.Unavailable(context),
            ContentReadOutcome.WithoutGrant => ScreenResult.WithoutGrant(context),
            ContentReadOutcome.NotFound => ScreenResult.NotFound(context),
            ContentReadOutcome.Read => Shown(context, shown with
            {
                View = view with { Readings = await desk.ReadingsAsync(reader, domain, (shown.Items, view.Target), context.RequestAborted) ?? view.Readings },
                Texts = texts,
                Term = read.Term
            }),
            _ => throw new ArgumentOutOfRangeException(nameof(context), read.Outcome, "The reading of the block ended in a way the screen does not answer."),
        };
    }

    // The item the person recorded has left the queue: its page sent again, or the one of another tab, leads to the list, which says so.
    private static async Task<IResult?> RecordedBeforeAsync(HttpContext context, MarkingSources sources, ServedForm target, IFormCollection form) =>
        sources.Opened is { } opened && await opened.RecordedAsync(form[MarkingForm.OpeningField], target) is { } opening
            ? PageRedirect.Of(context, WorkListScreen.AddressAfter(WorkListScreen.Outcome.Before, opening))
            : null;

    private static IResult RecordedAs(HttpContext context, IFormCollection form, WorkListScreen.Outcome outcome) =>
        PageRedirect.Of(context, WorkListScreen.AddressAfter(outcome, form[MarkingForm.OpeningField].ToString()));

    private static RazorComponentResult<ScreenFrame> Shown(HttpContext context, Page page)
    {
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(MarkingScreen.View)] = page.View with { Opening = page.Form?.Opening, Scope = ScopeOf(page) },
            [nameof(MarkingScreen.Texts)] = page.Texts,
            [nameof(MarkingScreen.Term)] = page.Term,
            [nameof(MarkingScreen.Form)] = page.Form,
            [nameof(MarkingScreen.WholeAlone)] = page.WholeAlone,
            [nameof(MarkingScreen.Criteria)] = page.Criteria,
            [nameof(MarkingScreen.Glossary)] = page.Glossary,
            [nameof(MarkingScreen.Doubt)] = page.Doubt,
            [nameof(MarkingScreen.DoubtRaised)] = page.DoubtRaised,
            [nameof(MarkingScreen.Report)] = page.Report,
            [nameof(MarkingScreen.Reported)] = page.Reported,
        };
        var answer = ScreenResult.Of(context, typeof(MarkingScreen), MarkingScreen.Title, screen);
        answer.StatusCode = page switch
        {
            { Report: { } report } => MarkingReport.StatusOf(report.Standing),
            { Doubt: { } doubt } => MarkingDoubt.StatusOf(doubt),
            _ => answer.StatusCode,
        };
        return answer;
    }

    // What an annotation recorded from the page as it is shown would say of its scope; none with no form to record from.
    private static ScopeNote.View? ScopeOf(Page page) => page.Form is not { } form ? null : new ScopeNote.View(
        MarkingScope.OfBlock(page.Items, page.View.Target, form.Read), (page.Items.ToList().IndexOf(page.View.Target) / MaterialBlocks.Size) + 1, page.View.Total)
    {
        Whole = WholeMaterialRule.Admits(page.View.Form, page.View.Total),
    };

    // The item the person reached, in their queue, and the outline of its material; of one they recorded, only the material as a whole is open to them.
    private sealed record Reached(ReadingDesk Desk, ServedForm Asked, MaterialOutline Outline)
    {
        public bool WholeAlone { get; init; }
    }

    // What one answer shows: the material, the form beside it and every item of the material, and, when a post opened them, the texts and the term they were read under.
    private sealed record Page(MaterialText.View View, MarkingForm.View? Form, IReadOnlyList<long> Items)
    {
        public IReadOnlyDictionary<long, ContentReadResult>? Texts { get; init; }

        public string? Term { get; init; }

        public bool WholeAlone { get; init; }

        public CriteriaList.View? Criteria { get; init; }

        public GlossaryList.View? Glossary { get; init; }

        public DoubtWords.Standing? Doubt { get; init; }

        public bool DoubtRaised { get; init; }

        public ReportRegion.Given? Report { get; init; }

        public bool Reported { get; init; }
    }
}
