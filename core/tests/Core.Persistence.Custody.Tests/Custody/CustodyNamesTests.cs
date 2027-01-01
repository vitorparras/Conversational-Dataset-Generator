using System.Text.RegularExpressions;
using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The names the chain writes come from lists in the code: every value of every list has one, written as a name and never as free text (requirement 021).</summary>
public sealed partial class CustodyNamesTests
{
    public static TheoryData<CustodyItemKind> Kinds => [.. Enum.GetValues<CustodyItemKind>()];

    public static TheoryData<CustodyStep> Steps => [.. Enum.GetValues<CustodyStep>()];

    public static TheoryData<CustodyReason> Reasons => [.. Enum.GetValues<CustodyReason>()];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EveryKindHasANameInSnakeCase(CustodyItemKind kind) =>
        Assert.Matches(SnakeCase(), CustodyNames.Of(kind));

    [Theory]
    [MemberData(nameof(Steps))]
    public void EveryStepHasANameInSnakeCase(CustodyStep step) =>
        Assert.Matches(SnakeCase(), CustodyNames.Of(step));

    [Theory]
    [MemberData(nameof(Reasons))]
    public void EveryReasonHasANameInSnakeCase(CustodyReason reason) =>
        Assert.Matches(SnakeCase(), CustodyNames.Of(reason));

    [Fact]
    public void NoTwoStepsShareAName()
    {
        var names = Enum.GetValues<CustodyStep>().Select(CustodyNames.Of);

        Assert.Equal(Enum.GetValues<CustodyStep>().Length, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void NoTwoReasonsShareAName()
    {
        var names = Enum.GetValues<CustodyReason>().Select(CustodyNames.Of);

        Assert.Equal(Enum.GetValues<CustodyReason>().Length, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void NamesAreTheOnesTheStoredEventsAreRecordedUnder()
    {
        Assert.Equal(
            [
                "person", "item_text", "reversal_map", "custody_chain", "content_epoch", "domain", "sign_in_attempt", "master_key", "ingestion_batch", "configuration_change",
                "sanitization_rerun", "reversal_request", "reversal_authorization", "reversal_revelation", "domain_grant", "custodian", "annotation", "report", "campaign", "divergence", "measurement", "readiness_opinion", "language_service", "export_request", "glossary_entry", "glossary_doubt", "criterion_decision", "span_reading",
                "person_created", "person_deactivated", "person_function_changed", "person_password_set", "correction",
                "raw_text_read", "sanitized_text_read", "reversal_entries_read", "verify_chain", "item_emptied", "item_emptying_refused", "epoch_rotated", "domain_created", "seal_recorded",
                "domain_label_rotated", "sign_in_accepted", "sign_in_refused", "credential_recomputed", "key_loss_declared", "recovery_tested", "verify_guarantees",
                "owner_window_opened", "owner_window_closed", "restored", "restore_rehearsed", "domain_label_revoked", "domain_rewrapped", "batch_opened", "batch_closed", "password_changed",
                "configuration_submitted",
                "origin_read",
                "occurrences_read",
                "batch_sampled",
                "batch_reviewed",
                "batch_sanitized",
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
            ],
            [.. Enum.GetValues<CustodyItemKind>().Select(CustodyNames.Of), .. Enum.GetValues<CustodyStep>().Select(CustodyNames.Of), .. Enum.GetValues<CustodyReason>().Select(CustodyNames.Of)]);
    }

    [GeneratedRegex("^[a-z]+(_[a-z]+)*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SnakeCase();
}
