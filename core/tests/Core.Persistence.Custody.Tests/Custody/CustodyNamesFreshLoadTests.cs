using System.Reflection;
using System.Runtime.Loader;
using Core.Persistence.Custody.Chain;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The names are tables built once, when the type is first used, so a test that only reads them sees the tables of the first use of the process. Here the assembly is loaded a second time,
/// in a context of its own, so that its tables are built again and what they hold is what the code declares.
/// </summary>
public sealed class CustodyNamesFreshLoadTests
{
    private static readonly string[] Enumerations = ["CustodyItemKind", "CustodyStep", "CustodyReason"];

    private static readonly string[] Declared =
    [
        "person", "item_text", "reversal_map", "custody_chain", "content_epoch", "domain", "sign_in_attempt", "master_key", "ingestion_batch", "configuration_change",
        "sanitization_rerun", "reversal_request", "reversal_authorization", "reversal_revelation", "domain_grant", "custodian", "annotation", "report", "campaign", "divergence", "measurement", "readiness_opinion", "language_service", "export_request", "glossary_entry", "glossary_doubt", "criterion_decision", "span_reading",
        "person_created", "person_deactivated", "person_function_changed", "person_password_set", "correction",
        "raw_text_read", "sanitized_text_read", "reversal_entries_read", "verify_chain", "item_emptied", "item_emptying_refused", "epoch_rotated", "domain_created", "seal_recorded",
        "domain_label_rotated", "sign_in_accepted", "sign_in_refused", "credential_recomputed", "key_loss_declared", "recovery_tested", "verify_guarantees",
        "owner_window_opened", "owner_window_closed", "restored", "restore_rehearsed", "domain_label_revoked", "domain_rewrapped", "batch_opened", "batch_closed", "password_changed",
        "configuration_submitted", "origin_read", "occurrences_read", "batch_sampled", "batch_reviewed", "batch_sanitized",
        "configuration_approved", "configuration_refused", "configuration_in_force", "configuration_not_applied", "person_email_corrected",
        "sanitization_rerun", "item_resanitized", "batch_pseudonymized",
        "reversal_requested", "reversal_request_refused", "reversal_request_read", "reversal_authorized", "reversal_authorization_refused", "reversal_declined",
        "reversal_revealed", "reversal_denied", "pseudonymized_text_read", "item_cleared", "domain_granted", "domain_grant_revoked", "password_reset_issued",
        "access_refused", "custodian_declared", "metrics_read", "annotation_recorded", "assignment_made", "assignment_removed", "assignment_refused", "glossary_example_refused", "report_recorded", "report_confirmed", "report_rejected", "taxonomy_change_declared", "campaign_opened", "campaign_closed", "free_text_confirmed", "divergence_opened", "divergence_resolved", "campaign_redistributed", "campaign_label_read", "measurement_recorded", "example_withheld", "taxonomy_examples_checked", "opinion_issued", "language_service_restarted", "language_service_not_restarted", "date_shift_drawn", "export_requested", "export_approved", "export_refused", "export_request_read", "export_produced", "export_blocked", "export_released", "tampering_recorded", "tampering_decided", "export_delivered",
                "glossary_entry_written", "glossary_doubt_raised", "criterion_decided", "glossary_entry_counted", "glossary_doubt_counted", "criterion_decision_counted", "reading_recorded",
        "administrative_act", "correction_of_record", "content_read", "verification_passed", "verification_failed",
        "removal_requested_by_subject", "contract_requirement", "author_without_function", "item_already_emptied", "credentials_accepted", "password_wrong", "account_not_recognized",
        "batch_accepted", "batch_rejected", "review_clean", "review_found",
        "sanitization_identical", "sanitization_replaced", "sanitization_refused", "sanitization_superseded",
        "reversal_function", "reversal_scope", "reversal_self", "reversal_expired", "reversal_used", "reversal_emptied",
        "review_refused", "review_withheld", "route_not_reached", "no_access_declared", "counts_read", "assignee_without_grant",
    ];

    [Fact]
    public void NamesOfAFreshLoadOfTheAssemblyAreTheOnesTheStoredEventsAreRecordedUnder()
    {
        var context = new AssemblyLoadContext("custody-names-fresh", isCollectible: true);
        try
        {
            var names = context.LoadFromAssemblyPath(typeof(CustodyChain).Assembly.Location).GetType("Core.Persistence.Custody.CustodyNames", throwOnError: true)!;

            var found = Enumerations.SelectMany(enumeration => NamesOf(names, enumeration));

            Assert.Equal<IEnumerable<string>>(Declared, found);
        }
        finally
        {
            context.Unload();
        }
    }

    private static IEnumerable<string> NamesOf(Type names, string enumeration)
    {
        var values = names.Assembly.GetType($"Core.Persistence.Custody.{enumeration}", throwOnError: true)!;
        var of = names.GetMethod("Of", BindingFlags.NonPublic | BindingFlags.Static, [values])!;
        return Enum.GetValues(values).Cast<object>().Select(value => (string)of.Invoke(null, [value])!);
    }
}
