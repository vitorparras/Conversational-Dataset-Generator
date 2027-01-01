namespace Core.Persistence.Tests.Fixtures;

internal static partial class PopulatedDomain
{
    /// <summary>A campaign closed and one open, what each person decided in them, where they diverge, and the criteria and the terms the curation keeps.</summary>
    /// <param name="d">The domain.</param>
    /// <param name="b">The number its identifiers come after.</param>
    /// <param name="at">The moment of the seeding, as the database writes it.</param>
    private static string Annotation(string d, string b, string at) =>
        $$"""
        INSERT INTO content.campaign (domain_id, taxonomy_version, form, pair_percent, repeat_percent, repeat_days, counts_categories, counts_principal, counts_axes, suggestion,
          stop, floor_percent, seed, opened_by, opened_at, closed_by, closed_at, lacking, pairable, drawn_by)
        SELECT {{d}}, 'v3', 'conversation', 100, 100, 1, true, true, true, false, 'all_decided', 50, repeat('a', 64), 3, {{at}} - interval '20 days' + k * interval '1 day', CASE k
          WHEN 1 THEN 3 END, CASE k WHEN 1 THEN {{at}} - interval '15 days' END, CASE k WHEN 1 THEN 0 END, 2, 'code' FROM generate_series(1, 2) k;
        INSERT INTO content.campaign_item (domain_id, campaign_id, item_id) SELECT {{d}}, {{b}}+c, {{b}}+i FROM generate_series(1, 2) c, unnest(ARRAY[1, 11, 4, 14, 24]) i;
        INSERT INTO content.campaign_person (domain_id, campaign_id, person_id, label) SELECT {{d}}, {{b}}+c, p, 'AAA-AA'||(p + 1) FROM generate_series(1, 2) c, unnest(ARRAY[1, 2,
          5]) p;
        INSERT INTO content.assignment (domain_id, person_id, item_id, made_by, made_at, campaign_id, position, passage, seed)
        SELECT {{d}}, p, {{b}}+i.item, 3, {{at}} - interval '19 days', {{b}}+c, i.place, i.passage, repeat('a', 64) FROM generate_series(1, 2) c, generate_series(1, 2) p, (VALUES (1,
          1, 1), (11, 2, 1), (4, 3, 1), (14, 4, 1), (1, 5, 2)) i (item, place, passage)
        UNION ALL SELECT {{d}}, 5, {{b}}+24, 3, {{at}} - interval '19 days', {{b}}+2, 1, 1, repeat('a', 64);
        INSERT INTO content.span_reading (domain_id, author_id, item_id, campaign_id, taxonomy_version, recorded_at, stale_at)
        VALUES ({{d}}, 1, {{b}}+1, {{b}}+2, 'v3', {{at}} - interval '10 days', {{at}});
        INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, batch_id, span_start, span_end, span_unit, outcome, categories, principal,
          principal_derived, axis_values, provenance, suggestion_version, corrects, not_independent, recorded_at, scope_first_item, scope_last_item, scope_neighbour_read,
          scope_items_read, support_whole, campaign_id, reading_id)
        SELECT {{d}}, n.author, 'v3', n.kind, {{b}}+n.item, {{b}}+n.batch, CASE n.kind WHEN 'span' THEN 0 END, CASE n.kind WHEN 'span' THEN 2 END, CASE n.kind WHEN 'span' THEN
          'code-point' END, 'decided', n.category, n.category, false, 'zqx-eixo/zqx-v', 'created', NULL, {{b}}+n.corrects, n.corrects IS NOT NULL, {{at}} - interval '10 days' + n.id
          * interval '1 minute',
          CASE WHEN n.kind <> 'batch' THEN {{b}}+1 END, CASE WHEN n.kind <> 'batch' THEN {{b}}+11 END, CASE WHEN n.kind <> 'batch' THEN true END, 2, n.kind = 'span', {{b}}+n.campaign, CASE n.kind WHEN 'span' THEN {{b}}+1 END
        FROM (VALUES (1, 1, 'item', 1, NULL, 'zqx-a', NULL, 2), (2, 2, 'item', 1, NULL, 'zqx-b', NULL, 2), (3, 1, 'item', 4, NULL, 'zqx-a', NULL, 2), (4, 2, 'item', 4, NULL, 'zqx-b',
          NULL, 2), (5, 1, 'span', 1, NULL, 'zqx-a', NULL, 2),
          (6, 1, 'batch', NULL, 1, 'zqx-a', NULL, 2), (7, 1, 'item', 4, NULL, 'zqx-b', 3, 2), (8, 1, 'item', 1, NULL, 'zqx-a', NULL, 1), (9, 2, 'item', 1, NULL, 'zqx-b', NULL, 1)) n
            (id, author, kind, item, batch, category, corrects, campaign) ORDER BY n.id;
        INSERT INTO content.annotation_support (domain_id, annotation_id, item_id, span_start, span_end, span_unit, stale_at) SELECT {{d}}, {{b}}+n, {{b}}+1, 0, 2, 'code-point', CASE
          n WHEN 2 THEN {{at}} END FROM generate_series(1, 2) n;
        INSERT INTO content.annotation_stale (domain_id, annotation_id) VALUES ({{d}}, {{b}}+5);
        INSERT INTO content.annotation_draft (domain_id, person_id, item_id, undecided, categories, principal, principal_tied, saved_at, begun_at, whole) SELECT {{d}}, p, {{b}}+i,
          false, 'zqx-a', 'zqx-a', false, {{at}} - interval '1 hour', {{at}} - interval '2 hours', w FROM generate_series(1, 2) p, unnest(ARRAY[1, 11]) i, unnest(ARRAY[true, false]) w;
        INSERT INTO content.divergence (domain_id, campaign_id, item_id, first_annotation_id, second_annotation_id, differs) VALUES ({{d}}, {{b}}+2, {{b}}+1, {{b}}+1, {{b}}+2,
          'categories'), ({{d}}, {{b}}+2, {{b}}+4, {{b}}+3, {{b}}+4, 'categories'), ({{d}}, {{b}}+1, {{b}}+1, {{b}}+8, {{b}}+9, 'categories');
        INSERT INTO content.resolution (domain_id, divergence_id, chosen_annotation_id, refused_annotation_id, motive, undecided_reason, arbitrated_by) VALUES ({{d}}, {{b}}+2,
          {{b}}+3, {{b}}+4, 'other', NULL, 4), ({{d}}, {{b}}+3, NULL, NULL, 'taxonomy_reason', 'zqx-motivo', 4);
        INSERT INTO content.criterion_decision (domain_id, question, decision, rationale, dek_epoch, dek_wrapped, decided_by, decided_at, replaces) SELECT {{d}}, '\x01', '\x02',
          '\x03', 1, '\x04', 3, {{at}}, CASE k WHEN 2 THEN {{b}}+1 END FROM generate_series(1, 2) k;
        INSERT INTO content.glossary_entry (domain_id, term, meaning, usage_context, example, dek_epoch, dek_wrapped, written_by, replaces, state, checked_items, checked_to,
          items_to_check, unopened_items)
        SELECT {{d}}, '\x01', '\x02', '\x03', '\x04', 1, '\x05', 3, CASE k WHEN 2 THEN {{b}}+1 END, CASE k WHEN 3 THEN 'checking' ELSE 'holds' END, 1, {{b}}+1, 2, 0 FROM
          generate_series(1, 3) k;
        INSERT INTO content.glossary_doubt (domain_id, item_id, term, dek_epoch, dek_wrapped, raised_by, answered_by) VALUES ({{d}}, {{b}}+1, '\x01', 1, '\x02', 1, NULL), ({{d}},
          {{b}}+4, '\x01', 1, '\x02', 1, {{b}}+2);
        INSERT INTO content.example_withheld (domain_id, glossary_entry_id, taxonomy_version, category) VALUES ({{d}}, {{b}}+2, NULL, NULL), ({{d}}, NULL, 'v3', 'zqx-a');
        INSERT INTO content.personal_data_report (domain_id, item_id, span_start, span_end, span_unit, clearance, motive, reported_by, state, decided_by, decided_at)
        SELECT {{d}}, {{b}}+CASE k WHEN 2 THEN 4 ELSE 1 END, k, 9, 'code-point', c.id, 'name', 1, CASE k WHEN 2 THEN 'confirmed' ELSE 'open' END, CASE k WHEN 2 THEN 3 END, CASE k
          WHEN 2 THEN {{at}} END FROM generate_series(1, 2) k JOIN content.item_cleared c ON c.item_id = {{b}}+CASE k WHEN 2 THEN 4 ELSE 1 END;
        """;
}
