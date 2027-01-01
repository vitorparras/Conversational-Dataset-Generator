namespace Core.Persistence.Tests.Fixtures;

internal static partial class PopulatedDomain
{
    /// <summary>What was measured, treated again, reversed and exported, in each state, and the events of the chain the readings count.</summary>
    /// <param name="d">The domain.</param>
    /// <param name="b">The number its identifiers come after.</param>
    /// <param name="at">The moment of the seeding, as the database writes it.</param>
    private static string Release(string d, string b, string at) =>
        $$"""
        INSERT INTO content.measurement (domain_id, campaign_id, replicated, decimal_places, later_readings, span_readings, results, base_digest, parts, measured_by, read_twice,
          beside) SELECT {{d}}, {{b}}+k, 'once', 2, 0, 0, '{"zqx":{{b}}}', repeat('b', 64), ARRAY[{{b}}], 3, 0, array_fill(0, ARRAY[9]) FROM generate_series(1, 2) k;
        INSERT INTO content.readiness_opinion (domain_id, campaign_id, opinion, set_digest, issued_by) SELECT {{d}}, {{b}}+k, '{"zqx":{{b}}}', repeat('c', 64), 3 FROM
          generate_series(1, 2) k;
        INSERT INTO content.published_count (domain_id, batch_id, campaign_id, parts, told) VALUES ({{d}}, {{b}}+1, NULL, ARRAY[{{b}}], array_fill(0, ARRAY[8])), ({{d}}, NULL,
          {{b}}+1, ARRAY[{{b}}], array_fill(0, ARRAY[8]));
        INSERT INTO content.sanitization_rerun (domain_id, target_version, requested_by) SELECT {{d}}, v.version, 3 FROM generate_series(1, 2) k CROSS JOIN (SELECT max(version) AS
          version FROM content.sanitization_version WHERE domain_id = {{d}}) v;
        INSERT INTO content.sanitization_rerun_item (domain_id, rerun_id, item_id, state, hold_until, tries, concluded_at, result, refusal) SELECT {{d}}, {{b}}+i.rerun, {{b}}+i.item,
          i.state, {{at}} + i.hold, 1, CASE i.state WHEN 'done' THEN {{at}} END, i.result, i.refusal
        FROM (VALUES (1, 1, 'queued', NULL, NULL, NULL), (1, 2, 'held', interval '1 day', NULL, NULL), (1, 11, 'done', NULL, 'refused', 'failed'), (2, 4, 'held', interval '-1 hour',
          NULL, NULL), (2, 14, 'done', NULL, 'replaced', NULL), (2, 11, 'done', NULL, 'refused', 'failed')) i (rerun, item, state, hold, result, refusal);
        INSERT INTO content.reversal_request (domain_id, item_id, marker, requested_by, term_days, justification, dek_epoch, dek_wrapped) SELECT {{d}}, {{b}}+1,
          'PESSOA_'||lpad(({{b}}+1)::text, 8, '0'), 3, 5, '\x01', 1, '\x02' FROM generate_series(1, 3) k;
        INSERT INTO content.reversal_authorization (domain_id, request_id, authorized_by, authorized_at, valid_until) SELECT {{d}}, {{b}}+k, 3, {{at}} - interval '1 day', {{at}} +
          interval '4 days' FROM generate_series(1, 2) k;
        INSERT INTO content.reversal_revelation (domain_id, authorization_id) VALUES ({{d}}, {{b}}+2);
        INSERT INTO content.export_request (domain_id, campaign_id, condition, leaves_out, selection_digest, counts, recipient, contract, dek_epoch, dek_wrapped, requested_by,
          requested_at, check_outcome, check_findings)
        SELECT {{d}}, {{b}}+1, 'restrita', false, repeat('a', 64), '{"zqx":{{b}}}', '\x01', '\x02', 1, '\x03', 3, {{at}} - interval '9 days', CASE WHEN k = 3 THEN 'blocked' WHEN k <
          5 THEN 'clear' END, CASE k WHEN 3 THEN ({{b}}+1)||':document' END FROM generate_series(1, 5) k;
        INSERT INTO content.export_decision (domain_id, request_id, outcome, reason, decided_by, decided_at, valid_until) SELECT {{d}}, {{b}}+k, CASE k WHEN 4 THEN 'refused' ELSE
          'approved' END, CASE k WHEN 4 THEN 'other' END, 3, {{at}} - interval '8 days', CASE WHEN k < 4 THEN {{at}} + interval '8 days' END FROM generate_series(1, 4) k;
        INSERT INTO content.export_run (domain_id, request_id, asked_by, state, started_at, content_digest, seal_sequence, core_version, sanitization_version, ended_at) VALUES
          ({{d}}, {{b}}+1, 3, 'queued', {{at}}, NULL, NULL, NULL, NULL, NULL), ({{d}}, {{b}}+2, 3, 'ready', {{at}} - interval '1 day', repeat('d', 64), {{b}}+1, '1', repeat('e', 64),
          {{at}});
        INSERT INTO content.export_delivery (domain_id, request_id, run_id, delivered_by, mark, condition, content_digest, archive_digest, delivered_at) VALUES ({{d}}, {{b}}+2,
          {{b}}+2, 3, translate('BCDFGHJKLMN{{d}}', '12', 'PQ'), 'restrita', repeat('d', 64), repeat('f', 64), {{at}});
        INSERT INTO content.export_finding (domain_id, request_id, files_digest, item_id, file, record, part, span_start, span_end, kind, released_by, released_at, reason) SELECT
          {{d}}, {{b}}+k, encode(sha256(convert_to('zqx-{{d}}-'||k, 'UTF8')), 'hex'), {{b}}+1, 'dados.csv', 1, 0, 0, 2, 'document', CASE k WHEN 2 THEN 3 END, CASE k WHEN 2 THEN
          {{at}} END, CASE k WHEN 2 THEN 'other' END FROM generate_series(1, 3) k;
        INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference)
        VALUES (3, false, 'item_text', {{b}}+5, 'item_emptied', 'contract_requirement', 'zqx'),
          (1, false, 'item_text', {{b}}+1, 'pseudonymized_text_read', 'content_read', (SELECT 'concessao/'||id FROM public.domain_grant WHERE person_id = 1 AND domain_id = {{d}})),
          (3, false, 'export_request', {{b}}+2, 'export_requested', 'administrative_act', 'campanha={{b}};itens=1;fora=0;conjunto='||repeat('a', 64));
        """;
}
