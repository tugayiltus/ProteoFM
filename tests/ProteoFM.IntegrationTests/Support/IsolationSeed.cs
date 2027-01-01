namespace ProteoFM.IntegrationTests.Support;

/// <summary>
/// Puts at least one record of an organization into every table that belongs to organizations. A new table gets its
/// record here; without it the isolation tests fail. The work waits until 2099, so that no worker of another test takes it.
/// </summary>
internal static class IsolationSeed
{
    private const string Member = "(SELECT id FROM identity.memberships WHERE tenant_id = $1)";
    private const string Person = "(SELECT user_id FROM identity.memberships WHERE tenant_id = $1)";
    private const string Site = "(SELECT id FROM org.facilities WHERE tenant_id = $1)";

    /// <summary>The organization still has only its first member and its first facility.</summary>
    public static async Task FillAsync(TestOrganization organization)
    {
        foreach (var statement in Statements)
        {
            await organization.ExecuteAsync(statement, organization.Id);
        }
    }

    private static readonly string[] Statements =
    [
        $"""
        WITH department AS (
            INSERT INTO org.departments (tenant_id, id, code, name, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), 'D', 'D', true, now(), 1) RETURNING id),
        team AS (
            INSERT INTO org.teams (tenant_id, id, facility_id, name, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), {Site}, 'T', true, now(), 1) RETURNING id),
        location AS (
            INSERT INTO org.locations (tenant_id, id, facility_id, kind, code, name, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), {Site}, 'Area', 'L', 'L', true, now(), 1) RETURNING id),
        location_label AS (
            INSERT INTO org.location_labels (tenant_id, id, facility_id, location_id, code, created_at)
            SELECT $1, gen_random_uuid(), {Site}, id, left(md5(random()::text), 10), now() FROM location),
        department_member AS (
            INSERT INTO org.department_members (tenant_id, department_id, membership_id)
            SELECT $1, id, {Member} FROM department)
        INSERT INTO org.team_members (tenant_id, team_id, membership_id) SELECT $1, id, {Member} FROM team
        """,
        $"""
        WITH category AS (
            INSERT INTO org.asset_categories (tenant_id, id, code, name, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), 'C', 'C', true, now(), 1) RETURNING id),
        definition AS (
            INSERT INTO org.asset_attribute_definitions
                (tenant_id, id, category_id, key, "group", label, type, options, is_required, position, is_active)
            SELECT $1, gen_random_uuid(), id, 'k', 'Physical', 'K', 'Text', '{"{}"}', false, 0, true
            FROM category RETURNING id),
        asset AS (
            INSERT INTO org.assets (tenant_id, id, facility_id, category_id, code, name, criticality, operating_status,
                is_active, created_at, version)
            SELECT $1, gen_random_uuid(), {Site}, id, 'A', 'A', 'Low', 'NotTracked', true, now(), 1
            FROM category RETURNING id),
        file AS (
            INSERT INTO org.files (tenant_id, id, purpose, asset_id, name, content_type, size, created_by, created_at,
                action_due_at)
            SELECT $1, gen_random_uuid(), 'Asset', id, 'F', 'application/pdf', 1, gen_random_uuid(), now(),
                '2099-01-01Z' FROM asset),
        deletion AS (
            INSERT INTO org.file_deletions (tenant_id, file_id, due_at, attempts, created_at)
            VALUES ($1, gen_random_uuid(), '2099-01-01Z', 0, now())),
        label AS (
            INSERT INTO org.asset_labels (tenant_id, id, asset_id, code, created_at)
            SELECT $1, gen_random_uuid(), id, left(md5(random()::text), 10), now() FROM asset)
        INSERT INTO org.asset_attribute_values (tenant_id, asset_id, definition_id, value)
        SELECT $1, asset.id, definition.id, 'v' FROM definition, asset
        """,
        $$"""
        WITH category AS (
            INSERT INTO org.request_categories (tenant_id, id, name, priority, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), 'C', 'Low', true, now(), 1) RETURNING id),
        handler AS (
            INSERT INTO org.request_category_teams (tenant_id, category_id, team_id, facility_id)
            SELECT $1, category.id, team.id, team.facility_id
            FROM category, org.teams AS team WHERE team.tenant_id = $1),
        service AS (
            INSERT INTO org.request_definitions (tenant_id, id, category_id, title, description, position, facility_ids,
                department_ids, draft, is_active, created_at, version)
            SELECT $1, gen_random_uuid(), id, 'S', 'D', 0, '{}', '{}', '{"format":1,"sections":[]}', false, now(), 1
            FROM category RETURNING id),
        form AS (
            INSERT INTO org.request_definition_versions (tenant_id, id, definition_id, number, title, description,
                definition, published_at)
            SELECT $1, gen_random_uuid(), id, 1, 'S', 'D', '{"format":1,"sections":[]}', now() FROM service RETURNING id),
        code AS (
            INSERT INTO org.closure_codes (tenant_id, id, name, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), 'C', true, now(), 1)),
        template AS (
            INSERT INTO org.work_order_templates (tenant_id, id, name, title, description, work_type_id, priority,
                is_active, created_at, version)
            SELECT $1, gen_random_uuid(), 'T', 'T', 'D', id, 'Low', true, now(), 1
            FROM org.work_types WHERE tenant_id = $1 AND key = 'inspection' RETURNING id),
        opened AS (
            INSERT INTO org.work_order_templates (tenant_id, id, name, title, description, work_type_id, priority,
                is_active, created_at, version)
            SELECT $1, gen_random_uuid(), 'O', 'O', 'D', id, 'Low', true, now(), 1
            FROM org.work_types WHERE tenant_id = $1 AND key = 'inspection' RETURNING id),
        follow_up AS (
            INSERT INTO org.work_order_template_follow_ups (tenant_id, template_id, field_id, opens_template_id)
            SELECT $1, template.id, gen_random_uuid(), opened.id FROM template, opened),
        procedure AS (
            INSERT INTO org.procedures (tenant_id, id, code, title, description, draft, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), 'P', 'P', 'D', '{"format":1,"sections":[]}', true, now(), 1)
            RETURNING id),
        procedure_version AS (
            INSERT INTO org.procedure_versions (tenant_id, id, procedure_id, number, title, description, definition,
                published_at)
            SELECT $1, gen_random_uuid(), id, 1, 'P', 'D', '{"format":1,"sections":[]}', now() FROM procedure
            RETURNING id),
        procedure_document AS (
            INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at,
                action_due_at)
            VALUES ($1, gen_random_uuid(), 'Procedure', 'F', 'application/pdf', 1, gen_random_uuid(), now(),
                '2099-01-01Z') RETURNING id),
        procedure_file AS (
            INSERT INTO org.procedure_files (tenant_id, procedure_id, file_id)
            SELECT $1, procedure.id, procedure_document.id FROM procedure, procedure_document),
        procedure_version_file AS (
            INSERT INTO org.procedure_version_files (tenant_id, version_id, procedure_id, file_id)
            SELECT $1, procedure_version.id, procedure.id, procedure_document.id
            FROM procedure_version, procedure, procedure_document),
        calendar AS (
            INSERT INTO org.work_calendars (tenant_id, id, series_id, number, name, time_zone, hours, holidays,
                created_at, version)
            VALUES ($1, gen_random_uuid(), gen_random_uuid(), 1, 'C', 'UTC',
                '[{"day":1,"fromMinute":0,"toMinute":60}]', '{}', now(), 1) RETURNING id),
        policy AS (
            INSERT INTO org.sla_policies (tenant_id, id, number, calendar_series_id, targets, pausing_reasons,
                created_at, version)
            SELECT $1, gen_random_uuid(), 1, id, '[]', '{}', now(), 1 FROM calendar RETURNING id),
        counter AS (INSERT INTO org.work_order_counters (tenant_id, year, last) VALUES ($1, 2026, 1)),
        type_grant AS (
            INSERT INTO org.work_type_grants (tenant_id, membership_id, work_type_id, created_at)
            SELECT $1, {{Member}}, id, now() FROM org.work_types WHERE tenant_id = $1),
        viewing AS (
            INSERT INTO org.user_preferences (tenant_id, user_id, date_format, week_start)
            VALUES ($1, {{Person}}, 'Language', 'Monday')),
        saved_filter AS (
            INSERT INTO org.saved_filters (tenant_id, id, user_id, name, filter, created_at, version)
            VALUES ($1, gen_random_uuid(), {{Person}}, 'F', '{}', now(), 1)),
        dashboard AS (
            INSERT INTO org.dashboards (tenant_id, id, user_id, name, cards, created_at, version)
            VALUES ($1, gen_random_uuid(), {{Person}}, 'D', '[]', now(), 1)),
        report_schedule AS (
            INSERT INTO org.report_schedules (tenant_id, id, user_id, facility_id, name, report_id, filter, format, language, frequency,
                minute, recipient_ids, valid_until, state, next_run_at, created_at, version)
            VALUES ($1, gen_random_uuid(), {{Person}}, {{Site}}, 'R', 'R01', '{}', 'Csv', 'de', 'Daily', 0, ARRAY[{{Member}}],
                '2099-01-01', 'Active', '2099-01-01Z', now(), 1) RETURNING id),
        report_run AS (
            INSERT INTO org.report_runs (tenant_id, id, schedule_id, owner_id, recipient_id, name, report_id, filter, format, language,
                period_from, period_to, state, attempts, next_try_at, created_at, version)
            SELECT $1, gen_random_uuid(), id, {{Person}}, {{Person}}, 'R', 'R01', '{}', 'Csv', 'de', current_date, current_date,
                'Failed', 1, '2099-01-01Z', now(), 1 FROM report_schedule),
        rules AS (
            INSERT INTO org.escalation_rule_sets (tenant_id, id, levels, created_at, version)
            VALUES ($1, gen_random_uuid(), '[]', now(), 1)),
        work AS (
            INSERT INTO org.work_orders (tenant_id, id, year, sequence, is_request, status, postponed_until, facility_id,
                work_type_id, priority, title, description, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), 2026, 1, false, 'Postponed', '2099-01-01Z', {{Site}}, id, 'Low', 'T', 'D',
                gen_random_uuid(), now(), 1
            FROM org.work_types WHERE tenant_id = $1 AND key = 'inspection' RETURNING id),
        answers AS (
            INSERT INTO org.request_answer_sets (tenant_id, work_order_id, definition_version_id, answers, created_at)
            SELECT $1, work.id, form.id, '[]', now() FROM work, form),
        routing AS (
            INSERT INTO org.request_routings (tenant_id, id, draft, updated_at, version)
            VALUES ($1, gen_random_uuid(), '[]', now(), 1)),
        routing_rules AS (
            INSERT INTO org.request_routing_rule_versions (tenant_id, id, number, rules, published_at)
            VALUES ($1, gen_random_uuid(), 1, '[]', now()) RETURNING id),
        route AS (
            INSERT INTO org.request_routes (tenant_id, work_order_id, rule_version_id, rule_id)
            SELECT $1, work.id, routing_rules.id, gen_random_uuid() FROM work, routing_rules),
        step AS (
            INSERT INTO org.request_approval_steps (tenant_id, id, work_order_id, position, approver_id, opened_at, due_at)
            SELECT $1, gen_random_uuid(), id, 1, {{Member}}, now(), '2099-01-01Z' FROM work),
        period AS (
            INSERT INTO org.sla_periods (tenant_id, id, work_order_id, policy_id, calendar_id, started_at, is_reopened,
                priority, paused_time, next_escalation_at)
            SELECT $1, gen_random_uuid(), work.id, policy.id, calendar.id, now(), false, 'Low', interval '0',
                '2099-01-01Z'
            FROM work, policy, calendar),
        comment AS (
            INSERT INTO org.work_order_comments (tenant_id, id, work_order_id, author_id, text, mentioned_ids, created_at)
            SELECT $1, gen_random_uuid(), id, gen_random_uuid(), 'T', '{}', now() FROM work),
        notification AS (
            INSERT INTO org.notifications (tenant_id, id, user_id, work_order_id, kind, event_key, created_at)
            SELECT $1, gen_random_uuid(), {{Person}}, id, 'Assigned', 'E', now() FROM work),
        preference AS (
            INSERT INTO org.notification_preferences (tenant_id, user_id, comments, mentions, overdue, status, email)
            VALUES ($1, {{Person}}, true, true, true, true, false)),
        recurrence AS (
            INSERT INTO org.work_order_recurrences (tenant_id, id, source_id, number, mode, unit, every, anchor_on,
                local_minute, latest_id, next_on, next_at, created_by, created_at)
            SELECT $1, gen_random_uuid(), id, 1, 'Calendar', 'Day', 1, '2099-01-01', 0, id, '2099-01-01', '2099-01-01Z',
                gen_random_uuid(), now() FROM work),
        plan AS (
            INSERT INTO org.maintenance_plans (tenant_id, id, asset_id, next_at, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), id, '2099-01-01Z', gen_random_uuid(), now(), 1
            FROM org.assets WHERE tenant_id = $1 RETURNING id),
        revision AS (
            INSERT INTO org.maintenance_plan_revisions (tenant_id, id, plan_id, number, title, description, work_type_id,
                category_id, priority, estimate_minutes, assignee_id, unit, every, starts_on, local_minute, time_zone,
                months, skipped_days, warning_days, created_by, created_at)
            SELECT $1, gen_random_uuid(), plan.id, 1, 'T', 'D', type.id, category.id, 'Low', 60, {{Member}}, 'Day', 1,
                '2099-01-01', 0, 'UTC', '{}', '{}', 0, gen_random_uuid(), now()
            FROM plan, category, org.work_types type WHERE type.tenant_id = $1 AND type.key = 'inspection'
            RETURNING id, plan_id),
        occurrence AS (
            INSERT INTO org.maintenance_occurrences (tenant_id, id, plan_id, revision_id, period_on, first_due_at, due_at,
                state)
            SELECT $1, gen_random_uuid(), plan_id, id, '2099-01-01', '2099-01-01Z', '2099-01-02Z', 'Planned'
            FROM revision RETURNING id),
        move AS (
            INSERT INTO org.maintenance_moves (tenant_id, id, occurrence_id, from_due_at, to_due_at, reason, moved_by,
                moved_at)
            SELECT $1, gen_random_uuid(), id, '2099-01-01Z', '2099-01-02Z', 'R', gen_random_uuid(), now()
            FROM occurrence),
        failure_mode AS (
            INSERT INTO org.failure_modes (tenant_id, id, name, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), 'F', true, now(), 1) RETURNING id),
        downtime AS (
            INSERT INTO org.downtimes (tenant_id, id, asset_id, is_planned, started_at, failure_mode_id, reason,
                recorded_by, recorded_at, version)
            SELECT $1, gen_random_uuid(), asset.id, false, now(), failure_mode.id, 'R', gen_random_uuid(), now(), 1
            FROM org.assets asset, failure_mode WHERE asset.tenant_id = $1 RETURNING id),
        correction AS (
            INSERT INTO org.downtime_corrections (tenant_id, id, downtime_id, is_planned, started_at, reason,
                correction_reason, corrected_by, corrected_at)
            SELECT $1, gen_random_uuid(), id, false, now(), 'R', 'C', gen_random_uuid(), now() FROM downtime),
        meter AS (
            INSERT INTO org.meters (tenant_id, id, asset_id, name, unit, kind, interval_days, reading_title,
                reading_work_type_id, reading_team_id, next_reading_at, ask_at, epoch, is_active, version, created_by,
                created_at, changed_by)
            SELECT $1, gen_random_uuid(), asset.id, 'M', 'h', 'Counter', 1, 'R', type.id, team.id, '2099-01-01Z',
                '2099-01-01Z', 0, true, 1, gen_random_uuid(), now(), gen_random_uuid()
            FROM org.assets asset, org.work_types type, org.teams team
            WHERE asset.tenant_id = $1 AND type.tenant_id = $1 AND type.key = 'inspection' AND team.tenant_id = $1
            LIMIT 1 RETURNING id, reading_work_type_id, reading_team_id),
        reading AS (
            INSERT INTO org.meter_readings (tenant_id, id, meter_id, kind, epoch, value, observed_at, recorded_at,
                recorded_by)
            SELECT $1, gen_random_uuid(), id, 'Reading', 0, 1, now(), now(), gen_random_uuid() FROM meter
            RETURNING id),
        meter_rule AS (
            INSERT INTO org.meter_rules (tenant_id, id, meter_id, condition, threshold, start_epoch, start_set_at, title,
                description, work_type_id, priority, team_id, is_active, version, created_by, created_at, changed_by)
            SELECT $1, gen_random_uuid(), id, 'Above', 0, 0, now(), 'T', 'D', reading_work_type_id, 'Low',
                reading_team_id, true, 1, gen_random_uuid(), now(), gen_random_uuid() FROM meter RETURNING id),
        crossing AS (
            INSERT INTO org.meter_crossings (tenant_id, id, rule_id, period, reading_id, work_order_id, crossed_at)
            SELECT $1, gen_random_uuid(), meter_rule.id, 1, reading.id, work.id, now() FROM meter_rule, reading, work),
        definition AS (
            INSERT INTO org.measurement_definitions (tenant_id, meter_id, kind, decimals, reviews_invalid_device)
            SELECT $1, id, 'K', 0, true FROM meter),
        measured_limit AS (
            INSERT INTO org.measurement_limits (tenant_id, id, meter_id, number, valid_from, operator, upper, makes_work,
                created_by, created_at)
            SELECT $1, gen_random_uuid(), id, 1, now(), 'Above', 1, false, gen_random_uuid(), now() FROM meter
            RETURNING id),
        alarm AS (
            INSERT INTO org.measurement_alarms (tenant_id, id, meter_id, limit_id, reading_id, started_at, opened_at)
            SELECT $1, gen_random_uuid(), meter.id, measured_limit.id, reading.id, now(), now()
            FROM meter, measured_limit, reading),
        review AS (
            INSERT INTO org.measurement_reviews (tenant_id, reading_id, is_accepted, reason, decided_by, decided_at)
            SELECT $1, id, true, 'R', gen_random_uuid(), now() FROM reading),
        reading_task AS (
            INSERT INTO org.meter_reading_tasks (tenant_id, id, meter_id, work_order_id, asked_at)
            SELECT $1, gen_random_uuid(), meter.id, work.id, now() FROM meter, work),
        escalation AS (
            INSERT INTO org.escalations (tenant_id, id, work_order_id, recipients, reason, actor_user_id, created_at)
            SELECT $1, gen_random_uuid(), id, '{}', 'R', gen_random_uuid(), now() FROM work)
        INSERT INTO org.time_entries (tenant_id, id, work_order_id, user_id, kind, started_at)
        SELECT $1, gen_random_uuid(), id, gen_random_uuid(), 'Timer', now() FROM work
        """,
        $"""
        WITH provider AS (
            INSERT INTO identity.auth_providers (tenant_id, id, kind, name, authority_key, settings, is_enabled,
                revision, created_at)
            VALUES ($1, gen_random_uuid(), 'Oidc', 'P', 'https://identity.example.test', '{"{}"}', false, 1, now())
            RETURNING id),
        domain AS (
            INSERT INTO identity.auth_provider_domains (tenant_id, domain, provider_id, is_default)
            SELECT $1, 'example.test', id, false FROM provider),
        identity AS (
            INSERT INTO identity.external_identities (tenant_id, id, user_id, provider_id, authority_key, subject_id,
                created_at)
            SELECT $1, gen_random_uuid(), {Person}, id, 'https://identity.example.test', 'S', now() FROM provider),
        link AS (
            INSERT INTO identity.identity_link_requests (tenant_id, id, provider_id, authority_key, subject_id,
                created_at, expires_at)
            SELECT $1, gen_random_uuid(), id, 'https://identity.example.test', 'L', now(), now() FROM provider)
        INSERT INTO identity.sessions (tenant_id, id, user_id, key_hash, created_at, last_seen_at, expires_at)
        SELECT $1, gen_random_uuid(), {Person}, sha256(gen_random_uuid()::text::bytea), now(), now(), now()
        """,
        $"""
        WITH invitation AS (
            INSERT INTO identity.invitations (tenant_id, id, email, normalized_email, status, invited_by_membership_id,
                created_at, expires_at, version)
            VALUES ($1, gen_random_uuid(), 'i@example.test', 'I@EXAMPLE.TEST', 'Pending', {Member}, now(), now(), 1)
            RETURNING id),
        invited AS (
            INSERT INTO identity.invitation_grants (tenant_id, id, invitation_id, facility_id, role)
            SELECT $1, gen_random_uuid(), id, {Site}, 'Planner' FROM invitation),
        link AS (
            INSERT INTO identity.join_links (tenant_id, id, facility_id, role, code_hash, created_at, expires_at,
                max_uses, uses, version)
            VALUES ($1, gen_random_uuid(), {Site}, 'Requester', sha256(gen_random_uuid()::text::bytea), now(), now(),
                1, 1, 1) RETURNING id),
        code AS (
            INSERT INTO identity.phone_codes (tenant_id, id, subject_id, join_link_id, phone, tries, created_at,
                expires_at)
            SELECT $1, gen_random_uuid(), gen_random_uuid(), id, '+12025550123', 0, now(), now() FROM link),
        proof AS (
            INSERT INTO identity.join_proofs (tenant_id, id, join_link_id, email, normalized_email, code_hash,
                created_at, expires_at)
            SELECT $1, gen_random_uuid(), id, 'j@example.test', 'J@EXAMPLE.TEST',
                sha256(gen_random_uuid()::text::bytea), now(), now() FROM link)
        INSERT INTO identity.join_requests (tenant_id, id, join_link_id, user_id, facility_id, role, email,
            display_name, status, created_at, version)
        SELECT $1, gen_random_uuid(), id, {Person}, {Site}, 'Requester', 'j@example.test', 'J', 'Approved', now(), 1
        FROM link
        """,
        $"""
        WITH opened AS (
            INSERT INTO identity.onboarding_attempts (tenant_id, id, user_id, key, request_hash, created_at)
            VALUES ($1, gen_random_uuid(), {Person}, $1::text, sha256('seed'), now() - interval '1 year')),
        registration AS (
            INSERT INTO identity.registrations (id, email, normalized_email, locale, code_hash, mail_attempts,
                created_at, expires_at)
            VALUES (gen_random_uuid(), $1::text, $1::text, 'en', sha256(gen_random_uuid()::text::bytea), 0, now(),
                '2099-01-01'))
        INSERT INTO identity.onboarding_sessions (id, user_id, key_hash, created_at, expires_at)
        SELECT gen_random_uuid(), {Person}, sha256(gen_random_uuid()::text::bytea), now(), '2099-01-01'
        """,
        $"""
        WITH trial AS (
            INSERT INTO identity.trial_periods (tenant_id, id, started_at, ends_at, started_by)
            VALUES ($1, gen_random_uuid(), now(), '2099-01-01', {Person}))
        INSERT INTO identity.sample_sets (tenant_id, id, created_at, created_by)
        VALUES ($1, gen_random_uuid(), now(), {Person})
        """,
        $"""
        INSERT INTO identity.personal_data_requests (tenant_id, id, user_id, kind, organization_name, confirmation,
            status, created_at, version)
        VALUES ($1, gen_random_uuid(), {Person}, 'Deletion', 'Example', 'Password', 'Open', now(), 1)
        """,
        $"""
        WITH event AS (
            INSERT INTO platform.outbox (tenant_id, id, type, payload, deduplication_key, occurred_at, available_at,
                attempts, processed_at)
            VALUES ($1, gen_random_uuid(), 'isolation.seed', '{"{}"}', 'seed', now(), now(), 1, now()) RETURNING id),
        delivery AS (
            INSERT INTO platform.outbox_deliveries (tenant_id, message_id, consumer, delivered_at)
            SELECT $1, id, 'seed', now() FROM event),
        record AS (
            INSERT INTO platform.idempotency_records (tenant_id, user_id, operation, key, request_hash, location,
                created_at)
            VALUES ($1, {Person}, 'seed', 'seed', sha256('seed'), '/', now()))
        INSERT INTO platform.audit_events (tenant_id, id, action, subject_type, subject_id, details, occurred_at)
        VALUES ($1, gen_random_uuid(), 'isolation.seed', 'seed', $1, '{"{}"}', now())
        """,
        $"""
        WITH link AS (
            INSERT INTO org.guest_links (tenant_id, id, facility_id, definition_ids, code_hash, created_at, version)
            VALUES ($1, gen_random_uuid(), {Site}, '{"{}"}', sha256($1::text::bytea), now(), 1) RETURNING id)
        INSERT INTO org.guest_requests (tenant_id, id, guest_link_id, work_order_id, key_hash, content_hash, title,
            description, created_at)
        SELECT $1, gen_random_uuid(), link.id, work.id, sha256($1::text::bytea), sha256('C'), 'T', 'D', now()
        FROM link, org.work_orders AS work WHERE work.tenant_id = $1
        """,
        $"""
        WITH batch AS (
            INSERT INTO org.import_batches (tenant_id, id, facility_id, created_by_membership_id, kind, file_hash,
                mapping_hash, source_hash, status, row_count, valid_count, invalid_count, skipped_count, error_count,
                created_at, version)
            VALUES ($1, gen_random_uuid(), {Site}, {Member}, 'Locations', sha256('F'), sha256('M'), sha256('S'),
                'Ready', 1, 1, 0, 0, 0, now(), 1) RETURNING id)
        INSERT INTO org.import_rows (tenant_id, batch_id, position, status, data, issues)
        SELECT $1, id, 1, 'New', '[]', '[]' FROM batch
        """,
        $$"""
        WITH inspection AS (
            INSERT INTO org.inspections (tenant_id, id, facility_id, procedure_version_id, assignee_id, status, started_at,
                created_by, created_at, answers_version, version)
            SELECT $1, gen_random_uuid(), {{Site}}, id, {{Member}}, 'Open', now(), {{Person}}, now(), 1, 1
            FROM org.procedure_versions WHERE tenant_id = $1 RETURNING id),
        answer AS (
            INSERT INTO org.inspection_answers (tenant_id, inspection_id, field_id, version, content, answered_by,
                answered_at)
            SELECT $1, id, gen_random_uuid(), 1, '{}', {{Person}}, now() FROM inspection),
        photo AS (
            INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at,
                action_due_at)
            VALUES ($1, gen_random_uuid(), 'Inspection', 'F', 'application/pdf', 1, gen_random_uuid(), now(),
                '2099-01-01Z') RETURNING id)
        INSERT INTO org.inspection_evidence (tenant_id, id, inspection_id, field_id, file_id, created_by, created_at,
            version)
        SELECT $1, gen_random_uuid(), inspection.id, gen_random_uuid(), photo.id, {{Person}}, now(), 1
        FROM inspection, photo
        """,
        $$"""
        WITH work AS (SELECT id, work_type_id, facility_id FROM org.work_orders WHERE tenant_id = $1 LIMIT 1),
        rules AS (
            INSERT INTO org.field_rule_sets (tenant_id, work_type_id, draft, created_at, version)
            SELECT $1, work_type_id, '[]', now(), 1 FROM work),
        rule AS (
            INSERT INTO org.field_rule_versions (tenant_id, id, work_type_id, number, definition, published_at,
                published_by)
            SELECT $1, gen_random_uuid(), work_type_id, 1, '{"format": 1, "conditions": []}', now(),
                {{Person}} FROM work RETURNING id),
        center AS (
            INSERT INTO org.place_centers (tenant_id, id, facility_id, latitude, longitude, version)
            SELECT $1, gen_random_uuid(), facility_id, 48, 11, 1 FROM work),
        photo AS (
            INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at,
                action_due_at, work_order_id)
            SELECT $1, gen_random_uuid(), 'Work', 'F', 'image/jpeg', 1, gen_random_uuid(), now(), '2099-01-01Z', id
            FROM work RETURNING id),
        proof AS (
            INSERT INTO org.field_proofs (tenant_id, id, work_order_id, field_rule_version_id, condition_id, kind,
                recorded_by, recorded_at, file_id)
            SELECT $1, gen_random_uuid(), work.id, rule.id, gen_random_uuid(), 'Evidence', {{Person}}, now(), photo.id
            FROM work, rule, photo RETURNING id, work_order_id, condition_id),
        place AS (
            INSERT INTO org.place_checks (tenant_id, id, work_order_id, field_rule_version_id, condition_id, target_id,
                checked_by, checked_at, measured_at, accuracy_meters, distance_meters, radius_meters, outcome, keep_until)
            SELECT $1, gen_random_uuid(), work.id, rule.id, gen_random_uuid(), gen_random_uuid(), {{Person}}, now(), now(),
                10, 100, 300, 'Inside', '2099-01-01Z' FROM work, rule),
        release AS (
            INSERT INTO org.field_rule_releases (tenant_id, id, work_order_id, field_rule_version_id, condition_id,
                reason, granted_by, granted_at)
            SELECT $1, gen_random_uuid(), work.id, rule.id, gen_random_uuid(), 'R', {{Person}}, now() FROM work, rule)
        INSERT INTO org.threshold_follow_ups (tenant_id, id, work_order_id, condition_id, proof_id, created_at)
        SELECT $1, gen_random_uuid(), work_order_id, condition_id, id, now() FROM proof
        """,
        $$"""
        WITH place AS (
            SELECT id FROM org.locations WHERE tenant_id = $1 AND facility_id = {{Site}} ORDER BY id LIMIT 1),
        program AS (
            INSERT INTO org.inspection_programs (tenant_id, id, facility_id, name, unit, every, starts_on, local_minute,
                time_zone, months, skipped_days, window_minutes, is_active, last_on, next_at, created_by, created_at,
                version)
            VALUES ($1, gen_random_uuid(), {{Site}}, 'R', 'Day', 1, '2099-01-01', 0, 'UTC', '{}', '{}', 60, true,
                '2098-12-31', '2099-01-01Z', {{Person}}, now(), 1) RETURNING id),
        planned AS (
            INSERT INTO org.inspection_program_checkpoints (tenant_id, program_id, position, facility_id, location_id,
                procedure_id, assignee_id)
            SELECT $1, program.id, 1, {{Site}}, place.id, version.procedure_id, {{Member}}
            FROM program, place, org.procedure_versions version WHERE version.tenant_id = $1),
        round AS (
            INSERT INTO org.inspection_rounds (tenant_id, id, program_id, facility_id, period_on, starts_at, due_at,
                created_at)
            SELECT $1, gen_random_uuid(), id, {{Site}}, '2099-01-01', '2099-01-01Z', '2099-01-02Z', now() FROM program
            RETURNING id),
        stop AS (
            INSERT INTO org.inspection_round_checkpoints (tenant_id, id, round_id, position, facility_id, location_id,
                procedure_version_id, assignee_id)
            SELECT $1, gen_random_uuid(), round.id, 1, {{Site}}, place.id, version.id, {{Member}}
            FROM round, place, org.procedure_versions version WHERE version.tenant_id = $1 RETURNING id),
        cleaning AS (
            INSERT INTO org.cleaning_programs (tenant_id, program_id, facility_id, zone_id, shift, products, equipment)
            SELECT $1, program.id, {{Site}}, place.id, 'S', '{}', '{}' FROM program, place),
        cleaned AS (
            INSERT INTO org.cleaning_rounds (tenant_id, round_id, facility_id, zone_id, shift, products, equipment, notice_at)
            SELECT $1, round.id, {{Site}}, place.id, 'S', '{}', '{}', '2099-01-02Z' FROM round, place),
        confirmed AS (
            INSERT INTO org.cleaning_confirmations (tenant_id, checkpoint_id, facility_id, confirmed_by, confirmed_at)
            SELECT $1, id, {{Site}}, {{Person}}, now() FROM stop),
        checked AS (
            INSERT INTO org.cleaning_checks (tenant_id, round_id, facility_id, verdict, checked_by, checked_at)
            SELECT $1, id, {{Site}}, 'Accepted', {{Person}}, now() FROM round),
        route AS (
            INSERT INTO org.patrol_programs (tenant_id, program_id, facility_id, shift)
            SELECT $1, id, {{Site}}, 'S' FROM program),
        patrol AS (
            INSERT INTO org.patrol_rounds (tenant_id, round_id, facility_id, shift, notice_at)
            SELECT $1, id, {{Site}}, 'S', '2099-01-02Z' FROM round),
        visited AS (
            INSERT INTO org.patrol_visits (tenant_id, checkpoint_id, facility_id, visited_by, visited_at)
            SELECT $1, id, {{Site}}, {{Person}}, now() FROM stop),
        missed AS (
            INSERT INTO org.patrol_misses (tenant_id, checkpoint_id, facility_id, reason, raised_at)
            SELECT $1, id, {{Site}}, 'NotVisited', now() FROM stop)
        INSERT INTO org.cleaning_follow_ups (tenant_id, id, facility_id, program_id, location_id, work_order_id, reports,
            opened_at, reported_at)
        SELECT $1, gen_random_uuid(), {{Site}}, program.id, place.id,
            (SELECT id FROM org.work_orders WHERE tenant_id = $1 ORDER BY id LIMIT 1), 1, now(), now()
        FROM program, place
        """,
        $$"""
        WITH incident AS (
            INSERT INTO org.security_incidents (tenant_id, id, facility_id, severity, state, title, description,
                occurred_at, reported_by, reported_at, holder_id, next_notice_at, version)
            VALUES ($1, gen_random_uuid(), {{Site}}, 'High', 'Open', 'I', 'D', now(), {{Person}}, now(), {{Person}},
                '2099-01-01Z', 1) RETURNING id),
        entry AS (
            INSERT INTO org.security_incident_entries (tenant_id, id, incident_id, kind, text, created_by, created_at)
            SELECT $1, gen_random_uuid(), id, 'Response', 'T', {{Person}}, now() FROM incident),
        file AS (
            INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at,
                action_due_at)
            VALUES ($1, gen_random_uuid(), 'Incident', 'F', 'application/pdf', 1, gen_random_uuid(), now(),
                '2099-01-01Z') RETURNING id),
        evidence AS (
            INSERT INTO org.security_incident_files (tenant_id, id, incident_id, file_id, created_by, created_at)
            SELECT $1, gen_random_uuid(), incident.id, file.id, {{Person}}, now() FROM incident, file),
        notice AS (
            INSERT INTO org.security_incident_notices (tenant_id, incident_id, level, recipients, sent_at)
            SELECT $1, id, 1, 1, now() FROM incident),
        handover AS (
            INSERT INTO org.security_handovers (tenant_id, id, facility_id, shift, from_user_id, to_user_id, note,
                created_at)
            VALUES ($1, gen_random_uuid(), {{Site}}, 'S', {{Person}}, gen_random_uuid(), 'N', now()) RETURNING id),
        visitor AS (
            INSERT INTO org.security_visitors (tenant_id, id, facility_id, name, host_user_id, arrived_at, recorded_by,
                clear_at)
            VALUES ($1, gen_random_uuid(), {{Site}}, 'V', {{Person}}, now(), {{Person}}, '2099-01-01Z'))
        INSERT INTO org.security_handover_incidents (tenant_id, handover_id, incident_id, facility_id)
        SELECT $1, handover.id, incident.id, {{Site}} FROM handover, incident
        """,
        $$"""
        WITH finding AS (
            INSERT INTO org.findings (tenant_id, id, facility_id, is_critical_question, title, severity, state,
                responsible_id, due_at, due_set_at, notices_sent, next_notice_at, created_by, created_at, version)
            VALUES ($1, gen_random_uuid(), {{Site}}, false, 'F', 'Medium', 'Open', {{Member}}, '2099-01-01Z', now(), 0,
                '2099-01-01Z', {{Person}}, now(), 1) RETURNING id),
        correction AS (
            INSERT INTO org.finding_corrections (tenant_id, id, finding_id, root_cause, correction, corrected_by,
                corrected_at)
            SELECT $1, gen_random_uuid(), id, 'R', 'C', {{Person}}, now() FROM finding RETURNING id, finding_id),
        verification AS (
            INSERT INTO org.finding_verifications (tenant_id, id, finding_id, correction_id, outcome, reason, decided_by,
                decided_at)
            SELECT $1, gen_random_uuid(), finding_id, id, 'Failed', 'R', {{Person}}, now() FROM correction)
        INSERT INTO org.finding_rules (tenant_id, automatic_work, changed_by, changed_at, version)
        VALUES ($1, 'Never', {{Person}}, now(), 1)
        """,

        $$"""
        INSERT INTO org.compliance_documents (tenant_id, id, inspection_id, number, snapshot, form_ids, finding_ids,
            approved_by, approved_at, requested_at)
        SELECT $1, gen_random_uuid(), id, 1, '{}', '{}', '{}', {{Person}}, now(), now() FROM org.inspections WHERE tenant_id = $1
        """,

        $$"""
        WITH plan AS (
            INSERT INTO org.control_plans (tenant_id, id, asset_id, title, type, inspector_id, unit, every, next_due_on,
                reminder_days, is_active, next_notice_at, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), (SELECT id FROM org.assets WHERE tenant_id = $1 LIMIT 1), 'C', 'Other',
                {{Member}}, 'Month', 1, '2099-02-01', 1, true, '2099-01-31Z', {{Person}}, now(), 1 RETURNING id)
        INSERT INTO org.control_records (tenant_id, id, plan_id, due_on, performed_on, outcome, outside_body, recorded_by,
            recorded_at)
        SELECT $1, gen_random_uuid(), id, '2025-01-01', '2025-01-01', 'Passed', 'O', {{Person}}, now() FROM plan
        """,

        $$"""
        INSERT INTO org.calibrations (tenant_id, id, asset_id, name, reference_value, tolerance, measured_value, unit,
            is_within_tolerance, measured_at, created_by, created_at)
        SELECT $1, gen_random_uuid(), id, 'C', 10, 1, 10, 'bar', true, now(), {{Person}}, now()
        FROM org.assets WHERE tenant_id = $1 LIMIT 1
        """,

        $$"""
        WITH certificate AS (
            INSERT INTO org.certificates (tenant_id, id, asset_id, name, next_notice_at, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), (SELECT id FROM org.assets WHERE tenant_id = $1 LIMIT 1), 'C', now(), {{Person}},
                now(), 1 RETURNING id)
        INSERT INTO org.certificate_versions (tenant_id, id, certificate_id, number, document_number, issuer, valid_from,
            valid_until, created_by, created_at)
        SELECT $1, gen_random_uuid(), id, 1, 'D', 'I', '2098-01-01', '2099-01-01', {{Person}}, now() FROM certificate
        """,

        $$"""
        INSERT INTO org.last_controls (tenant_id, id, facility_id, work_order_id, procedure_version_id, finished_at, created_at,
            version)
        SELECT $1, gen_random_uuid(), {{Site}}, work.id, version.id, now(), now(), 1
        FROM org.work_orders work, org.procedure_versions version
        WHERE work.tenant_id = $1 AND work.facility_id = {{Site}} AND version.tenant_id = $1 LIMIT 1
        """,

        $"""
        WITH link AS (
            INSERT INTO org.result_links (tenant_id, id, facility_id, inspection_id, recipient_name, recipient_email, code_hash,
                created_by, created_at, expires_at, version)
            SELECT $1, gen_random_uuid(), facility_id, id, 'R', 'r@example.test', sha256($1::text::bytea), {Person}, now(),
                now() + interval '7 days', 1
            FROM org.inspections WHERE tenant_id = $1 RETURNING id)
        INSERT INTO org.result_link_openings (tenant_id, id, link_id, kind, opened_at)
        SELECT $1, gen_random_uuid(), id, 'View', now() FROM link
        """,
        $"""
        INSERT INTO org.hold_rules (tenant_id, procedure_id, trigger, batch_field_id, isolation_title, changed_by, changed_at,
            version)
        SELECT $1, id, 'CriticalOnly', gen_random_uuid(), 'I', {Person}, now(), 1
        FROM org.procedures WHERE tenant_id = $1 LIMIT 1
        """,
        $"""
        WITH hold AS (
            INSERT INTO org.quality_holds (tenant_id, id, facility_id, inspection_id, batch, opened_at)
            SELECT $1, gen_random_uuid(), facility_id, id, 'B', now() FROM org.inspections WHERE tenant_id = $1
            RETURNING id),
        isolation AS (
            INSERT INTO org.quality_hold_isolations (tenant_id, hold_id, place, confirmed_by, confirmed_at)
            SELECT $1, id, 'P', {Person}, now() FROM hold)
        INSERT INTO org.quality_hold_decisions (tenant_id, hold_id, outcome, reason, decided_by, decided_at)
        SELECT $1, id, 'Rejected', 'R', {Person}, now() FROM hold
        """,

        $"""
        WITH shift AS (
            INSERT INTO org.shifts (tenant_id, id, facility_id, name, start_minute, end_minute, weekdays, is_active,
                created_at, version)
            VALUES ($1, gen_random_uuid(), {Site}, 'S', 480, 960, ARRAY[1], true, now(), 1) RETURNING id),
        shift_member AS (
            INSERT INTO org.shift_members (tenant_id, shift_id, membership_id) SELECT $1, id, {Member} FROM shift),
        absence AS (
            INSERT INTO org.absences (tenant_id, id, membership_id, starts_at, ends_at, created_at)
            VALUES ($1, gen_random_uuid(), {Member}, '2099-02-01Z', '2099-02-02Z', now())),
        skill AS (
            INSERT INTO org.skills (tenant_id, id, name, work_type_ids, needs_qualification, is_active, created_at,
                version)
            VALUES ($1, gen_random_uuid(), 'K', ARRAY[]::uuid[], true, true, now(), 1) RETURNING id),
        qualification AS (
            INSERT INTO org.qualifications (tenant_id, id, membership_id, skill_id, valid_from, created_by, created_at)
            SELECT $1, gen_random_uuid(), {Member}, id, '2026-01-01', gen_random_uuid(), now() FROM skill),
        leave_request AS (
            INSERT INTO org.leave_requests (tenant_id, id, membership_id, first_day, last_day, status, created_at, version)
            VALUES ($1, gen_random_uuid(), {Member}, '2099-02-01', '2099-02-02', 'Waiting', now(), 1)
            RETURNING id),
        leave_notification AS (
            INSERT INTO org.notifications (tenant_id, id, user_id, leave_request_id, kind, event_key, created_at)
            SELECT $1, gen_random_uuid(), {Person}, id, 'LeaveRequested', 'L', now() FROM leave_request),
        zone AS (
            INSERT INTO org.service_zones (tenant_id, id, name, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), 'Z', true, now(), 1) RETURNING id),
        zone_place AS (
            INSERT INTO org.service_zone_places (tenant_id, id, service_zone_id, facility_id)
            SELECT $1, gen_random_uuid(), id, {Site} FROM zone),
        zone_member AS (
            INSERT INTO org.service_zone_members (tenant_id, service_zone_id, membership_id)
            SELECT $1, id, {Member} FROM zone),
        profile AS (
            INSERT INTO org.workforce_profiles (tenant_id, membership_id, skill_ids, work_type_ids, version)
            SELECT $1, {Member}, ARRAY[id], ARRAY[]::uuid[], 1 FROM skill),
        work AS (SELECT id FROM org.work_orders WHERE tenant_id = $1 LIMIT 1),
        booking AS (
            INSERT INTO org.bookings (tenant_id, id, work_order_id, membership_id, starts_at, ends_at, shift_id,
                shift_on, is_automatic, released_at, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), work.id, {Member}, '2099-01-05 08:00Z', '2099-01-05 09:00Z', shift.id,
                '2099-01-05', false, taken.at, gen_random_uuid(), now(), 1
            FROM work, shift, (VALUES (now()), (NULL)) AS taken (at) RETURNING id, released_at),
        handover AS (
            INSERT INTO org.shift_handovers (tenant_id, id, work_order_id, from_booking_id, to_booking_id,
                from_membership_id, to_membership_id, reason, created_by, created_at)
            SELECT $1, gen_random_uuid(), work.id, former.id, present.id, {Member}, {Member}, 'R', gen_random_uuid(),
                now()
            FROM work, booking former, booking present
            WHERE former.released_at IS NOT NULL AND present.released_at IS NULL),
        support_request AS (
            INSERT INTO org.work_support_requests (tenant_id, id, work_order_id, kind, membership_id, attempted, need,
                state, created_at)
            SELECT $1, gen_random_uuid(), work.id, 'Support', {Member}, 'A', 'N', 'Waiting', now() FROM work),
        policy AS (
            INSERT INTO org.assignment_policies (tenant_id, facility_id, mode, next_run_at, version)
            VALUES ($1, {Site}, 'Automatic', '2099-01-01Z', 1)),
        service_call AS (
            INSERT INTO org.service_calls (tenant_id, id, work_order_id, channel, caller_name, caller_phone,
                created_by, created_at)
            SELECT $1, gen_random_uuid(), id, 'Phone', 'C', '+12025550145', gen_random_uuid(), now() FROM work),
        visit AS (
            INSERT INTO org.visits (tenant_id, id, booking_id, arrived_at, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), id, now(), gen_random_uuid(), now(), 1
            FROM booking WHERE released_at IS NULL RETURNING id),
        visit_position AS (
            INSERT INTO org.visit_positions (tenant_id, visit_id, step, latitude, longitude, measured_at)
            SELECT $1, id, 'Arrive', 52.5, 13.4, now() FROM visit)
        INSERT INTO org.assignment_checks (tenant_id, work_order_id, code, checked_at)
        SELECT $1, id, 'schedule.no_time', now() FROM work
        """,
        $$"""
        WITH permit_type AS (
            INSERT INTO org.work_permit_types (tenant_id, id, name, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), 'P', true, now(), 1) RETURNING id),
        version AS (
            INSERT INTO org.work_permit_type_versions (tenant_id, id, permit_type_id, number, terms, published_by,
                published_at)
            SELECT $1, gen_random_uuid(), id, 1, '{}', {{Person}}, now() FROM permit_type RETURNING id),
        work AS (
            SELECT id, work_type_id FROM org.work_orders WHERE tenant_id = $1 AND status = 'Postponed'
            ORDER BY sequence LIMIT 1),
        requirement AS (
            INSERT INTO org.work_permit_requirements (tenant_id, id, permit_type_id, work_order_id, created_by,
                created_at)
            SELECT $1, gen_random_uuid(), permit_type.id, work.id, {{Person}}, now() FROM permit_type, work),
        permit AS (
            INSERT INTO org.work_permits (tenant_id, id, work_order_id, permit_type_id, type_version_id, state,
                scope_work_type_id, valid_from, valid_until, applicant_id, created_at, decided_by, started_at, version)
            SELECT $1, gen_random_uuid(), work.id, permit_type.id, version.id, 'Active',
                work.work_type_id, now(), '2099-01-01Z', gen_random_uuid(), now(), {{Person}}, now(), 1
            FROM work, permit_type, version RETURNING id)
        INSERT INTO org.work_permit_crew (tenant_id, permit_id, membership_id) SELECT $1, id, {{Member}} FROM permit
        """,
        $$"""
        WITH part AS (
            INSERT INTO org.parts (tenant_id, id, sku, normalized_sku, name, unit, properties, is_active, created_at,
                version)
            VALUES ($1, gen_random_uuid(), 'part', 'PART', 'P', 'Piece', '[]', true, now(), 1) RETURNING id),
        other AS (
            INSERT INTO org.parts (tenant_id, id, sku, normalized_sku, name, unit, properties, is_active, created_at,
                version)
            VALUES ($1, gen_random_uuid(), 'other', 'OTHER', 'O', 'Piece', '[]', true, now(), 1) RETURNING id),
        equivalent AS (
            INSERT INTO org.part_equivalents (tenant_id, part_id, equivalent_id, reason, created_by, created_at)
            SELECT $1, part.id, other.id, 'R', {{Person}}, now() FROM part, other),
        used AS (
            INSERT INTO org.part_assets (tenant_id, part_id, asset_id, created_at)
            SELECT $1, part.id, (SELECT id FROM org.assets WHERE tenant_id = $1 LIMIT 1), now() FROM part),
        warehouse AS (
            INSERT INTO org.warehouses (tenant_id, id, facility_id, code, name, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), {{Site}}, 'W', 'W', true, now(), 1) RETURNING id),
        bin AS (
            INSERT INTO org.bins (tenant_id, id, facility_id, warehouse_id, code, is_active, created_at, version)
            SELECT $1, gen_random_uuid(), {{Site}}, id, 'B', true, now(), 1 FROM warehouse RETURNING id),
        balance AS (
            INSERT INTO org.stock_balances (tenant_id, id, part_id, bin_id, warehouse_id, facility_id, on_hand, reserved,
                check_due_at)
            SELECT $1, gen_random_uuid(), part.id, bin.id, warehouse.id, {{Site}}, 2, 1, '2099-01-01Z'
            FROM part, bin, warehouse RETURNING part_id, bin_id, warehouse_id),
        movement AS (
            INSERT INTO org.stock_movements (tenant_id, id, part_id, bin_id, warehouse_id, facility_id, kind, quantity,
                on_hand_after, moved_by, moved_at)
            SELECT $1, gen_random_uuid(), part_id, bin_id, warehouse_id, {{Site}}, 'Receipt', 2, 2, {{Person}}, now()
            FROM balance),
        work AS (
            SELECT id FROM org.work_orders WHERE tenant_id = $1 AND facility_id = {{Site}} ORDER BY id LIMIT 1),
        need AS (
            INSERT INTO org.part_needs (tenant_id, work_order_id, part_id, quantity, changed_by, changed_at, version)
            SELECT $1, work.id, part.id, 1, {{Person}}, now(), 1 FROM work, part),
        reservation AS (
            INSERT INTO org.stock_reservations (tenant_id, id, work_order_id, part_id, bin_id, warehouse_id, facility_id,
                quantity, remaining, created_by, created_at)
            SELECT $1, gen_random_uuid(), work.id, part_id, bin_id, warehouse_id, {{Site}}, 1, 1, {{Person}}, now()
            FROM work, balance)
        INSERT INTO org.stock_proposals (tenant_id, id, part_id, warehouse_id, facility_id, state, quantity, on_hand,
            reserved, open_orders, target, created_at, version)
        SELECT $1, gen_random_uuid(), part_id, warehouse_id, {{Site}}, 'Open', 1, 2, 1, 0, 2, now(), 1 FROM balance
        """,
        // The job is over, so that another one can stand at the same work.
        $"""
        WITH vendor AS (
            INSERT INTO org.vendors (tenant_id, id, kind, name, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), 'Service', 'V', true, now(), 1) RETURNING id),
        site AS (
            INSERT INTO org.vendor_sites (tenant_id, vendor_id, facility_id) SELECT $1, id, {Site} FROM vendor),
        category AS (
            INSERT INTO org.vendor_categories (tenant_id, vendor_id, category_id)
            SELECT $1, id, (SELECT id FROM org.request_categories WHERE tenant_id = $1 LIMIT 1) FROM vendor),
        part AS (
            INSERT INTO org.vendor_parts (tenant_id, vendor_id, part_id)
            SELECT $1, id, (SELECT id FROM org.parts WHERE tenant_id = $1 LIMIT 1) FROM vendor),
        asset AS (
            INSERT INTO org.vendor_assets (tenant_id, vendor_id, asset_id)
            SELECT $1, id, (SELECT id FROM org.assets WHERE tenant_id = $1 LIMIT 1) FROM vendor),
        document AS (
            INSERT INTO org.vendor_documents (tenant_id, id, vendor_id, kind, name, valid_until, notice_days,
                next_notice_at, created_at, version)
            SELECT $1, gen_random_uuid(), id, 'Insurance', 'D', '2099-02-01', 31, '2099-01-01Z', now(), 1 FROM vendor),
        contract AS (
            INSERT INTO org.vendor_contracts (tenant_id, id, vendor_id, name, starts_on, ends_on, notice_days,
                next_notice_at, created_at, version)
            SELECT $1, gen_random_uuid(), id, 'C', '2025-01-01', '2099-02-01', 31, '2099-01-01Z', now(), 1 FROM vendor
            RETURNING id, vendor_id),
        job AS (
            INSERT INTO org.vendor_jobs (tenant_id, id, facility_id, work_order_id, vendor_id, contract_id, status,
                instructions, dispatched_at, submitted_at, closed_at, version)
            SELECT $1, gen_random_uuid(), {Site}, (SELECT id FROM org.work_orders WHERE tenant_id = $1
                AND facility_id = {Site} ORDER BY id LIMIT 1), vendor_id, id, 'Completed', 'I', now(), now(), now(), 1
            FROM contract RETURNING id, vendor_id),
        reply AS (
            INSERT INTO org.vendor_updates (tenant_id, id, vendor_id, job_id, kind, source, text, recorded_by, recorded_at)
            SELECT $1, gen_random_uuid(), vendor_id, id, 'Progress', 'Portal', 'T', gen_random_uuid(), now() FROM job),
        shared AS (
            INSERT INTO org.vendor_files (tenant_id, vendor_id, job_id, file_id, source, added_at)
            SELECT $1, vendor_id, id, (SELECT id FROM org.files WHERE tenant_id = $1 LIMIT 1), 'Organization', now()
            FROM job),
        rating AS (
            INSERT INTO org.vendor_ratings (tenant_id, id, vendor_id, job_id, score, rated_by, rated_at)
            SELECT $1, gen_random_uuid(), vendor_id, id, 4, gen_random_uuid(), now() FROM job),
        access AS (
            INSERT INTO org.vendor_accesses (tenant_id, id, vendor_id, invitation_id, valid_until, created_at, version)
            SELECT $1, gen_random_uuid(), id, (SELECT id FROM identity.invitations WHERE tenant_id = $1 LIMIT 1),
                '2099-01-01Z', now(), 1 FROM vendor RETURNING id, vendor_id)
        INSERT INTO org.vendor_access_jobs (tenant_id, vendor_id, access_id, job_id)
        SELECT $1, job.vendor_id, access.id, job.id FROM access, job
        """,
        // An order that was sent and received, with what led to it.
        $"""
        WITH vendor AS (SELECT id FROM org.vendors WHERE tenant_id = $1 LIMIT 1),
        moved AS (SELECT id, part_id, warehouse_id FROM org.stock_movements WHERE tenant_id = $1 AND facility_id = {Site}
            ORDER BY id LIMIT 1),
        queue AS (
            INSERT INTO org.purchase_queues (tenant_id, id, facility_id, kind, name, is_active, version)
            VALUES ($1, gen_random_uuid(), {Site}, 'Maintenance', 'Q', true, 1) RETURNING id),
        category AS (
            INSERT INTO org.purchase_queue_categories (tenant_id, facility_id, category_id, queue_id)
            SELECT $1, {Site}, (SELECT id FROM org.request_categories WHERE tenant_id = $1 LIMIT 1), id FROM queue),
        member AS (
            INSERT INTO org.purchase_queue_members (tenant_id, queue_id, membership_id)
            SELECT $1, id, (SELECT id FROM identity.memberships WHERE tenant_id = $1 LIMIT 1) FROM queue),
        catalog AS (
            INSERT INTO org.supplier_catalog_versions (tenant_id, id, vendor_id, number, created_by, created_at)
            SELECT $1, gen_random_uuid(), id, 1, gen_random_uuid(), now() FROM vendor RETURNING id, vendor_id),
        offer AS (
            INSERT INTO org.supplier_offers (tenant_id, id, vendor_id, catalog_version_id, currency, valid_from, valid_until,
                created_by, created_at, version)
            SELECT $1, gen_random_uuid(), vendor_id, id, 'EUR', '2025-01-01', '2099-01-01', gen_random_uuid(), now(), 1
            FROM catalog RETURNING id, vendor_id),
        quote AS (
            INSERT INTO org.quote_lines (tenant_id, id, vendor_id, offer_id, part_id, vendor_code, pack_size, pack_price,
                discount_percent, tax_percent, carriage)
            SELECT $1, gen_random_uuid(), offer.vendor_id, offer.id, moved.part_id, 'C', 1, 10, 0, 20, 0 FROM offer, moved
            RETURNING id),
        counter AS (INSERT INTO org.purchase_order_counters (tenant_id, year, last) VALUES ($1, 2025, 1)),
        purchase AS (
            INSERT INTO org.purchase_orders (tenant_id, id, facility_id, warehouse_id, queue_id, vendor_id, year, sequence,
                state, current_version, sent_version, sent_at, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), {Site}, moved.warehouse_id, queue.id, vendor.id, 2025, 1, 'Received', 1, 1, now(),
                gen_random_uuid(), now(), 1
            FROM moved, queue, vendor RETURNING id, vendor_id),
        agreed AS (
            INSERT INTO org.purchase_order_versions (tenant_id, order_id, number, currency, delivery_address,
                invoice_address, net_total, tax_total, gross_total, created_by, created_at, submitted_by, submitted_at,
                decision, decided_by, decided_at)
            SELECT $1, id, 1, 'EUR', 'D', 'I', 20, 4, 24, gen_random_uuid(), now(), gen_random_uuid(), now(), 'Approved',
                gen_random_uuid(), now()
            FROM purchase),
        request AS (
            INSERT INTO org.purchase_requests (tenant_id, id, facility_id, queue_id, part_id, quantity, warehouse_id, state,
                order_id, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), {Site}, queue.id, moved.part_id, 2, moved.warehouse_id, 'Ordered', purchase.id,
                gen_random_uuid(), now(), 1
            FROM queue, moved, purchase RETURNING id),
        line AS (
            INSERT INTO org.purchase_order_lines (tenant_id, id, order_id, version_number, position, part_id, sku, part_name,
                unit, request_id, quote_line_id, quantity, pack_size, pack_price, discount_percent, tax_percent, carriage,
                net, tax, gross)
            SELECT $1, gen_random_uuid(), purchase.id, 1, 1, moved.part_id, 'S', 'P', 'Piece', request.id, quote.id, 2, 1, 10,
                0, 20, 0, 20, 4, 24
            FROM purchase, moved, request, quote RETURNING id, order_id, part_id),
        reply AS (
            INSERT INTO org.purchase_order_updates (tenant_id, id, vendor_id, order_id, version_number, kind, source,
                recorded_by, recorded_at)
            SELECT $1, gen_random_uuid(), vendor_id, id, 1, 'Accepted', 'Portal', gen_random_uuid(), now() FROM purchase),
        receipt AS (
            INSERT INTO org.purchase_receipts (tenant_id, id, facility_id, order_id, version_number, kind, recorded_by,
                recorded_at)
            SELECT $1, gen_random_uuid(), {Site}, id, 1, 'Receipt', gen_random_uuid(), now() FROM purchase RETURNING id)
        INSERT INTO org.purchase_receipt_lines (tenant_id, id, facility_id, receipt_id, order_id, version_number,
            order_line_id, part_id, movement_id, quantity)
        SELECT $1, gen_random_uuid(), {Site}, receipt.id, line.order_id, 1, line.id, line.part_id, moved.id, 2
        FROM receipt, line, moved
        """,
        $"""
        WITH area AS (SELECT id FROM org.departments WHERE tenant_id = $1 ORDER BY id LIMIT 1),
        asset AS (SELECT id FROM org.assets WHERE tenant_id = $1 AND facility_id = {Site} ORDER BY id LIMIT 1),
        rate AS (
            INSERT INTO org.cost_rates (tenant_id, id, facility_id, hourly_rate, currency, starts_on, created_by, created_at)
            VALUES ($1, gen_random_uuid(), {Site}, 1, 'EUR', '2025-01-01', gen_random_uuid(), now())),
        cost AS (
            INSERT INTO org.cost_entries (tenant_id, id, facility_id, asset_id, department_id, kind, cost_on, amount, currency,
                description, entered_by, created_at)
            SELECT $1, gen_random_uuid(), {Site}, asset.id, area.id, 'Other', '2025-01-01', 1, 'EUR', 'D', gen_random_uuid(),
                now()
            FROM asset, area),
        budget AS (
            INSERT INTO org.budgets (tenant_id, id, facility_id, department_id, starts_on, ends_on, currency, created_by,
                created_at, version)
            SELECT $1, gen_random_uuid(), {Site}, id, '2025-01-01', '2025-12-31', 'EUR', gen_random_uuid(), now(), 1
            FROM area RETURNING id),
        plan AS (
            INSERT INTO org.budget_versions (tenant_id, budget_id, number, amount, created_by, created_at)
            SELECT $1, id, 1, 1, gen_random_uuid(), now() FROM budget)
        INSERT INTO org.asset_events (tenant_id, id, asset_id, facility_id, kind, occurred_on, recorded_by, recorded_at)
        SELECT $1, gen_random_uuid(), id, {Site}, 'Purchase', '2025-01-01', gen_random_uuid(), now() FROM asset
        """,
        $"""
        WITH conversation AS (
            INSERT INTO org.conversations (tenant_id, id, kind, department_id, last_sequence, last_message_at, created_at)
            SELECT $1, gen_random_uuid(), 'Department', id, 1, now(), now() FROM org.departments WHERE tenant_id = $1
            LIMIT 1 RETURNING id),
        message AS (
            INSERT INTO org.messages (tenant_id, id, conversation_id, sequence, author_id, text, mentioned_ids, created_at)
            SELECT $1, gen_random_uuid(), id, 1, {Person}, 'M', '{"{}"}', now() FROM conversation),
        receipt AS (
            INSERT INTO org.conversation_receipts (tenant_id, conversation_id, user_id, read_sequence, is_muted)
            SELECT $1, id, {Person}, 1, false FROM conversation)
        INSERT INTO org.presences (tenant_id, user_id, last_seen_at) VALUES ($1, {Person}, now())
        """,
        $$"""
        WITH role_profile AS (
            INSERT INTO identity.role_profiles (tenant_id, id, name, permissions, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), 'R', ARRAY['ViewAssets'], true, now(), 1) RETURNING id),
        role_profile_grant AS (
            INSERT INTO identity.role_profile_grants (tenant_id, id, membership_id, profile_id, facility_id, created_at)
            SELECT $1, gen_random_uuid(), {{Member}}, id, {{Site}}, now() FROM role_profile),
        status_name AS (
            INSERT INTO org.status_names (tenant_id, status, language, name) VALUES ($1, 'Open', 'en', 'New')),
        rule AS (
            INSERT INTO org.automation_rules (tenant_id, id, name, definition, published_number, is_active, created_at,
                version)
            VALUES ($1, gen_random_uuid(), 'R', '{}', 1, false, now(), 1) RETURNING id),
        rule_version AS (
            INSERT INTO org.automation_versions (tenant_id, id, rule_id, number, name, trigger, definition,
                published_by, published_at)
            SELECT $1, gen_random_uuid(), id, 1, 'R', 'WorkCreated', '{}', gen_random_uuid(), now() FROM rule
            RETURNING id)
        INSERT INTO org.rule_runs (tenant_id, id, version_id, event_id, work_order_id, outcome, code, created_at)
        SELECT $1, gen_random_uuid(), rule_version.id, gen_random_uuid(), work.id, 'Refused',
            'automation.not_in_force', now()
        FROM rule_version, (SELECT id FROM org.work_orders WHERE tenant_id = $1 LIMIT 1) AS work
        """,
        """
        WITH settings AS (
            INSERT INTO org.translation_settings (tenant_id, is_on, source_language, target_languages, provider, address,
                protected_key, needs_review, sends_sensitive, version)
            VALUES ($1, false, 'tr', '{en}', 'LibreTranslate', 'https://translate.example.test', '\x00', false, false, 1)),
        glossary AS (
            INSERT INTO org.translation_glossaries (tenant_id, number, terms, published_by, published_at)
            VALUES ($1, 1, '[]', gen_random_uuid(), now()))
        INSERT INTO org.translations (tenant_id, id, kind, source_id, part_id, source_hash, language, glossary_number, state,
            texts, reviewed_by, reviewed_at, created_at, version)
        SELECT $1, gen_random_uuid(), 'Work', id, id, sha256('text'), 'en', 1, 'Reviewed', '{}', gen_random_uuid(), now(),
            now(), 1
        FROM org.work_orders WHERE tenant_id = $1
        """,
        $$"""
        WITH obligation AS (
            INSERT INTO org.environment_obligations (tenant_id, id, facility_id, medium, name, source, responsible_id,
                procedure_id, field_id, unit, period_unit, period_every, starts_on, grace_days, created_by, created_at,
                next_look_at, version)
            SELECT $1, gen_random_uuid(), site.id, 'Water', 'E', 'E', {{Member}}, form.id, gen_random_uuid(), 'm3', 'Month',
                1, '2099-01-01', 0, {{Person}}, now(), '2099-01-01Z', 1
            FROM (SELECT id FROM org.facilities WHERE tenant_id = $1 LIMIT 1) site,
                (SELECT id FROM org.procedures WHERE tenant_id = $1 LIMIT 1) form
            RETURNING id, facility_id),
        threshold AS (
            INSERT INTO org.environment_thresholds (tenant_id, id, facility_id, obligation_id, number, most, basis, state,
                written_by, written_at, decided_by, decided_at)
            SELECT $1, gen_random_uuid(), facility_id, id, 1, 1, 'E', 'Approved', {{Person}}, now(), gen_random_uuid(), now()
            FROM obligation RETURNING id, facility_id, obligation_id),
        period AS (
            INSERT INTO org.environment_periods (tenant_id, id, facility_id, obligation_id, first_day, last_day, due_at, value,
                threshold_id, outcome, recorded_at, recorded_by)
            SELECT $1, gen_random_uuid(), facility_id, obligation_id, '2099-01-01', '2099-01-31', '2099-02-01Z', 2, id,
                'Outside', now(), {{Person}}
            FROM threshold RETURNING id, facility_id, obligation_id),
        breach AS (
            INSERT INTO org.environment_breaches (tenant_id, id, facility_id, obligation_id, period_id, kind, finding_id,
                created_at)
            SELECT $1, gen_random_uuid(), period.facility_id, period.obligation_id, period.id, 'Threshold', finding.id, now()
            FROM period, (SELECT id FROM org.findings WHERE tenant_id = $1) finding)
        INSERT INTO org.environment_documents (tenant_id, id, facility_id, obligation_id, name, created_by, created_at)
        SELECT $1, gen_random_uuid(), facility_id, id, 'E', {{Person}}, now() FROM obligation
        """,

        // Over, and kept for long, so that no sweep of another test changes it.
        $"""
        WITH policy AS (
            INSERT INTO org.sharing_policies (tenant_id, number, purpose, audience, sampling_seconds, retention_hours,
                decided_at)
            VALUES ($1, 1, 'P', 'Site', 60, 24, now()) RETURNING number),
        shift AS (
            INSERT INTO org.shifts (tenant_id, id, facility_id, name, start_minute, end_minute, weekdays, is_active,
                created_at, version)
            VALUES ($1, gen_random_uuid(), {Site}, 'L', 480, 960, ARRAY[1], true, now(), 1) RETURNING id, facility_id),
        shared AS (
            INSERT INTO org.sharing_sessions (tenant_id, id, membership_id, facility_id, shift_id, shift_on, ends_at,
                sign_in_id, policy_number, consented_at, started_at, active_since, ended_at, end_reason, keep_until)
            SELECT $1, gen_random_uuid(), {Member}, shift.facility_id, shift.id, '2099-01-01', '2099-01-01 16:00Z',
                gen_random_uuid(), policy.number, '2099-01-01 08:00Z', '2099-01-01 08:00Z', '2099-01-01 08:00Z',
                '2099-01-01 09:00Z', 'Stopped', '2199-01-01Z'
            FROM policy, shift RETURNING id),
        look AS (
            INSERT INTO org.sharing_looks (tenant_id, session_id, viewer_id, slot_start, first_at, last_at, count)
            SELECT $1, id, {Member}, '2099-01-01 08:30Z', '2099-01-01 08:30Z', '2099-01-01 08:30Z', 1 FROM shared)
        INSERT INTO org.sharing_points (tenant_id, session_id, measured_at, latitude, longitude, accuracy_meters,
            received_at, keep_until)
        SELECT $1, id, '2099-01-01 08:30Z', 52.5, 13.4, 10, '2099-01-01 08:30Z', '2199-01-01Z' FROM shared
        """,

        $$"""
        WITH need AS (
            INSERT INTO org.work_order_template_parts (tenant_id, template_id, part_id, quantity, spare_quantity, needs_serial)
            SELECT $1, template.id, part.id, 1, 0, false FROM org.work_order_templates template, org.parts part
            WHERE template.tenant_id = $1 AND template.name = 'T' AND part.tenant_id = $1 AND part.normalized_sku = 'OTHER'),
        material AS (
            INSERT INTO org.work_materials (tenant_id, work_order_id, expected_cost, currency, procedure_version_id,
                document_id, vendor_id, requires_parts)
            SELECT $1, work.id, 1, 'EUR', document.version_id, document.file_id, vendor.id, false
            FROM (SELECT id FROM org.work_orders WHERE tenant_id = $1 AND facility_id = {{Site}} ORDER BY id LIMIT 1) work,
                (SELECT version_id, file_id FROM org.procedure_version_files WHERE tenant_id = $1 LIMIT 1) document,
                (SELECT id FROM org.vendors WHERE tenant_id = $1 LIMIT 1) vendor),
        review AS (
            INSERT INTO org.inspection_reviews (tenant_id, inspection_id, field_id, reviewed_by, document_id, reviewed_at)
            SELECT $1, id, gen_random_uuid(), {{Person}}, gen_random_uuid(), now()
            FROM (SELECT id FROM org.inspections WHERE tenant_id = $1 LIMIT 1) inspection)
        INSERT INTO org.serial_uses (tenant_id, id, facility_id, part_id, serial, issue_id)
        SELECT $1, gen_random_uuid(), facility_id, part_id, 'S', id
        FROM org.stock_movements WHERE tenant_id = $1 LIMIT 1
        """,

        $"""
        WITH budget AS (
            INSERT INTO org.annual_budgets (tenant_id, id, year, currency, created_by, created_at, version)
            VALUES ($1, gen_random_uuid(), 2025, 'EUR', gen_random_uuid(), now(), 1) RETURNING id),
        plan AS (
            INSERT INTO org.annual_budget_versions (tenant_id, budget_id, number, state, created_by, created_at)
            SELECT $1, id, 1, 'Draft', gen_random_uuid(), now() FROM budget),
        line AS (
            INSERT INTO org.annual_budget_lines (tenant_id, budget_id, version_number, facility_id, kind, month, amount)
            SELECT $1, id, 1, {Site}, 'Part', 1, 1 FROM budget)
        INSERT INTO org.stock_sources (tenant_id, id, part_id, name, created_at, version)
        SELECT $1, gen_random_uuid(), id, 'S', now(), 1 FROM org.parts WHERE tenant_id = $1 AND normalized_sku = 'OTHER'
        """,

        $$"""
        WITH connector AS (
            INSERT INTO org.connectors (tenant_id, id, name, source_system, key_hash, scopes, facility_ids, created_by,
                created_at, valid_until, webhook_events, version)
            SELECT $1, gen_random_uuid(), 'C', 'erp', decode(md5($1::text), 'hex'), ARRAY['SendOrders'], ARRAY[{{Site}}],
                gen_random_uuid(), now(), now() + interval '1 day', ARRAY[]::text[], 1 RETURNING id),
        entry AS (
            INSERT INTO org.inbox_events (tenant_id, id, connector_id, source_system, kind, external_key, external_version,
                facility_id, payload, content_hash, state, attempts, error_fields, received_at, version)
            SELECT $1, gen_random_uuid(), id, 'erp', 'Order', 'K', 1, {{Site}}, '{}', decode('00', 'hex'), 'Failed', 1,
                ARRAY[]::text[], now(), 1 FROM connector),
        delivery AS (
            INSERT INTO org.deliveries (tenant_id, id, connector_id, event_type, payload, state, attempts, next_try_at,
                created_at, version)
            SELECT $1, gen_random_uuid(), id, 'Test', '{}', 'Failed', 1, now(), now(), 1 FROM connector),
        reading AS (
            INSERT INTO org.dataset_snapshots (tenant_id, id, connector_id, dataset_id, content, created_at, expires_at)
            SELECT $1, gen_random_uuid(), id, 'R01', '{}', now(), now() + interval '1 day' FROM connector),
        line AS (SELECT id, vendor_id, part_id FROM org.quote_lines WHERE tenant_id = $1 LIMIT 1),
        quick AS (
            INSERT INTO org.quick_parts (tenant_id, id, source_system, facility_id, warehouse_id, vendor_id, part_id,
                outside_code, quote_line_id, updated_at)
            SELECT $1, gen_random_uuid(), 'erp', store.facility_id, store.id, line.vendor_id, line.part_id, 'C', line.id, now()
            FROM line, (SELECT id, facility_id FROM org.warehouses WHERE tenant_id = $1 LIMIT 1) store)
        INSERT INTO org.sku_reviews (tenant_id, id, source_system, vendor_id, outside_code, reason, state, seen_at, version)
        SELECT $1, gen_random_uuid(), 'erp', vendor_id, 'C-2', 'UnknownSku', 'Open', now(), 1 FROM line
        """,

        """
        WITH channel AS (
            INSERT INTO org.channels (tenant_id, id, meter_id, name, quantity, unit, source, source_system, key,
                expected_seconds, is_submeter, is_active, version, created_by, created_at)
            SELECT $1, gen_random_uuid(), id, 'C', 'Duration', 'h', 'Gateway', 'gateway', 'K', 900, false, true, 1,
                gen_random_uuid(), now()
            FROM org.meters WHERE tenant_id = $1 AND name = 'M' RETURNING id, meter_id),
        choice AS (
            INSERT INTO org.channel_choices (tenant_id, id, meter_id, channel_id, valid_from, chosen_by)
            SELECT $1, gen_random_uuid(), meter_id, id, now(), gen_random_uuid() FROM channel),
        sample AS (
            INSERT INTO org.samples (tenant_id, channel_id, observed_at, value, quality, received_at)
            SELECT $1, id, now(), 1, 'Good', now() FROM channel),
        outage AS (
            INSERT INTO org.channel_outages (tenant_id, id, channel_id, last_sample_at, opened_at)
            SELECT $1, gen_random_uuid(), id, now() - interval '1 day', now() FROM channel),
        pilot AS (
            INSERT INTO org.condition_pilots (tenant_id, id, channel_id, from_day, to_day, method, method_version, unit,
                inputs, input_hash, result, work_ids, is_without_repairs, created_by, created_at)
            SELECT $1, gen_random_uuid(), id, '2026-01-01', '2026-03-31', 'm', 1, 'h', '{}', sha256('x'), '{}', '{}', false,
                gen_random_uuid(), now() FROM channel)
        INSERT INTO org.sample_sums (tenant_id, channel_id, start_at, epoch, used, used_in_gaps, gap_seconds, total, good,
            uncertain, bad, lower)
        SELECT $1, id, '2099-01-01Z', 0, 0, 0, 0, 0, 0, 0, 1, 0 FROM channel
        """,

        """
        WITH code AS (
            INSERT INTO org.machine_codes (tenant_id, id, source_system, code, is_downtime, created_at, version)
            VALUES ($1, gen_random_uuid(), 'erp', 'E', false, now(), 1) RETURNING id),
        device AS (
            INSERT INTO org.machine_devices (tenant_id, id, source_system, key, asset_id, is_active, created_by, created_at,
                version)
            SELECT $1, gen_random_uuid(), 'erp', 'K', id, true, gen_random_uuid(), now(), 1
            FROM org.assets WHERE tenant_id = $1 LIMIT 1 RETURNING id),
        alarm AS (
            INSERT INTO org.machine_alarms (tenant_id, id, device_id, code_id, kind, opened_at, opened_downtime, version)
            SELECT $1, gen_random_uuid(), device.id, code.id, 'Fault', now(), false, 1 FROM device, code
            RETURNING id, device_id, code_id)
        INSERT INTO org.machine_events (tenant_id, id, source_system, message_id, device_id, code_id, kind, state, occurred_at,
            received_at, connector_id, alarm_id, version)
        SELECT $1, gen_random_uuid(), 'erp', 'M', alarm.device_id, alarm.code_id, 'Fault', 'Opened', now(), now(),
            connector.id, alarm.id, 1
        FROM alarm, (SELECT id FROM org.connectors WHERE tenant_id = $1 LIMIT 1) connector
        """,

        $$"""
        WITH settings AS (
            INSERT INTO org.assistance_settings (tenant_id, transcribes, drafts, sends_sensitive, version)
            VALUES ($1, false, false, false, 1)),
        voice AS (
            INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at,
                action_due_at)
            VALUES ($1, gen_random_uuid(), 'Recording', 'F', 'audio/mp4', 1, {{Person}}, now(), '2099-01-01Z') RETURNING id),
        transcript AS (
            INSERT INTO org.transcripts (tenant_id, id, file_id, language, state, text, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), id, 'en', 'Off', 'T', {{Person}}, now(), 1 FROM voice),
        suggestion AS (
            INSERT INTO org.suggestions (tenant_id, id, facility_id, kind, source_text, source_version, language, state, draft,
                fields, is_asset_decided, offered_grounds, cited_grounds, created_by, created_at, version)
            VALUES ($1, gen_random_uuid(), {{Site}}, 'Text', 'T', 1, 'en', 'Rejected', 'Off', '[]', false, ARRAY[]::uuid[],
                ARRAY[]::uuid[], {{Person}}, now(), 2) RETURNING id)
        INSERT INTO org.suggestion_decisions (tenant_id, suggestion_id, is_approved, is_existing_work, reason, changes,
            decided_by, decided_at)
        SELECT $1, id, false, false, 'R', '[]', {{Person}}, now() FROM suggestion
        """,

        $"""
        WITH cost AS (
            INSERT INTO org.cost_entries (tenant_id, id, facility_id, kind, cost_on, amount, currency, description, entered_by,
                created_at)
            VALUES ($1, gen_random_uuid(), {Site}, 'Other', '2025-01-01', 1, 'EUR', 'D', gen_random_uuid(), now())
            RETURNING id, facility_id),
        line AS (
            INSERT INTO org.ledger_lines (tenant_id, id, facility_id, cost_entry_id, connector_id, quantity, unit, state, problem,
                attempts, next_try_at, sent_by, created_at, version)
            SELECT $1, gen_random_uuid(), cost.facility_id, cost.id, connector.id, 1, 'Service', 'Failed', 'NoAnswer', 1, now(),
                gen_random_uuid(), now(), 1
            FROM cost, (SELECT id FROM org.connectors WHERE tenant_id = $1 LIMIT 1) connector),
        person AS (
            INSERT INTO org.outside_people (tenant_id, id, source_system, outside_id, membership_id, created_by, created_at)
            VALUES ($1, gen_random_uuid(), 'people', 'P', {Member}, gen_random_uuid(), now())
            RETURNING id, source_system, membership_id),
        availability AS (
            INSERT INTO org.outside_availabilities (tenant_id, id, outside_person_id, membership_id, source_system, record_key,
                starts_at, ends_at, state, review, received_at, version)
            SELECT $1, gen_random_uuid(), id, membership_id, source_system, 'A', '2099-03-01Z', '2099-03-02Z', 'Away', 'None',
                now(), 1
            FROM person)
        INSERT INTO org.outside_certificates (tenant_id, id, outside_person_id, membership_id, source_system, record_key,
            skill_id, valid_from, is_withdrawn, review, received_at, version)
        SELECT $1, gen_random_uuid(), person.id, person.membership_id, person.source_system, 'C', skill.id, '2026-01-01', false,
            'None', now(), 1
        FROM person, (SELECT id FROM org.skills WHERE tenant_id = $1 LIMIT 1) skill
        """,

        $$"""
        INSERT INTO org.analysis_runs (tenant_id, id, kind, report, language, read_at, source_ids, work_ids, procedure_ids,
            is_origin_known, digest, facts, unanswered, state, prompt_version, explanations, decision, created_by, created_at, version)
        VALUES ($1, gen_random_uuid(), 'Report', '{"id":"R01"}', 'en', now(), ARRAY[]::uuid[], ARRAY[]::uuid[],
            ARRAY[]::uuid[], true, '\x00', '[]',
            '[]', 'Off', 1, '[]', 'Open', {{Person}}, now(), 1)
        """,

        """
        WITH asset AS (SELECT id, category_id FROM org.assets WHERE tenant_id = $1 ORDER BY id LIMIT 1),
        looked AS (
            INSERT INTO org.asset_risk_checks (tenant_id, asset_id, checked_at) SELECT $1, id, now() FROM asset),
        risk AS (
            INSERT INTO org.asset_risks (tenant_id, id, asset_id, kind, method, method_version, confidence, reason,
                horizon_days, action, factors, sources, counts_work, observed_at, checked_at, version)
            SELECT $1, gen_random_uuid(), id, 'FailureTrend', 'm', 1, 'Low', 'SmallSample', 30, 'ReviewMaintenance', '[]',
                '[]', false, now(), now(), 1 FROM asset),
        record AS (
            INSERT INTO org.production_records (tenant_id, id, asset_id, started_at, ended_at, unit, recorded_by,
                recorded_at, version)
            SELECT $1, gen_random_uuid(), id, now() - interval '1 hour', now(), 'piece', gen_random_uuid(), now(), 1
            FROM asset),
        proposal AS (
            INSERT INTO org.interval_proposals (tenant_id, id, plan_id, plan_version, method, method_version, confidence,
                reason, present_unit, present_every, proposed_unit, proposed_every, from_at, until_at, failures,
                present_work_minutes, proposed_work_minutes, present_downtime_minutes, proposed_downtime_minutes,
                planned_work_ids, repair_ids, created_by, created_at, state, version)
            SELECT $1, gen_random_uuid(), id, 1, 'm', 1, 'Low', 'SmallSample', 'Day', 60, 'Day', 30, now(), now(), 3, 1, 2,
                2, 1, '{}', '{}', gen_random_uuid(), now(), 'Open', 1
            FROM (SELECT id FROM org.maintenance_plans WHERE tenant_id = $1 ORDER BY id LIMIT 1) plan),
        analysis AS (
            INSERT INTO org.failure_analyses (tenant_id, id, asset_id, failure_mode_id, effect, cause, severity, occurrence,
                detection, is_active, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), asset.id, mode.id, 'E', 'C', 1, 1, 1, true, gen_random_uuid(), now(), 1
            FROM asset, (SELECT id FROM org.failure_modes WHERE tenant_id = $1 ORDER BY id LIMIT 1) mode RETURNING id)
        INSERT INTO org.failure_analysis_changes (tenant_id, id, analysis_id, effect, cause, severity, occurrence, detection,
            is_active, reason, changed_by, changed_at)
        SELECT $1, gen_random_uuid(), id, 'E', 'C', 1, 1, 1, true, 'R', gen_random_uuid(), now() FROM analysis
        """,

        $$"""
        WITH number AS (SELECT gen_random_uuid() AS id),
        document AS (
            INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at,
                action_due_at)
            VALUES ($1, gen_random_uuid(), 'Manual', 'F', 'application/pdf', 1, {{Person}}, now(), '2099-01-01Z') RETURNING id),
        manual AS (
            INSERT INTO org.manuals (tenant_id, id, series_id, title, manufacturer, model, edition, starts_on, file_id,
                created_by, created_at, version)
            SELECT $1, number.id, number.id, 'T', 'M', 'X', '1', '2026-01-01', document.id, {{Person}}, now(), 1
            FROM number, document RETURNING id),
        suggestion AS (
            INSERT INTO org.manual_suggestions (tenant_id, id, asset_id, manual_id, language, state, steps, created_by,
                created_at, version)
            SELECT $1, gen_random_uuid(), asset.id, manual.id, 'en', 'Done', '[]', {{Person}}, now(), 2
            FROM manual, (SELECT id FROM org.assets WHERE tenant_id = $1 LIMIT 1) asset)
        INSERT INTO org.procedure_sources (tenant_id, procedure_id, field_id, manual_id, page, quote, is_quote_checked)
        SELECT $1, procedure.id, gen_random_uuid(), manual.id, 1, 'Q', false
        FROM manual, (SELECT id FROM org.procedures WHERE tenant_id = $1 LIMIT 1) procedure
        """,

        // At a facility of its own, because other tests expect one work at the first one. It comes last, because the
        // statements above find the facility by being the only one.
        """
        WITH site AS (
            INSERT INTO org.facilities (tenant_id, id, code, name, time_zone, created_at, version)
            VALUES ($1, gen_random_uuid(), 'LINKED', 'Linked', 'UTC', now(), 1) RETURNING id),
        work AS (
            INSERT INTO org.work_orders (tenant_id, id, year, sequence, is_request, status, facility_id, work_type_id,
                priority, title, description, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), 2025, number, false, 'Open', site.id, type.id, 'Low', 'T', 'D',
                gen_random_uuid(), now(), 1
            FROM site, org.work_types type, generate_series(1, 2) number
            WHERE type.tenant_id = $1 AND type.key = 'inspection' RETURNING id, facility_id, sequence),
        transfer AS (
            INSERT INTO org.asset_transfers (tenant_id, id, asset_id, from_facility_id, to_facility_id, status, reason,
                requested_by, requested_at, closed_by, closed_at, close_reason, version)
            SELECT $1, gen_random_uuid(), asset.id, asset.facility_id, site.id, 'Cancelled', 'R', gen_random_uuid(), now(),
                gen_random_uuid(), now(), 'R', 1
            FROM org.assets asset, site WHERE asset.tenant_id = $1 LIMIT 1)
        INSERT INTO org.work_order_dependencies (tenant_id, work_order_id, main_work_order_id, facility_id, is_required,
            diagnosis, reason, created_by, created_at)
        SELECT $1, dependent.id, main.id, main.facility_id, true, 'D', 'R', gen_random_uuid(), now()
        FROM work main JOIN work dependent ON main.sequence = 1 AND dependent.sequence = 2
        """,
    ];
}
