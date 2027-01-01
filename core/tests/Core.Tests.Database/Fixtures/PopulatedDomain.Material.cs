namespace Core.Persistence.Tests.Fixtures;

internal static partial class PopulatedDomain
{
    /// <summary>The taxonomy, the batches in each state, the items of them, one emptied, and what hangs on an item.</summary>
    /// <param name="d">The domain.</param>
    /// <param name="b">The number its identifiers come after.</param>
    /// <param name="at">The moment of the seeding, as the database writes it.</param>
    private static string Material(string d, string b, string at) =>
        $$"""
        INSERT INTO content.taxonomy_version (domain_id, version, digest, categories, axis_values, undecided_reasons, category_digests, document, loaded_at)
        SELECT {{d}}, 'v'||k, encode(sha256(convert_to('zqx-{{d}}-'||k, 'UTF8')), 'hex'), 'zqx-a'||E'\n'||'zqx-b', 'zqx-eixo/zqx-v', 'zqx-motivo', 'zqx-a='||repeat('a', 64),
          'zqx-{{d}}-'||k, {{at}} - interval '60 days' + k * interval '1 day' FROM generate_series(1, 3) k;
        INSERT INTO content.sanitization_version (domain_id, version, steps) SELECT {{d}}, encode(sha256(convert_to('zqx_passo@'||k, 'UTF8')), 'hex'), 'zqx_passo@'||k FROM
          generate_series({{b}}+1, {{b}}+2) k;
        INSERT INTO content.date_shift (domain_id, shift, dek_epoch, dek_wrapped) VALUES ({{d}}, '\x01', 1, '\x02');
        INSERT INTO content.ingestion_batch (domain_id, state, motive, opened_by, opened_at, closed_at, condition, submission, received_bytes, received_digest, origin_state, warning,
          review_sample, sampled_at, reviewed_by, reviewed_at, review_finding, declared_form, source_form, reviewed_position)
        SELECT {{d}}, s.state, s.motive, 3, {{at}} - interval '40 days' + k * interval '1 day', CASE WHEN s.state <> 'open' THEN {{at}} - interval '30 days' END, 'restrita',
          md5('zqx-{{d}}-'||k), 10, encode(sha256(convert_to('zqx-{{d}}-'||k, 'UTF8')), 'hex'), 'unknown', s.warning,
          s.sample, CASE WHEN s.sample IS NOT NULL THEN {{at}} - interval '35 days' END, s.reviewer, CASE WHEN s.reviewer IS NOT NULL THEN {{at}} - interval '34 days' END, s.finding,
            s.form, s.form, CASE WHEN s.sample IS NULL THEN 0 ELSE 1 END
        FROM (VALUES (1, 'accepted', NULL, 'conversation', ({{b}}+1)||','||({{b}}+11), 3, NULL, NULL), (2, 'open', NULL, 'conversation', ({{b}}+2)||','||({{b}}+12), NULL, NULL,
          'zqx_aviso'),
          (3, 'rejected', 'zqx_motivo', 'comment', NULL, NULL, NULL, NULL), (4, 'accepted', NULL, 'conversation', NULL, NULL, NULL, NULL), (5, 'open', NULL, 'document', NULL, NULL,
            NULL, NULL)) s (k, state, motive, form, sample, reviewer, finding, warning);
        INSERT INTO content.batch_origin (domain_id, batch_id, origin, dek_epoch, dek_wrapped) SELECT {{d}}, {{b}}+k, '\x01', 1, '\x02' FROM generate_series(1, 5) k;
        INSERT INTO content.item_text (id, domain_id, batch_id, emptied_at, raw_text, sanitized_text, pseudonymized_text, occurrences, dek_epoch, dek_wrapped, accommodated_into,
          losses, removed_passages, pseudonymized_passages, preserved_passages, sanitization_version, sanitization_trail, sanitization_counts, sanitization_untreated, model_version,
          contract_version, position, said_at, author_marker) OVERRIDING SYSTEM VALUE
        SELECT {{b}}+k, {{d}}, {{b}}+k%10, NULL, '\x01', '\x02', '\x03', '\x04', 1, '\x05', 'conversation', 'zqx_perda', 1, 1, 1, v.version, '\x06', ARRAY[1], ARRAY[1], 'zqx@1', '1',
          k/10, {{at}} - interval '50 days', 'PESSOA_'||lpad(({{b}}+k)::text, 8, '0')
        FROM unnest(ARRAY[1, 2, 3, 4, 11, 12, 14, 15, 24]) k CROSS JOIN (SELECT min(version) AS version FROM content.sanitization_version WHERE domain_id = {{d}}) v;
        INSERT INTO content.item_text (id, domain_id, batch_id, emptied_at) OVERRIDING SYSTEM VALUE VALUES ({{b}}+5, {{d}}, {{b}}+1, {{at}} - interval '2 days');
        INSERT INTO content.item_listing (domain_id, item_id, batch_id, recorded_at, accommodated_into, position, said_at, author_marker, code) SELECT domain_id, id, batch_id,
          recorded_at, accommodated_into, position, said_at, author_marker, code FROM content.item_text WHERE domain_id = {{d}};
        INSERT INTO content.item_emptied (domain_id, item_id) VALUES ({{d}}, {{b}}+5);
        INSERT INTO content.item_cleared (domain_id, item_id, version) SELECT domain_id, id, sanitization_version FROM content.item_text WHERE domain_id = {{d}} AND
          sanitization_version IS NOT NULL AND id <> {{b}}+12;
        INSERT INTO content.reversal_map (domain_id, item_id, batch_id, entries, dek_epoch, dek_wrapped) SELECT domain_id, id, batch_id, '\x01', 1, '\x02' FROM content.item_text
          WHERE domain_id = {{d}} AND emptied_at IS NULL;
        INSERT INTO content.marker_in_use (domain_id, marker, kind, batch_id) SELECT domain_id, author_marker, 'person', batch_id FROM content.item_text WHERE domain_id = {{d}} AND
          emptied_at IS NULL;
        INSERT INTO content.item_marker (domain_id, item_id, marker, author) SELECT domain_id, id, author_marker, true FROM content.item_text WHERE domain_id = {{d}} AND emptied_at
          IS NULL;
        INSERT INTO content.replication_occurrence (domain_id, batch_id, item_id, message_position, text_digest, sender_digest, text_length, said_at) SELECT {{d}}, {{b}}+k%10,
          {{b}}+k, 0, encode(sha256(convert_to('zqx-{{d}}-1', 'UTF8')), 'hex'), repeat('e', 64), 90, {{at}} - interval '50 days' FROM unnest(ARRAY[1, 4, 11]) k;
        INSERT INTO content.replication_mark (domain_id, batch_id, item_id, message_position, first_item_id, first_message_position) VALUES ({{d}}, {{b}}+4, {{b}}+4, 0, {{b}}+1, 0),
          ({{d}}, {{b}}+1, {{b}}+11, 0, {{b}}+1, 0);
        """;
}
