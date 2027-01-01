using Microsoft.EntityFrameworkCore;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;
using ProteoFM.Modules.Data;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Takes the tables from the catalog of the database, so that a new table is covered by itself. Runs alone, because a worker of
/// another class would take the due rows that these tests look for.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class IsolationCatalogTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Api = "proteofm_api";
    private const string Worker = "proteofm_worker";
    private const string OwnSchemas = "n.nspname !~ '^pg_' AND n.nspname <> 'information_schema'";

    /// <summary>What the worker looks over while no organization is chosen: work that waits or is due.</summary>
    private static readonly string[] Discovery =
    [
        "org.analysis_runs", "org.asset_risk_checks", "org.assets", "org.assignment_policies", "org.certificates",
        "org.channel_outages", "org.channels", "org.cleaning_rounds", "org.control_plans",
        "org.dataset_snapshots", "org.deliveries", "org.environment_obligations", "org.file_deletions", "org.files",
        "org.findings", "org.import_batches", "org.inspection_programs", "org.ledger_lines", "org.maintenance_plans",
        "org.meters",
        "org.patrol_rounds", "org.place_checks", "org.report_runs", "org.report_schedules",
        "org.request_approval_steps", "org.sample_sums", "org.samples", "org.security_incidents",
        "org.security_visitors", "org.sharing_points", "org.sharing_sessions", "org.sla_periods", "org.stock_balances",
        "org.transcripts", "org.vendor_contracts", "org.vendor_documents",
        "org.work_order_recurrences", "org.work_orders", "org.work_permits", "platform.outbox",
    ];

    /// <summary>Queues of the worker. The API has no right to read them, not even inside the own organization.</summary>
    private static readonly string[] WorkerOnly = ["org.asset_risk_checks", "org.file_deletions"];

    /// <summary>The messages that confirm an address. They belong to no organization, so only the discovery sees them.</summary>
    private const string Registrations = "identity.registrations";

    /// <summary>The API reaches only the rows of the signed-in person there, and dashboards that are shared. The general rule holds for the worker.</summary>
    private static readonly string[] Personal =
        [
            "org.dashboards", "org.notification_preferences", "org.notifications", "org.report_runs",
            "org.report_schedules", "org.saved_filters", "org.user_preferences",
        ];

    /// <summary>The tables without a tenant_id. Each has a reason; every other table belongs to organizations.</summary>
    private static readonly string[] Shared =
    [
        "identity.onboarding_sessions", // Belongs to a person who may be in no organization yet.
        "identity.registrations", // An address that nobody has confirmed. There is no person and no organization.
        "identity.user_claims", // Belongs to a person, who can be in several organizations.
        "identity.user_logins", // The same.
        "identity.user_tokens", // The same.
        "identity.users", // The same.
        MigrationHistory,
        "platform.tenants", // The organizations themselves. Their own id takes the place of the tenant_id.
    ];

    /// <summary>
    /// Identifiers of organization tables that no foreign key checks, with the reason. The database cannot refuse a
    /// wrong one, so none of them may open anything: the application only shows them or compares them.
    /// </summary>
    private static readonly string[] Unchecked =
    [
        "identity.phone_codes.proof_id", // The proof is deleted earlier. It is only compared.
        "identity.phone_codes.subject_id", // A person, or a hash of the address of a guest. It is only compared.
        "identity.sample_sets.created_by", // History. It outlives the person.
        "identity.trial_periods.started_by", // History. It outlives the person.
        "org.analysis_runs.created_by", // The runs of a cleared person go, except accepted notes. Those are history.
        "org.analysis_runs.decided_by", // History.
        "org.analysis_runs.procedure_ids", // Only for the question whether something in it is sensitive.
        "org.analysis_runs.source_ids", // What was read. The rights of the reader are checked at each reading.
        "org.analysis_runs.work_ids", // Work that is gone counts as sensitive.
        "org.annual_budget_versions.approved_by", // History.
        "org.annual_budget_versions.created_by", // History.
        "org.annual_budgets.created_by", // History.
        "org.asset_events.recorded_by", // History.
        "org.asset_transfers.closed_by", // History.
        "org.asset_transfers.from_accepted_by", // History.
        "org.asset_transfers.requested_by", // History.
        "org.asset_transfers.to_accepted_by", // History.
        "org.automation_versions.published_by", // The rule acts with the rights that this person has by then, or not at all.
        "org.bookings.created_by", // History. Empty when the assistant made the booking.
        "org.budget_versions.created_by", // History.
        "org.budgets.created_by", // History.
        "org.calibrations.created_by", // History.
        "org.certificate_versions.created_by", // History.
        "org.certificates.created_by", // History.
        "org.channel_choices.chosen_by", // History. Only the name is shown.
        "org.channels.created_by", // History.
        "org.channels.removed_by", // History.
        "org.cleaning_checks.checked_by", // History.
        "org.cleaning_confirmations.confirmed_by", // History.
        "org.compliance_documents.approved_by", // History.
        "org.compliance_documents.finding_ids", // The snapshot names them. They only hide a document, never open one.
        "org.compliance_documents.form_ids", // The same for the forms.
        "org.condition_pilots.created_by", // History.
        "org.condition_pilots.work_ids", // Work that is gone or that a person may not see hides the run.
        "org.connectors.created_by", // History. It outlives the person.
        "org.connectors.facility_ids", // Checked when the connection is made. A site that is gone gives nothing.
        "org.control_plans.created_by", // History.
        "org.control_records.recorded_by", // History.
        "org.conversation_receipts.user_id", // The person. The mark of somebody else is never shown.
        "org.cost_entries.entered_by", // History.
        "org.cost_rates.created_by", // History.
        "org.dashboards.user_id", // The person. Others read only what is shared.
        "org.downtime_corrections.corrected_by", // History. It outlives the person.
        "org.downtimes.ended_by", // History. It outlives the person.
        "org.downtimes.recorded_by", // History. It outlives the person.
        "org.environment_documents.created_by", // History.
        "org.environment_obligations.created_by", // History. The cases that the worker opens name this person.
        "org.environment_obligations.field_id", // Stands inside the versions of the form. Each record compares it again.
        "org.environment_periods.recorded_by", // History.
        "org.environment_thresholds.decided_by", // History. Never the person who wrote the limits.
        "org.environment_thresholds.written_by", // History.
        "org.escalations.actor_user_id", // History. It outlives the person.
        "org.failure_analyses.created_by", // History.
        "org.failure_analysis_changes.changed_by", // History.
        "org.field_proofs.condition_id", // Stands inside the version of the rules. It is only compared.
        "org.field_proofs.recorded_by", // History.
        "org.field_rule_releases.condition_id", // Stands inside the version of the rules. It is only compared.
        "org.field_rule_releases.granted_by", // History. The exception does not count for this person.
        "org.field_rule_versions.published_by", // History.
        "org.file_deletions.file_id", // The record is gone. Only a key in the store is made of it.
        "org.files.created_by", // History. It outlives the person.
        "org.finding_corrections.corrected_by", // History.
        "org.finding_rules.changed_by", // History.
        "org.finding_verifications.decided_by", // History.
        "org.findings.created_by", // History.
        "org.findings.field_id", // Stands inside the version that the inspection asks.
        "org.guest_links.definition_ids", // Checked when they are written, and only compared after that.
        "org.hold_rules.batch_field_id", // Stands inside the version that the inspection asks.
        "org.hold_rules.changed_by", // History.
        "org.hold_rules.product_field_id", // Stands inside the version that the inspection asks.
        "org.import_rows.created_id", // The new record, of the kind that was imported. It is only shown.
        "org.inspection_answers.answered_by", // History.
        "org.inspection_answers.field_id", // Stands inside the version that the inspection asks.
        "org.inspection_evidence.created_by", // History.
        "org.inspection_evidence.removed_by", // History.
        "org.inspection_programs.created_by", // History.
        "org.inspection_reviews.document_id", // Stands inside the version that the inspection asks.
        "org.inspection_reviews.field_id", // The same.
        "org.inspection_reviews.reviewed_by", // History.
        "org.inspection_reviews.video_id", // Stands inside the version that the inspection asks.
        "org.inspection_round_checkpoints.outcome_by", // History.
        "org.inspection_rounds.created_by", // History.
        "org.inspections.created_by", // History.
        "org.inspections.handed_in_by", // History.
        "org.interval_proposals.created_by", // History.
        "org.interval_proposals.decided_by", // History.
        "org.interval_proposals.planned_work_ids", // Only for the sums. The rights of the reader are checked at each reading.
        "org.interval_proposals.repair_ids", // The same.
        "org.leave_requests.decided_by", // History.
        "org.ledger_lines.sent_by", // History.
        "org.machine_alarms.ended_by", // History.
        "org.machine_codes.changed_by", // The downtimes and the work of the code name this person.
        "org.machine_devices.created_by", // History.
        "org.machine_events.reviewed_by", // History. Only the name is shown.
        "org.maintenance_moves.moved_by", // History.
        "org.maintenance_plan_revisions.created_by", // History.
        "org.maintenance_plan_revisions.published_by", // History.
        "org.maintenance_plans.created_by", // History.
        "org.maintenance_plans.suspended_by", // History. Only the name is shown.
        "org.manual_suggestions.created_by", // History.
        "org.manuals.created_by", // History.
        "org.measurement_limits.created_by", // History. Only the name is shown.
        "org.measurement_reviews.decided_by", // The same.
        "org.messages.author_id", // History. It outlives the person.
        "org.messages.mentioned_ids", // Checked when the message is written. Only the names are shown.
        "org.meter_readings.recorded_by", // History. Only the name is shown.
        "org.meter_rules.changed_by", // The work of the rule names this person.
        "org.meter_rules.created_by", // History.
        "org.meters.changed_by", // The work that asks for a reading names this person.
        "org.meters.created_by", // History.
        "org.notification_preferences.user_id", // The person. The rows open only for that person.
        "org.notifications.actor_id", // History. Only the name is shown, and only of a member.
        "org.notifications.file_id", // May outlive the file. Only the name is shown, and only of an own file.
        "org.notifications.user_id", // The person. The rows open only for that person.
        "org.outside_availabilities.decided_by", // History. Only the state is shown.
        "org.outside_certificates.decided_by", // The same.
        "org.outside_people.created_by", // History.
        "org.part_equivalents.created_by", // History.
        "org.part_needs.changed_by", // History.
        "org.patrol_visits.visited_by", // History.
        "org.place_checks.checked_by", // History.
        "org.place_checks.condition_id", // Stands inside the version of the rules. It is only compared.
        "org.place_checks.reviewed_by", // History.
        "org.place_checks.target_id", // An asset or a location that may be gone. It is only compared.
        "org.presences.user_id", // The person. It only says whether a member is connected.
        "org.procedure_sources.field_id", // A step inside the draft or the published version. It is only looked up there.
        "org.procedure_sources.reviewed_by", // History.
        "org.production_records.recorded_by", // History.
        "org.production_records.withdrawn_by", // History.
        "org.purchase_order_updates.recorded_by", // History.
        "org.purchase_order_versions.created_by", // History.
        "org.purchase_order_versions.decided_by", // History.
        "org.purchase_order_versions.submitted_by", // History.
        "org.purchase_orders.created_by", // History.
        "org.purchase_receipts.recorded_by", // History.
        "org.purchase_requests.created_by", // History.
        "org.qualifications.created_by", // History.
        "org.quality_hold_decisions.decided_by", // History. Only the name is shown.
        "org.quality_hold_isolations.confirmed_by", // The same.
        "org.report_runs.owner_id", // The person. The rows open only for this one and the recipient.
        "org.report_runs.recipient_id", // The same.
        "org.report_schedules.recipient_ids", // Memberships. Each run checks them again.
        "org.report_schedules.user_id", // The person. The rows open only for that person.
        "org.request_definitions.department_ids", // Checked when they are written, and only compared after that.
        "org.request_definitions.facility_ids", // Checked when they are written, and only compared after that.
        "org.request_routes.rule_id", // A rule inside the published version. It is only looked up there.
        "org.result_links.created_by", // History. Only the name is shown.
        "org.rule_runs.event_id", // The event is deleted earlier. It is only compared.
        "org.saved_filters.user_id", // The person. The rows open only for that person.
        "org.security_handovers.from_user_id", // History.
        "org.security_handovers.to_user_id", // Checked when the shift is offered and again when it is accepted.
        "org.security_incident_entries.created_by", // History.
        "org.security_incident_files.created_by", // History.
        "org.security_incidents.holder_id", // The person who recorded it or accepted the shift. Only the name is shown.
        "org.security_incidents.reported_by", // History.
        "org.security_visitors.host_user_id", // Checked when the visitor arrives. Only the name is shown.
        "org.security_visitors.recorded_by", // History.
        "org.service_calls.created_by", // History.
        "org.sharing_sessions.sign_in_id", // The sign-in is deleted earlier. It is only compared.
        "org.shift_handovers.created_by", // History.
        "org.skills.work_type_ids", // Checked when the skill is saved. A type that is gone needs nothing.
        "org.sku_reviews.decided_by", // History.
        "org.stock_movements.moved_by", // History. The ledger outlives the person.
        "org.stock_movements.transfer_id", // Joins the two lines of a transfer. There is no table of transfers.
        "org.stock_proposals.decided_by", // History.
        "org.stock_reservations.created_by", // History.
        "org.suggestion_decisions.decided_by", // History. Only the name is shown.
        "org.suggestions.cited_grounds", // Some of the offered ones. The rights of the reader are checked at each reading.
        "org.suggestions.created_by", // History.
        "org.suggestions.offered_grounds", // Work and procedures. The rights of the reader are checked at each reading.
        "org.suggestions.transcript_id", // The recording may be gone by then. It is only compared.
        "org.supplier_catalog_versions.created_by", // History.
        "org.supplier_offers.created_by", // History.
        "org.time_entries.user_id", // History.
        "org.transcripts.created_by", // The person. Only this person opens a draft.
        "org.translation_glossaries.published_by", // History. It outlives the person.
        "org.translations.part_id", // The source, or a section or field in a definition. Nobody looks for a record with it.
        "org.translations.reviewed_by", // History. It outlives the person.
        "org.translations.source_id", // Its kind says which table. Each reading asks for the right to the source.
        "org.user_preferences.user_id", // The person. The rows open only for that person.
        "org.vendor_ratings.rated_by", // History.
        "org.vendor_updates.recorded_by", // History. A person of the vendor or of the organization.
        "org.visits.closed_by", // History.
        "org.visits.created_by", // History.
        "org.work_calendars.series_id", // Joins the versions of one calendar. There is no table of series.
        "org.work_order_comments.author_id", // History.
        "org.work_order_comments.mentioned_ids", // Checked when the comment is written. Only the notifications use them.
        "org.work_order_dependencies.created_by", // History.
        "org.work_order_recurrences.created_by", // History.
        "org.work_order_template_follow_ups.field_id", // Stands inside the definition of a procedure. It is only compared.
        "org.work_orders.created_by", // History.
        "org.work_orders.submitted_by", // History.
        "org.work_permit_requirements.created_by", // History.
        "org.work_permit_requirements.lifted_by", // History.
        "org.work_permit_type_versions.published_by", // History.
        "org.work_permits.applicant_id", // History. This person never decides about the permit.
        "org.work_permits.closed_by", // History.
        "org.work_permits.decided_by", // History.
        "org.work_permits.handed_back_by", // History.
        "org.work_permits.reviewed_by", // History.
        "org.work_permits.started_by", // History.
        "org.work_permits.stopped_by", // History.
        "org.work_support_requests.decided_by", // History.
        "org.workforce_profiles.skill_ids", // Checked when the profile is saved. They are only compared.
        "org.workforce_profiles.work_type_ids", // The same.
        "platform.audit_events.actor_user_id", // History.
        "platform.audit_events.subject_id", // Names records of every kind, also deleted ones.
        "platform.idempotency_records.user_id", // Lives for a short time.
        "platform.outbox.lease_id", // A random mark of the worker, not a record.
    ];

    /// <summary>Has names of migrations only. The API and the worker have no right on its schema.</summary>
    private const string MigrationHistory = "migrations.schema_migrations";

    /// <summary>
    /// Every policy besides tenant_rows. One that opens rows of other organizations needs a person, a code or an
    /// identifier that the caller has chosen; one for the worker holds only while no organization is chosen, or inside
    /// the chosen one. A new policy is added here only after a look at that.
    /// </summary>
    private const string FurtherPolicies =
        """
        CREATE POLICY provider_by_id ON identity.auth_providers FOR SELECT TO proteofm_api USING (id =
            nullif(current_setting('app.provider_id', true), '')::uuid);
        CREATE POLICY invitation_by_code ON identity.invitations FOR SELECT TO proteofm_api USING (code_hash =
            decode(nullif(current_setting('app.invitation_code_hash', true), ''), 'hex'));
        CREATE POLICY invitation_by_address ON identity.invitations FOR SELECT TO proteofm_api USING (status =
            'Pending' AND normalized_email = nullif(current_setting('app.invited_address', true), ''));
        CREATE POLICY invitation_by_phone_code ON identity.invitations FOR SELECT TO proteofm_api USING (phone_code_hash =
            decode(nullif(current_setting('app.invitation_phone_code_hash', true), ''), 'hex'));
        CREATE POLICY join_link_by_code ON identity.join_links FOR SELECT TO proteofm_api USING (code_hash =
            decode(nullif(current_setting('app.join_code_hash', true), ''), 'hex'));
        CREATE POLICY join_proof_by_code ON identity.join_proofs FOR SELECT TO proteofm_api USING (code_hash =
            decode(nullif(current_setting('app.join_code_hash', true), ''), 'hex'));
        CREATE POLICY own_requests ON identity.join_requests FOR SELECT TO proteofm_api USING (user_id =
            platform.current_user_id());
        CREATE POLICY own_new_request ON identity.join_requests AS RESTRICTIVE FOR INSERT TO proteofm_api WITH
            CHECK (user_id = platform.current_user_id() AND status = 'Pending');
        CREATE POLICY own_memberships ON identity.memberships FOR SELECT USING (user_id =
            platform.current_user_id());
        CREATE POLICY own_new_membership ON identity.memberships AS RESTRICTIVE FOR INSERT TO proteofm_api WITH
            CHECK ((user_id = platform.current_user_id() OR EXISTS (SELECT 1 FROM identity.join_requests r WHERE
            r.tenant_id = memberships.tenant_id AND r.user_id = memberships.user_id AND r.status = 'Pending')) AND
            (NOT is_emergency_admin OR EXISTS (SELECT 1 FROM identity.onboarding_attempts a WHERE a.tenant_id =
            memberships.tenant_id AND a.user_id = memberships.user_id AND a.user_id =
            platform.current_user_id())));
        CREATE POLICY own_attempts ON identity.onboarding_attempts FOR SELECT TO proteofm_api USING (user_id =
            platform.current_user_id());
        CREATE POLICY own_new_attempt ON identity.onboarding_attempts AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (user_id = platform.current_user_id() AND NOT EXISTS (SELECT 1 FROM identity.memberships m
            WHERE m.tenant_id = onboarding_attempts.tenant_id));
        CREATE POLICY onboarding_by_key ON identity.onboarding_sessions FOR SELECT TO proteofm_api USING (key_hash
            = decode(nullif(current_setting('app.onboarding_key_hash', true), ''), 'hex'));
        CREATE POLICY own_onboarding ON identity.onboarding_sessions TO proteofm_api USING (user_id =
            platform.current_user_id()) WITH CHECK (user_id = platform.current_user_id());
        CREATE POLICY own_new_request ON identity.personal_data_requests AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (user_id = platform.current_user_id() AND status = 'Open');
        CREATE POLICY own_requests ON identity.personal_data_requests FOR SELECT TO proteofm_api USING (user_id =
            platform.current_user_id());
        CREATE POLICY registration_by_address ON identity.registrations TO proteofm_api USING (normalized_email =
            nullif(current_setting('app.registration_address', true), '')) WITH CHECK (normalized_email =
            nullif(current_setting('app.registration_address', true), ''));
        CREATE POLICY registration_by_code ON identity.registrations FOR SELECT TO proteofm_api USING (code_hash =
            decode(nullif(current_setting('app.registration_code_hash', true), ''), 'hex'));
        CREATE POLICY worker_mail ON identity.registrations TO proteofm_worker USING (platform.current_tenant_id()
            IS NULL) WITH CHECK (platform.current_tenant_id() IS NULL);
        CREATE POLICY end_own_sessions ON identity.sessions FOR DELETE USING (user_id =
            platform.current_user_id());
        CREATE POLICY own_sessions ON identity.sessions FOR SELECT USING (user_id = platform.current_user_id());
        CREATE POLICY session_by_key ON identity.sessions FOR SELECT USING (key_hash =
            decode(nullif(current_setting('app.session_key_hash', true), ''), 'hex'));
        CREATE POLICY own_user_rows ON identity.user_claims USING (user_id = platform.current_user_id()) WITH
            CHECK (user_id = platform.current_user_id());
        CREATE POLICY own_user_rows ON identity.user_logins USING (user_id = platform.current_user_id()) WITH
            CHECK (user_id = platform.current_user_id());
        CREATE POLICY own_user_rows ON identity.user_tokens USING (user_id = platform.current_user_id()) WITH
            CHECK (user_id = platform.current_user_id());
        CREATE POLICY invited_user ON identity.users FOR SELECT TO proteofm_api USING (EXISTS (SELECT 1 FROM
            identity.invitations i WHERE i.normalized_email = users.normalized_user_name AND i.status = 'Pending'
            AND i.code_hash = decode(nullif(current_setting('app.invitation_code_hash', true), ''), 'hex')));
        CREATE POLICY own_user ON identity.users USING (id = platform.current_user_id()) WITH CHECK (id =
            platform.current_user_id());
        CREATE POLICY owner_member_users ON identity.users FOR SELECT TO proteofm_owner USING (EXISTS (SELECT 1
            FROM identity.memberships m WHERE m.user_id = users.id AND m.tenant_id =
            platform.current_tenant_id()));
        CREATE POLICY owner_user_by_name ON identity.users FOR SELECT TO proteofm_owner USING
            (normalized_user_name = nullif(current_setting('app.user_name', true), ''));
        CREATE POLICY proven_user ON identity.users FOR SELECT TO proteofm_api USING (EXISTS (SELECT 1 FROM
            identity.join_proofs p WHERE p.normalized_email = users.normalized_user_name AND p.code_hash =
            decode(nullif(current_setting('app.join_code_hash', true), ''), 'hex')));
        CREATE POLICY registered_user ON identity.users FOR SELECT TO proteofm_api USING (EXISTS (SELECT 1 FROM
            identity.registrations r WHERE r.normalized_email = users.normalized_user_name AND r.code_hash =
            decode(nullif(current_setting('app.registration_code_hash', true), ''), 'hex')));
        CREATE POLICY worker_member_users ON identity.users FOR SELECT TO proteofm_worker USING (EXISTS (SELECT 1
            FROM identity.memberships m WHERE m.user_id = users.id AND m.tenant_id =
            platform.current_tenant_id()));
        CREATE POLICY new_ones_are_open ON org.analysis_runs AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (decision = 'Open' AND state = 'Waiting');
        CREATE POLICY not_for_vendors ON org.analysis_runs AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.analysis_runs FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND decision <> 'Accepted');
        CREATE POLICY not_for_vendors ON org.annual_budget_lines AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.annual_budget_versions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.annual_budgets AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_samples_go ON org.asset_categories AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (sample_set_id IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.asset_events AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.asset_risk_checks AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.asset_risk_checks FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.asset_risks AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.asset_transfers AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_open_change ON org.asset_transfers AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (closed_at IS NULL) WITH CHECK (true);
        CREATE POLICY only_samples_go ON org.assets AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (sample_set_id IS NOT NULL);
        CREATE POLICY worker_due ON org.assets FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND is_active AND sample_set_id IS NULL);
        CREATE POLICY worker_due ON org.assignment_policies FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND mode = 'Automatic');
        CREATE POLICY not_for_vendors ON org.assistance_settings AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.automation_rules AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.automation_versions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.budget_versions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.budgets AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_without_a_file ON org.certificate_versions AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (file_id IS NULL) WITH CHECK (true);
        CREATE POLICY worker_due ON org.certificates FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_notice_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.channel_choices AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.channel_outages AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.channel_outages FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.channels AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.channels FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL);
        CREATE POLICY new_ones_are_open ON org.cleaning_follow_ups AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (closed_at IS NULL);
        CREATE POLICY only_open_ones_change ON org.cleaning_follow_ups AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (closed_at IS NULL) WITH CHECK (true);
        CREATE POLICY worker_due ON org.cleaning_rounds FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND notice_at IS NOT NULL);
        CREATE POLICY new_ones_have_no_file ON org.compliance_documents AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (stored_at IS NULL);
        CREATE POLICY not_for_vendors ON org.condition_pilots AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY connector_by_key ON org.connectors FOR SELECT TO proteofm_api USING (key_hash =
            decode(nullif(current_setting('app.integration_key_hash', true), ''), 'hex'));
        CREATE POLICY not_for_vendors ON org.connectors AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.control_plans FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_notice_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.cost_entries AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.cost_rates AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.dashboards AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY own_rows ON org.dashboards TO proteofm_api
            USING (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id())
            WITH CHECK (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id());
        CREATE POLICY shared_rows ON org.dashboards FOR SELECT TO proteofm_api
            USING (tenant_id = platform.current_tenant_id() AND shared_with IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.dataset_snapshots AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.dataset_snapshots FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.deliveries AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.deliveries FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_try_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.environment_breaches AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.environment_documents AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_without_a_file ON org.environment_documents AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (file_id IS NULL) WITH CHECK (true);
        CREATE POLICY not_for_vendors ON org.environment_obligations AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.environment_obligations FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_look_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.environment_periods AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_without_a_result ON org.environment_periods AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (recorded_at IS NULL) WITH CHECK (true);
        CREATE POLICY new_ones_are_drafts ON org.environment_thresholds AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (state = 'Draft');
        CREATE POLICY not_for_vendors ON org.environment_thresholds AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_drafts_change ON org.environment_thresholds AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (state = 'Draft') WITH CHECK (true);
        CREATE POLICY only_samples_go ON org.escalations AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (EXISTS (SELECT 1 FROM org.work_orders w WHERE w.tenant_id = escalations.tenant_id
                AND w.id = escalations.work_order_id AND w.sample_set_id IS NOT NULL));
        CREATE POLICY only_samples_go ON org.facilities AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (sample_set_id IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.failure_analyses AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.failure_analysis_changes AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_deletions ON org.file_deletions FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL);
        CREATE POLICY new_files_wait ON org.files AS RESTRICTIVE FOR INSERT TO proteofm_api WITH CHECK
            (scan_state = 'Waiting');
        CREATE POLICY only_answer_files_change ON org.files AS RESTRICTIVE FOR UPDATE TO proteofm_api USING
            (purpose IN ('Answer', 'MessageDraft', 'Suggestion')) WITH CHECK (purpose IN ('Request', 'Message', 'Suggestion'));
        CREATE POLICY worker_files ON org.files FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND action_due_at IS NOT NULL);
        CREATE POLICY worker_unused_answers ON org.files FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND purpose IN ('Answer', 'MessageDraft')
                AND created_at < now() - interval '1 day');
        CREATE POLICY vendor_adds_evidence ON org.files AS RESTRICTIVE FOR INSERT TO proteofm_api WITH CHECK
            ((SELECT platform.current_vendor_id()) IS NULL OR (purpose = 'Work' AND EXISTS ( SELECT 1 FROM
            org.vendor_jobs j WHERE j.tenant_id = files.tenant_id AND j.work_order_id = files.work_order_id
            AND j.closed_at IS NULL AND j.vendor_id = (SELECT platform.current_vendor_id()))));
        CREATE POLICY vendor_changes_none ON org.files AS RESTRICTIVE FOR UPDATE TO proteofm_api USING
            ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id())
            IS NULL);
        CREATE POLICY vendor_reads_shared ON org.files AS RESTRICTIVE FOR SELECT TO proteofm_api USING
            ((SELECT platform.current_vendor_id()) IS NULL OR EXISTS (SELECT 1 FROM org.vendor_files f WHERE
            f.tenant_id = files.tenant_id AND f.file_id = files.id AND f.vendor_id = (SELECT
            platform.current_vendor_id())) OR (purpose = 'Work' AND created_by = platform.current_user_id()
            AND EXISTS (SELECT 1 FROM org.vendor_jobs j WHERE j.tenant_id = files.tenant_id
            AND j.work_order_id = files.work_order_id AND j.closed_at IS NULL
            AND j.vendor_id = (SELECT platform.current_vendor_id()))));
        CREATE POLICY vendor_takes_none_away ON org.files AS RESTRICTIVE FOR DELETE TO proteofm_api USING
            ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY new_ones_are_open ON org.findings AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (state = 'Open');
        CREATE POLICY worker_due ON org.findings FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_notice_at IS NOT NULL);
        CREATE POLICY guest_link_by_code ON org.guest_links FOR SELECT TO proteofm_api USING (code_hash =
            decode(nullif(current_setting('app.guest_code_hash', true), ''), 'hex'));
        CREATE POLICY guest_request_by_key ON org.guest_requests FOR SELECT TO proteofm_api USING (key_hash =
            decode(nullif(current_setting('app.guest_key_hash', true), ''), 'hex'));
        CREATE POLICY worker_open_imports ON org.import_batches FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND status IN ('Ready', 'Blocked'));
        CREATE POLICY not_for_vendors ON org.inbox_events AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_people_go ON org.inbox_events AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (kind IN ('Availability', 'Certificate'));
        CREATE POLICY only_while_open ON org.inspection_answers AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (EXISTS (SELECT 1 FROM org.inspections i WHERE i.tenant_id =
            inspection_answers.tenant_id AND i.id = inspection_answers.inspection_id AND i.status =
            'Open'));
        CREATE POLICY only_while_open ON org.inspection_evidence AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (EXISTS (SELECT 1 FROM org.inspections i WHERE i.tenant_id =
            inspection_evidence.tenant_id AND i.id = inspection_evidence.inspection_id AND i.status =
            'Open'));
        CREATE POLICY only_open_ones_change ON org.inspection_evidence AS RESTRICTIVE FOR UPDATE TO
            proteofm_api USING (EXISTS (SELECT 1 FROM org.inspections i WHERE i.tenant_id =
            inspection_evidence.tenant_id AND i.id = inspection_evidence.inspection_id AND i.status =
            'Open')) WITH CHECK (true);
        CREATE POLICY not_for_vendors ON org.inspection_program_checkpoints AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.inspection_programs AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.inspection_programs FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_at IS NOT NULL);
        CREATE POLICY new_ones_are_open ON org.inspection_round_checkpoints AS RESTRICTIVE FOR INSERT
            TO proteofm_api, proteofm_worker WITH CHECK (outcome IS NULL);
        CREATE POLICY not_for_vendors ON org.inspection_reviews AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_while_open ON org.inspection_reviews AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (EXISTS (SELECT 1 FROM org.inspections i WHERE i.tenant_id =
            inspection_reviews.tenant_id AND i.id = inspection_reviews.inspection_id AND i.status =
            'Open'));
        CREATE POLICY not_for_vendors ON org.inspection_round_checkpoints AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_open_ones_change ON org.inspection_round_checkpoints AS RESTRICTIVE FOR UPDATE
            TO proteofm_api USING (outcome IS NULL) WITH CHECK (true);
        CREATE POLICY new_ones_are_open ON org.inspection_rounds AS RESTRICTIVE FOR INSERT
            TO proteofm_api, proteofm_worker WITH CHECK (finished_at IS NULL);
        CREATE POLICY not_for_vendors ON org.inspection_rounds AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_open_ones_change ON org.inspection_rounds AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (finished_at IS NULL) WITH CHECK (true);
        CREATE POLICY new_ones_are_open ON org.inspections AS RESTRICTIVE FOR INSERT TO proteofm_api WITH
            CHECK (status = 'Open');
        CREATE POLICY only_open_ones_change ON org.inspections AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (status = 'Open') WITH CHECK (true);
        CREATE POLICY not_for_vendors ON org.interval_proposals AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_open_ones_change ON org.last_controls AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (cancelled_at IS NULL) WITH CHECK (true);
        CREATE POLICY not_for_vendors ON org.ledger_lines AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.ledger_lines FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_try_at IS NOT NULL);
        CREATE POLICY only_samples_go ON org.locations AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (sample_set_id IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.machine_alarms AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.machine_codes AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.machine_devices AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.machine_events AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_drafts_change ON org.maintenance_plan_revisions AS RESTRICTIVE FOR UPDATE USING
            (published_at IS NULL) WITH CHECK (true);
        CREATE POLICY worker_due ON org.maintenance_plans FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.manual_suggestions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.manuals AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.meters FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND ask_at IS NOT NULL);
        CREATE POLICY own_rows ON org.notification_preferences TO proteofm_api USING (tenant_id =
            platform.current_tenant_id() AND user_id = platform.current_user_id()) WITH CHECK (tenant_id =
            platform.current_tenant_id() AND user_id = platform.current_user_id());
        CREATE POLICY tenant_rows ON org.notification_preferences FOR SELECT TO proteofm_worker USING (tenant_id =
            platform.current_tenant_id());
        CREATE POLICY own_rows ON org.notifications TO proteofm_api USING (tenant_id = platform.current_tenant_id()
            AND user_id = platform.current_user_id()) WITH CHECK (tenant_id = platform.current_tenant_id() AND
            user_id = platform.current_user_id());
        CREATE POLICY tenant_rows ON org.notifications TO proteofm_worker USING (tenant_id =
            platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_only_locks ON org.parts AS RESTRICTIVE FOR UPDATE TO proteofm_worker
            USING (true) WITH CHECK (false);
        CREATE POLICY not_for_vendors ON org.outside_availabilities AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.outside_certificates AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.outside_people AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.patrol_misses AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.patrol_programs AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.patrol_rounds AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.patrol_rounds FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND notice_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.patrol_visits AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_measured ON org.place_checks FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND measured_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.procedure_sources AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.production_records AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.purchase_order_counters AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY vendor_reads_sent ON org.purchase_order_lines AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR EXISTS (
                SELECT 1 FROM org.purchase_orders AS sent
                WHERE sent.tenant_id = purchase_order_lines.tenant_id AND sent.id = purchase_order_lines.order_id
                    AND sent.sent_version = purchase_order_lines.version_number))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_drafts_grow ON org.purchase_order_lines AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (EXISTS (
                SELECT 1 FROM org.purchase_order_versions AS draft
                WHERE draft.tenant_id = purchase_order_lines.tenant_id AND draft.order_id = purchase_order_lines.order_id
                    AND draft.number = purchase_order_lines.version_number AND draft.submitted_at IS NULL));
        CREATE POLICY only_drafts_shrink ON org.purchase_order_lines AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (EXISTS (
                SELECT 1 FROM org.purchase_order_versions AS draft
                WHERE draft.tenant_id = purchase_order_lines.tenant_id AND draft.order_id = purchase_order_lines.order_id
                    AND draft.number = purchase_order_lines.version_number AND draft.submitted_at IS NULL));
        CREATE POLICY vendor_own ON org.purchase_order_updates AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id()))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL
                OR (vendor_id = (SELECT platform.current_vendor_id()) AND source = 'Portal'));
        CREATE POLICY vendor_reads_sent ON org.purchase_order_versions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR EXISTS (
                SELECT 1 FROM org.purchase_orders AS sent
                WHERE sent.tenant_id = purchase_order_versions.tenant_id AND sent.id = purchase_order_versions.order_id
                    AND sent.sent_version = purchase_order_versions.number))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_undecided_change ON org.purchase_order_versions AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (decision IS NULL) WITH CHECK (true);
        CREATE POLICY vendor_own ON org.purchase_orders AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL
                OR (vendor_id = (SELECT platform.current_vendor_id()) AND sent_version = current_version))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL
                OR (vendor_id = (SELECT platform.current_vendor_id()) AND sent_version = current_version));
        CREATE POLICY vendor_adds_none ON org.purchase_orders AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.purchase_queue_categories AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.purchase_queue_members AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.purchase_queues AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY vendor_reads_sent ON org.purchase_receipt_lines AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR EXISTS (
                SELECT 1 FROM org.purchase_orders AS sent
                WHERE sent.tenant_id = purchase_receipt_lines.tenant_id AND sent.id = purchase_receipt_lines.order_id
                    AND sent.sent_version = purchase_receipt_lines.version_number))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.purchase_receipts AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.purchase_requests AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.quick_parts AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.quote_lines AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.report_runs AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY own_rows ON org.report_runs TO proteofm_api
            USING (tenant_id = platform.current_tenant_id()
                AND (owner_id = platform.current_user_id() OR recipient_id = platform.current_user_id()))
            WITH CHECK (tenant_id = platform.current_tenant_id()
                AND (owner_id = platform.current_user_id() OR recipient_id = platform.current_user_id()));
        CREATE POLICY tenant_rows ON org.report_runs TO proteofm_worker
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.report_runs FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_try_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.report_schedules AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY own_rows ON org.report_schedules TO proteofm_api
            USING (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id())
            WITH CHECK (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id());
        CREATE POLICY tenant_rows ON org.report_schedules TO proteofm_worker
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.report_schedules FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_run_at IS NOT NULL);
        CREATE POLICY only_open_steps_change ON org.request_approval_steps AS RESTRICTIVE FOR UPDATE USING
            (decided_at IS NULL) WITH CHECK (true);
        CREATE POLICY worker_late_steps ON org.request_approval_steps FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND due_at IS NOT NULL AND decided_at IS NULL AND escalated_at IS
            NULL);
        CREATE POLICY result_link_by_code ON org.result_links FOR SELECT TO proteofm_api USING (code_hash =
            decode(nullif(current_setting('app.result_code_hash', true), ''), 'hex'));
        CREATE POLICY only_open_ones_change ON org.result_links AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (revoked_at IS NULL) WITH CHECK (true);
        CREATE POLICY worker_only_locks ON org.request_categories AS RESTRICTIVE FOR UPDATE TO proteofm_worker
            USING (true) WITH CHECK (false);
        CREATE POLICY not_for_vendors ON org.rule_runs AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.sample_sums AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.sample_sums FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.samples AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.samples FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL);
        CREATE POLICY own_rows ON org.saved_filters TO proteofm_api USING (tenant_id = platform.current_tenant_id()
            AND user_id = platform.current_user_id()) WITH CHECK (tenant_id = platform.current_tenant_id() AND
            user_id = platform.current_user_id());
        CREATE POLICY not_for_vendors ON org.security_handover_incidents AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY new_ones_wait ON org.security_handovers AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (accepted_at IS NULL AND withdrawn_at IS NULL);
        CREATE POLICY not_for_vendors ON org.security_handovers AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.security_incident_entries AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.security_incident_files AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.security_incident_notices AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY new_ones_are_open ON org.security_incidents AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (state = 'Open' AND first_response_at IS NULL);
        CREATE POLICY not_for_vendors ON org.security_incidents AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.security_incidents FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_notice_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.security_visitors AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.security_visitors FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.serial_uses AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_while_out ON org.serial_uses AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (return_id IS NULL) WITH CHECK (true);
        CREATE POLICY not_for_vendors ON org.sharing_looks AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.sharing_points AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.sharing_points FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.sharing_policies AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.sharing_sessions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_open_ones_change ON org.sharing_sessions AS RESTRICTIVE FOR UPDATE USING (ended_at IS
            NULL) WITH CHECK (true);
        CREATE POLICY worker_due ON org.sharing_sessions FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.status_names AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.suggestion_decisions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY new_ones_are_open ON org.suggestions AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (state = 'Open');
        CREATE POLICY not_for_vendors ON org.suggestions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.transcripts AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.transcripts FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND work_order_id IS NULL);
        CREATE POLICY own_rows ON org.user_preferences TO proteofm_api USING (tenant_id = platform.current_tenant_id()
            AND user_id = platform.current_user_id()) WITH CHECK (tenant_id = platform.current_tenant_id() AND
            user_id = platform.current_user_id());
        CREATE POLICY not_for_vendors ON org.sku_reviews AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_samples_go ON org.sla_periods AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (EXISTS (SELECT 1 FROM org.work_orders w WHERE w.tenant_id = sla_periods.tenant_id
                AND w.id = sla_periods.work_order_id AND w.sample_set_id IS NOT NULL));
        CREATE POLICY only_open_periods_change ON org.sla_periods AS RESTRICTIVE FOR UPDATE USING (ended_at IS
            NULL) WITH CHECK (true);
        CREATE POLICY worker_escalations ON org.sla_periods FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_escalation_at IS NOT NULL);
        CREATE POLICY only_drafts_change ON org.sla_policies AS RESTRICTIVE FOR UPDATE USING (published_at IS
            NULL) WITH CHECK (true);
        CREATE POLICY only_drafts_go ON org.sla_policies AS RESTRICTIVE FOR DELETE USING (published_at IS NULL);
        CREATE POLICY worker_due ON org.stock_balances FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND check_due_at IS NOT NULL);
        CREATE POLICY only_open_ones_change ON org.stock_proposals AS RESTRICTIVE FOR UPDATE TO proteofm_api USING
            (state = 'Open') WITH CHECK (true);
        CREATE POLICY not_for_vendors ON org.stock_sources AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.supplier_catalog_versions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.supplier_offers AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY new_ones_have_a_finding ON org.threshold_follow_ups AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (finding_id IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.translation_glossaries AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.translation_settings AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.translations AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY vendor_reads_own ON org.vendor_access_jobs AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id())) WITH
            CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY vendor_reads_own ON org.vendor_accesses AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id())) WITH
            CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.vendor_assets AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.vendor_categories AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY vendor_reads_own ON org.vendor_contracts AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id())) WITH
            CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.vendor_contracts FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_notice_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.vendor_documents AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.vendor_documents FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_notice_at IS NOT NULL);
        CREATE POLICY vendor_own ON org.vendor_files AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id())) WITH
            CHECK ((SELECT platform.current_vendor_id()) IS NULL OR (vendor_id = (SELECT
            platform.current_vendor_id()) AND source = 'Portal'));
        CREATE POLICY vendor_takes_none_away ON org.vendor_files AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY vendor_adds_none ON org.vendor_jobs AS RESTRICTIVE FOR INSERT TO proteofm_api WITH CHECK
            ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY vendor_changes_open_ones ON org.vendor_jobs AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR closed_at IS NULL) WITH CHECK (true);
        CREATE POLICY vendor_own ON org.vendor_jobs AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id())) WITH
            CHECK ((SELECT platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT
            platform.current_vendor_id()));
        CREATE POLICY not_for_vendors ON org.vendor_parts AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.vendor_ratings AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.vendor_sites AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY vendor_own ON org.vendor_updates AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL OR (vendor_id = (SELECT platform.current_vendor_id()) AND
            source = 'Portal')) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL OR (vendor_id =
            (SELECT platform.current_vendor_id()) AND source = 'Portal'));
        CREATE POLICY vendor_reads_own ON org.vendors AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL OR id = (SELECT platform.current_vendor_id())) WITH CHECK
            ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_only_locks ON org.warehouses AS RESTRICTIVE FOR UPDATE TO proteofm_worker
            USING (true) WITH CHECK (false);
        CREATE POLICY only_drafts_change ON org.work_calendars AS RESTRICTIVE FOR UPDATE USING (published_at IS
            NULL) WITH CHECK (true);
        CREATE POLICY only_drafts_go ON org.work_calendars AS RESTRICTIVE FOR DELETE USING (published_at IS NULL);
        CREATE POLICY not_for_vendors ON org.work_materials AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.work_order_template_parts AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_rules_in_force_change ON org.work_order_recurrences AS RESTRICTIVE FOR UPDATE USING
            (ended_at IS NULL) WITH CHECK (true);
        CREATE POLICY worker_due ON org.work_order_recurrences FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND next_at IS NOT NULL);
        CREATE POLICY worker_reminders ON org.work_orders FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND remind_at IS NOT NULL AND reminded_at IS NULL);
        CREATE POLICY worker_postponed ON org.work_orders FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND status = 'Postponed');
        CREATE POLICY vendor_work ON org.work_orders AS RESTRICTIVE TO proteofm_api USING ((SELECT
            platform.current_vendor_id()) IS NULL OR EXISTS (SELECT 1 FROM org.vendor_jobs j WHERE j.tenant_id
            = work_orders.tenant_id AND j.work_order_id = work_orders.id AND j.vendor_id = (SELECT
            platform.current_vendor_id()))) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.work_permit_types AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.work_permit_type_versions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.work_permit_requirements AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.work_permits AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.work_permit_crew AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY needs_of_work_stay ON org.work_permit_requirements AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (work_order_id IS NULL);
        CREATE POLICY new_ones_are_drafts ON org.work_permits AS RESTRICTIVE FOR INSERT TO proteofm_api WITH CHECK
            (state = 'Draft' AND reviewed_by IS NULL AND decided_by IS NULL AND started_at IS NULL);
        CREATE POLICY worker_due ON org.work_permits FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL AND state IN ('Approved', 'Active'));
        CREATE POLICY worker_lease ON platform.outbox FOR SELECT TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL);
        CREATE POLICY worker_lease_update ON platform.outbox FOR UPDATE TO proteofm_worker USING
            (platform.current_tenant_id() IS NULL) WITH CHECK (platform.current_tenant_id() IS NULL);
        CREATE POLICY current_tenant ON platform.tenants USING (id = platform.current_tenant_id()) WITH CHECK (id
            = platform.current_tenant_id());
        CREATE POLICY own_tenants ON platform.tenants FOR SELECT USING (EXISTS (SELECT 1 FROM identity.memberships
            m WHERE m.tenant_id = tenants.id AND m.user_id = platform.current_user_id() AND m.is_active));
        CREATE POLICY owner_tenants ON platform.tenants FOR SELECT TO proteofm_owner USING (true);
        CREATE POLICY tenant_by_slug ON platform.tenants FOR SELECT USING (slug =
            nullif(current_setting('app.tenant_slug', true), ''));
        CREATE POLICY only_samples_go ON org.time_entries AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (EXISTS (SELECT 1 FROM org.work_orders w WHERE w.tenant_id = time_entries.tenant_id
                AND w.id = time_entries.work_order_id AND w.sample_set_id IS NOT NULL));
        CREATE POLICY only_samples_go ON org.work_orders AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (sample_set_id IS NOT NULL);
        """;

    private TestOrganization own = null!;
    private TestOrganization other = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        own = await TestOrganization.CreateAsync(database);
        other = await TestOrganization.CreateAsync(database);
        await IsolationSeed.FillAsync(own);
        await IsolationSeed.FillAsync(other);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task TheSeedReachesEveryTable()
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        var empty = new List<string>();
        foreach (var table in await TablesAsync(connection, "c.relkind = 'r' AND " + HasTenant))
        {
            if (await CountAsync(connection, table, own.Id) is null or 0
                || await CountAsync(connection, table, other.Id) is null or 0)
            {
                empty.Add(table);
            }
        }

        Assert.Empty(empty);
    }

    [Theory]
    [InlineData(Api)]
    [InlineData(Worker)]
    public async Task WithoutAnOrganizationThereIsNothing(string role)
    {
        await using var connection = await OpenAsync(role);
        var open = new List<string>();
        foreach (var table in await TablesAsync(connection, "c.relkind IN ('r', 'v')"))
        {
            if (await CountAsync(connection, table) is > 0)
            {
                open.Add(table);
            }
        }

        Assert.Equal(role == Worker ? [Registrations, .. Discovery] : [], open);
    }

    [Theory]
    [InlineData(Api)]
    [InlineData(Worker)]
    public async Task InsideAnOrganizationTheOtherOneDoesNotExist(string role)
    {
        await using var connection = await OpenAsync(role);
        await ChooseAsync(connection, own.Id);
        var (seen, foreign) = (new List<string>(), new List<string>());
        foreach (var table in await TablesAsync(connection, "c.relkind IN ('r', 'v') AND " + HasTenant))
        {
            var mine = await CountAsync(connection, table, own.Id);
            if (mine is > 0)
            {
                seen.Add(table);
            }

            if (await CountAsync(connection, table) != mine)
            {
                foreign.Add(table);
            }
        }

        Assert.Empty(foreign);
        // This connection of the API has no signed-in person, so nothing of a person shows there.
        string[] hidden = role == Worker ? [] : [.. WorkerOnly, .. Personal];
        Assert.Superset(Discovery.Except(hidden).ToHashSet(), seen.ToHashSet());
        Assert.Equal(role == Worker ? WorkerOnly : [], seen.Intersect(WorkerOnly));
        Assert.Equal(1L, await CountAsync(connection, "platform.tenants"));
    }

    [Theory]
    [InlineData(Api)]
    [InlineData(Worker)]
    public async Task InsideAnOrganizationNothingOfTheOtherOneChanges(string role)
    {
        await using var connection = await OpenAsync(role);
        await ChooseAsync(connection, own.Id);
        var commands = await ReadAsync(
            connection,
            $"""
            SELECT format('UPDATE %s SET %2$I = %2$I WHERE tenant_id = $1', c.oid::regclass, (
                SELECT a.attname FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped AND a.attgenerated = ''
                    AND has_column_privilege(c.oid, a.attnum, 'UPDATE') ORDER BY a.attnum LIMIT 1))
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE {OwnSchemas} AND c.relkind = 'r' AND {HasTenant} AND has_any_column_privilege(c.oid, 'UPDATE')
            UNION ALL
            SELECT format('DELETE FROM %s WHERE tenant_id = $1', c.oid::regclass)
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE {OwnSchemas} AND c.relkind = 'r' AND {HasTenant} AND has_table_privilege(c.oid, 'DELETE')
            """);
        var changed = new List<string>();
        foreach (var sql in commands)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue(other.Id);
            if (await command.ExecuteNonQueryAsync(Token) != 0)
            {
                changed.Add(sql);
            }
        }

        Assert.NotEmpty(commands);
        Assert.Empty(changed);
    }

    [Fact]
    public async Task EveryTableBindsReadingAndWritingToTheOrganization()
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.OwnerConnection);

        Assert.Equal(Personal, await TablesAsync(
            connection,
            $"""
            c.relkind = 'r' AND {HasTenant} AND NOT EXISTS (
                SELECT 1 FROM pg_policies p WHERE p.schemaname = n.nspname AND p.tablename = c.relname
                AND p.policyname = 'tenant_rows' AND p.cmd = 'ALL' AND p.permissive = 'PERMISSIVE'
                AND p.roles = ARRAY['public']::name[] AND p.qual = '(tenant_id = platform.current_tenant_id())'
                AND p.with_check = p.qual)
            """));
    }

    /// <summary>A table without an organization would be open to everybody, and the other tests would not see it.</summary>
    [Fact]
    public async Task EveryTableBelongsToAnOrganizationOrIsNamedHere()
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);

        Assert.Equal(Shared.Order(StringComparer.Ordinal), await TablesAsync(
            connection,
            """
            c.relkind IN ('r', 'p', 'f', 'm') AND NOT EXISTS (SELECT 1 FROM pg_attribute t
                WHERE t.attrelid = c.oid AND t.attname = 'tenant_id' AND t.attnotnull AND NOT t.attisdropped)
            """));
        Assert.Equal([MigrationHistory], await TablesAsync(
            connection, "c.relkind IN ('r', 'p', 'f', 'm') AND NOT (c.relrowsecurity AND c.relforcerowsecurity)"));
    }

    /// <summary>
    /// Compares whole policies, so that no added condition stays unseen. PostgreSQL rewrites a policy when it stores it.
    /// For that reason a database of its own gets the expected ones, and both forms come from PostgreSQL.
    /// </summary>
    [Fact]
    public async Task TheFurtherPoliciesAreExactlyTheNamedOnes()
    {
        // A policy with the general name counts too, unless it is the general rule word for word and for everybody.
        const string Further =
            """
            FROM pg_policies WHERE policyname <> 'tenant_rows' OR qual <> '(tenant_id = platform.current_tenant_id())'
                OR roles <> ARRAY['public']::name[]
            """;
        const string Policies =
            $"""
            SELECT format('%s.%s %s %s %s %s USING %s CHECK %s', schemaname, tablename, policyname, permissive,
                roles::text, cmd, coalesce(qual, '-'), coalesce(with_check, '-')) COLLATE "C"
            {Further} ORDER BY 1
            """;
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync(Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        var present = await ReadAsync(connection, Policies);

        var drops = await ReadAsync(
            connection,
            $"""
            SELECT format('DROP POLICY %I ON %I.%I;', policyname, schemaname, tablename)
            {Further}
            """);
        await using var replace = new NpgsqlCommand(string.Join('\n', [.. drops, FurtherPolicies]), connection);
        await replace.ExecuteNonQueryAsync(Token);

        Assert.Equal(await ReadAsync(connection, Policies), present);
    }

    /// <summary>
    /// Looks only at foreign keys whose two tables both have the column. A relation from a table without a site is not
    /// seen here (its trigger, for example from a service level to its policy, has a test in
    /// <see cref="CrossingRelationTests"/>), and an identifier without a foreign key stands in
    /// <see cref="AnIdentifierWithoutAForeignKeyIsNamedHere"/>.
    /// </summary>
    /// <param name="column">The column that both tables have.</param>
    /// <param name="guarded">
    /// Kept by a trigger. Only the center of a place needs none: it has either a facility or an asset, never both.
    /// </param>
    [Theory]
    [InlineData("tenant_id")]
    [InlineData(
        "facility_id",
        "fk_asset_events_assets_tenant_id_asset_id",
        "fk_cleaning_follow_ups_cleaning_programs_tenant_id_program_id",
        "fk_cleaning_follow_ups_work_orders_tenant_id_work_order_id",
        "fk_cost_entries_assets_tenant_id_asset_id", "fk_cost_entries_cost_rates_tenant_id_rate_id",
        "fk_cost_entries_vendor_jobs_tenant_id_vendor_id_vendor_job_id",
        "fk_findings_assets_tenant_id_asset_id", "fk_inspection_program_checkpoints_assets_tenant_id_asset_id",
        "fk_inspection_round_checkpoints_assets_tenant_id_asset_id", "fk_inspections_assets_tenant_id_asset_id",
        "fk_place_centers_assets_tenant_id_asset_id", "fk_work_orders_assets_tenant_id_asset_id")]
    public async Task ARelationKeepsTheOrganizationAndTheSite(string column, params string[] guarded)
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.OwnerConnection);
        var loose = await ReadAsync(
            connection,
            """
            SELECT f.conname FROM pg_constraint f
            JOIN pg_attribute child ON child.attrelid = f.conrelid AND child.attname = $1
            JOIN pg_attribute parent ON parent.attrelid = f.confrelid AND parent.attname = $1
            WHERE f.contype = 'f' AND NOT EXISTS (
                SELECT 1 FROM unnest(f.conkey, f.confkey) AS pair(child, parent)
                WHERE pair.child = child.attnum AND pair.parent = parent.attnum)
            ORDER BY f.conname
            """,
            column);

        Assert.Equal(guarded, loose);
    }

    /// <summary>Identifiers inside of texts and JSON stay unseen.</summary>
    [Fact]
    public async Task AnIdentifierWithoutAForeignKeyIsNamedHere()
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.OwnerConnection);

        Assert.Equal(Unchecked, await ReadAsync(
            connection,
            $"""
            SELECT (c.oid::regclass::text || '.' || a.attname) COLLATE "C"
            FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE {OwnSchemas} AND c.relkind = 'r' AND {HasTenant} AND a.attnum > 0 AND NOT a.attisdropped
                AND a.atttypid IN ('uuid'::regtype, 'uuid[]'::regtype) AND a.attname NOT IN ('id', 'tenant_id')
                AND NOT EXISTS (SELECT 1 FROM pg_constraint f
                    WHERE f.contype = 'f' AND f.conrelid = c.oid AND a.attnum = ANY (f.conkey))
            ORDER BY 1
            """));
    }

    private const string HasTenant =
        "EXISTS (SELECT 1 FROM pg_attribute t WHERE t.attrelid = c.oid AND t.attname = 'tenant_id' AND NOT t.attisdropped)";

    private Task<NpgsqlConnection> OpenAsync(string role) =>
        DatabaseFixture.OpenAsync(role == Worker ? database.WorkerConnection : database.ApiConnection);

    /// <summary>For the whole connection, because a refused statement would end a transaction.</summary>
    private static async Task ChooseAsync(NpgsqlConnection connection, Guid organization)
    {
        await using var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, false)", connection);
        command.Parameters.AddWithValue(organization.ToString());
        await command.ExecuteNonQueryAsync(Token);
    }

    private static Task<List<string>> TablesAsync(NpgsqlConnection connection, string condition) => ReadAsync(
        connection,
        $"""
        SELECT c.oid::regclass::text COLLATE "C" FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE {OwnSchemas} AND {condition} ORDER BY 1
        """);

    private static async Task<List<string>> ReadAsync(NpgsqlConnection connection, string sql, params string[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values)
        {
            command.Parameters.AddWithValue(value);
        }

        var rows = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token))
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    /// <summary>Counts the visible rows. Without a right on the table there is no count.</summary>
    private static async Task<long?> CountAsync(NpgsqlConnection connection, string table, Guid? organization = null)
    {
        await using var command = new NpgsqlCommand(
            $"SELECT count(*) FROM {table}" + (organization is null ? string.Empty : " WHERE tenant_id = $1"), connection);
        if (organization is { } id)
        {
            command.Parameters.AddWithValue(id);
        }

        try
        {
            return (long)(await command.ExecuteScalarAsync(Token))!;
        }
        catch (PostgresException refused) when (refused.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            return null;
        }
    }
}
