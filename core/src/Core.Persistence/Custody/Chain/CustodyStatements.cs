namespace Core.Persistence.Custody.Chain;

/// <summary>The one statement that adds an event: only what the caller knows is named; the sequence, the moment and both digests are the server's.</summary>
internal static class CustodyStatements
{
    internal const string ActorConstraint = "custody_event_actor_fkey";
    internal const string ActorActiveConstraint = "custody_event_actor_active";
    internal const string CorrectsConstraint = "custody_event_corrects_fkey";
    internal const string ReadUnderGrantConstraint = "custody_event_read_under_grant";

    /// <summary>The unique previous digest, which refuses the second writer at the same link of the chain (migration 0008).</summary>
    internal const string PreviousDigestConstraint = "custody_event_previous_digest_key";

    /// <summary>The unique sequence, which the second writer at the same link repeats too; the server names whichever of the two it checks first.</summary>
    internal const string SequenceConstraint = "custody_event_pkey";

    /// <summary>The SQLSTATE the triggers of the table raise when a change, a removal or an emptying is attempted (migration 0009).</summary>
    internal const string ImmutableSqlState = "CE001";

    /// <summary>The SQLSTATE raised by the append, and by a write of content, while the last verification of the chain failed (migration 0013).</summary>
    internal const string ChainBrokenSqlState = "CE002";

    /// <summary>The SQLSTATE raised by the append of a verdict that passed while the last verdict recorded is a failure (migration 0013).</summary>
    internal const string PassedAfterFailureSqlState = "CE003";

    /// <summary>The SQLSTATE raised when a row of content that was emptied is changed, and when a map is added to an item that was emptied (migration 0016).</summary>
    internal const string EmptiedSqlState = "CE004";

    /// <summary>The SQLSTATE raised when content changes without the event that allows it, and when a pseudonymized text is written without its map (migration 202611241200).</summary>
    internal const string WithoutEventSqlState = "CE005";

    /// <summary>
    /// The SQLSTATE raised when content is added to a batch that is not open, when a batch changes any way but the one closing it allows,
    /// and when a batch is removed (migration 0034).
    /// </summary>
    internal const string BatchSqlState = "CE006";

    /// <summary>The SQLSTATE raised when an authorization of a reversal is by who asked, holds until a moment past, or comes while another holds or after a decline (migration 202611251200).</summary>
    internal const string ReversalSqlState = "CE007";

    /// <summary>Every field of every event that the digest covers, with the two digests, in the order of the sequence: what the verification reads.</summary>
    internal const string ReadChain = """
        SELECT sequence, pg_catalog.timestamptz_send(occurred_at) AS occurred_at_send, actor_person_id, actor_system, item_kind, item_id, step, reason, corrects,
               previous_digest, digest, recorded_by, reference
        FROM public.custody_event
        ORDER BY sequence
        """;

    /// <summary>The last event that records a verification: the moment, the reason that says whether it held, how many events it read and, when it failed, the first inconsistent one.</summary>
    internal const string ReadLastVerification = """
        SELECT e.occurred_at, e.reason, e.item_id, e.corrects, e.reference, p.name AS asker
        FROM public.custody_event e
        LEFT JOIN public.person p ON p.id = substring(e.reference FROM '^requested-by/([0-9]{1,18})(/|$)')::bigint
        WHERE e.step = @step
        ORDER BY e.sequence DESC
        LIMIT @limit
        """;

    internal const string ReadOpenOwnerWindow = """
        SELECT o.sequence, o.occurred_at, o.reference, l.reason = 'verification_failed' AS closing_failed
        FROM (SELECT step, reason FROM public.custody_event WHERE step IN ('owner_window_opened', 'owner_window_closed') ORDER BY sequence DESC LIMIT 1) l
        CROSS JOIN LATERAL (SELECT sequence, occurred_at, reference FROM public.custody_event WHERE step = 'owner_window_opened' ORDER BY sequence DESC LIMIT 1) o
        WHERE l.step = 'owner_window_opened' OR l.reason = 'verification_failed'
        """;

    /// <summary>The moment of the last event that records a seal.</summary>
    internal const string ReadLastSeal = """
        SELECT occurred_at
        FROM public.custody_event
        WHERE step = @step
        ORDER BY sequence DESC
        LIMIT 1
        """;

    /// <summary>The scope of every loss of a key declared: the reference of the steps that declare one.</summary>
    internal const string ReadKeyLossScopes = "SELECT reference FROM public.custody_event WHERE item_kind = 'master_key' AND step = @step";

    internal const string Append = """
        INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, corrects, reference)
        VALUES (@actor, @system, @kind, @item, @step, @reason, @corrects, @reference)
        RETURNING sequence
        """;
}
