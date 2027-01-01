using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The database refuses a relation to another organization or site, whatever the application checks before.</summary>
public sealed class CrossingRelationTests(DatabaseFixture database)
{
    /// <summary>
    /// The statement points a record of the organization $1 at the site $2 to the target $3. The table says where the
    /// target is found. The guards refuse a target of another site and one of another organization. Mostly this is one
    /// foreign key; where a trigger compares the sites, it does not even see the other organization.
    /// </summary>
    private static readonly Dictionary<string, Relation> Relations = new()
    {
        ["team of new work"] = new(
            "org.teams", NewWork("team_id"), "fk_work_orders_teams_tenant_id_facility_id_team_id"),
        ["location of new work"] = new(
            "org.locations", NewWork("location_id"), "fk_work_orders_locations_tenant_id_facility_id_location_id"),
        ["asset of new work"] = new(
            "org.assets", NewWork("asset_id"), "tr_work_orders_asset_facility", "fk_work_orders_assets_tenant_id_asset_id"),
        ["team of work"] = new(
            "org.teams", ChangedWork("team_id"), "fk_work_orders_teams_tenant_id_facility_id_team_id"),
        ["location of work"] = new(
            "org.locations", ChangedWork("location_id"), "fk_work_orders_locations_tenant_id_facility_id_location_id"),
        ["asset of work"] = new(
            "org.assets", ChangedWork("asset_id"), "tr_work_orders_asset_facility", "fk_work_orders_assets_tenant_id_asset_id"),
        ["location of a service zone"] = new(
            "org.locations",
            """
            INSERT INTO org.service_zone_places (tenant_id, id, service_zone_id, facility_id, location_id)
            SELECT $1, gen_random_uuid(), id, $2, $3 FROM org.service_zones WHERE tenant_id = $1
            """,
            "fk_service_zone_places_locations_tenant_id_facility_id_locatio"),
        ["source of repeated work"] = new(
            "org.work_orders", NewWork("recurs_from_id"), "fk_work_orders_work_orders_tenant_id_facility_id_recurs_from_id"),
        ["parent of a location"] = new(
            "org.locations",
            """
            INSERT INTO org.locations (tenant_id, id, facility_id, parent_id, kind, code, name, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), $2, $3, 'Area', 'N', 'N', true, now(), 1)
            """,
            "fk_locations_locations_tenant_id_facility_id_parent_id"),
        ["parent of an asset"] = new(
            "org.assets", NewAsset("parent_id"), "fk_assets_assets_tenant_id_facility_id_parent_id"),
        ["location of an asset"] = new(
            "org.locations", NewAsset("location_id"), "fk_assets_locations_tenant_id_facility_id_location_id"),
        ["link of a join request"] = new(
            "identity.join_links",
            """
            INSERT INTO identity.join_requests (tenant_id, id, facility_id, join_link_id, user_id, role, email,
                display_name, status, created_at, version)
            VALUES ($1, gen_random_uuid(), $2, $3, platform.current_user_id(), 'Requester', 'n@example.test', 'N',
                'Pending', now(), 1)
            """,
            "fk_join_requests_join_links_tenant_id_facility_id_join_link_id"),
        ["policy of a service level"] = new(
            "org.sla_policies",
            """
            INSERT INTO org.sla_periods (tenant_id, id, work_order_id, policy_id, calendar_id, started_at, is_reopened,
                priority, paused_time, ended_at, outcome)
            SELECT $1, gen_random_uuid(), work.id, $3, calendar.id, now(), false, 'Low', interval '0', now(), 'Cancelled'
            FROM org.work_orders work, org.work_calendars calendar WHERE work.facility_id = $2
            """,
            "tr_sla_periods_policy_facility", "fk_sla_periods_sla_policies_tenant_id_policy_id"),
        ["location of a finding"] = new(
            "org.locations", NewFinding("location_id"), "fk_findings_locations_tenant_id_facility_id_location_id"),
        ["asset of a finding"] = new(
            "org.assets", NewFinding("asset_id"), "tr_findings_asset_facility", "fk_findings_assets_tenant_id_asset_id"),
        ["inspection of a finding"] = new(
            "org.inspections",
            """
            INSERT INTO org.findings (tenant_id, id, facility_id, inspection_id, field_id, is_critical_question, title,
                severity, state, notices_sent, created_by, created_at, version)
            VALUES ($1, gen_random_uuid(), $2, $3, gen_random_uuid(), false, 'N', 'Low', 'Open', 0, gen_random_uuid(),
                now(), 1)
            """,
            "fk_findings_inspections_tenant_id_facility_id_inspection_id"),
        ["work of a finding"] = new(
            "org.work_orders", NewFinding("work_order_id"), "fk_findings_work_orders_tenant_id_facility_id_work_order_id"),
        ["corrective work of a finding"] = new(
            "org.work_orders", NewFinding("corrective_work_order_id"),
            "fk_findings_work_orders_tenant_id_facility_id_corrective_work_"),
        ["origin of a finding of cleaning"] = new(
            "org.work_orders", NewFinding("origin_work_order_id"),
            "fk_findings_work_orders_tenant_id_facility_id_origin_work_orde"),
        ["finding of an exceeded limit"] = new(
            "org.findings",
            """
            WITH proof AS (
                INSERT INTO org.field_proofs (tenant_id, id, work_order_id, field_rule_version_id, condition_id, kind,
                    recorded_by, recorded_at)
                SELECT tenant_id, gen_random_uuid(), work_order_id, field_rule_version_id, gen_random_uuid(),
                    'DocumentRead', recorded_by, now()
                FROM org.field_proofs RETURNING id, work_order_id, condition_id)
            INSERT INTO org.threshold_follow_ups (tenant_id, id, work_order_id, condition_id, proof_id, finding_id,
                facility_id, created_at)
            SELECT $1, gen_random_uuid(), work_order_id, condition_id, id, $3, $2, now() FROM proof
            """,
            "fk_threshold_follow_ups_findings_tenant_id_facility_id_finding"),
        ["shift of a shared position"] = new(
            "org.shifts",
            """
            INSERT INTO org.sharing_sessions (tenant_id, id, membership_id, facility_id, shift_id, shift_on, ends_at,
                sign_in_id, policy_number, consented_at, started_at, active_since)
            SELECT $1, gen_random_uuid(), member.id, $2, $3, '2099-01-01', '2099-01-01 16:00Z', gen_random_uuid(),
                policy.number, '2099-01-01 08:00Z', '2099-01-01 08:00Z', '2099-01-01 08:00Z'
            FROM org.sharing_policies policy, identity.memberships member
            WHERE policy.tenant_id = $1 AND member.tenant_id = $1 LIMIT 1
            """,
            "fk_sharing_sessions_shifts_tenant_id_facility_id_shift_id"),
        ["main work of dependent work"] = new(
            "org.work_orders",
            """
            WITH dependent AS (
                INSERT INTO org.work_orders (tenant_id, id, year, sequence, is_request, status, facility_id, work_type_id,
                    priority, title, description, created_by, created_at, version)
                SELECT $1, gen_random_uuid(), 2026, 2, false, 'Open', $2, id, 'Low', 'N', 'N', gen_random_uuid(), now(), 1
                FROM org.work_types WHERE key = 'inspection' RETURNING id)
            INSERT INTO org.work_order_dependencies (tenant_id, work_order_id, main_work_order_id, facility_id,
                is_required, diagnosis, reason, created_by, created_at)
            SELECT $1, id, $3, $2, true, 'N', 'N', gen_random_uuid(), now() FROM dependent
            """,
            "fk_work_order_dependencies_work_orders_tenant_id_facility_id_m"),
        // A program of cleaning has the identifier of its program of rounds.
        ["program of a cleaning follow-up"] = new(
            "org.inspection_programs",
            NewFollowUp("$3", "(SELECT id FROM org.work_orders WHERE facility_id = $2)"),
            "tr_cleaning_follow_ups_program_facility",
            "fk_cleaning_follow_ups_cleaning_programs_tenant_id_program_id"),
        ["work of a cleaning follow-up"] = new(
            "org.work_orders",
            NewFollowUp("(SELECT program_id FROM org.cleaning_programs WHERE facility_id = $2)", "$3"),
            "tr_cleaning_follow_ups_work_order_facility",
            "fk_cleaning_follow_ups_work_orders_tenant_id_work_order_id"),
        ["finding of a suggestion"] = new(
            "org.findings",
            """
            INSERT INTO org.suggestions (tenant_id, id, facility_id, kind, finding_id, source_text, source_version, language,
                state, draft, fields, is_asset_decided, offered_grounds, cited_grounds, created_by, created_at, version)
            VALUES ($1, gen_random_uuid(), $2, 'Finding', $3, 'N', 1, 'en', 'Open', 'Off', '[]', false, ARRAY[]::uuid[],
                ARRAY[]::uuid[], gen_random_uuid(), now(), 1)
            """,
            "fk_suggestions_findings_tenant_id_facility_id_finding_id"),
        ["asset of an inspection"] = new(
            "org.assets",
            """
            INSERT INTO org.inspections (tenant_id, id, facility_id, asset_id, procedure_version_id, assignee_id, status,
                created_by, created_at, answers_version, version)
            SELECT $1, gen_random_uuid(), $2, $3, version.id, member.id, 'Open', member.user_id, now(), 1, 1
            FROM org.procedure_versions version, identity.memberships member LIMIT 1
            """,
            "tr_inspections_asset_facility", "fk_inspections_assets_tenant_id_asset_id"),
        ["asset of a checkpoint"] = new(
            "org.assets", NewCheckpoint, "tr_inspection_program_checkpoints_asset_facility",
            "fk_inspection_program_checkpoints_assets_tenant_id_asset_id"),
        ["work of a last control"] = new(
            "org.work_orders",
            """
            INSERT INTO org.last_controls (tenant_id, id, facility_id, work_order_id, procedure_version_id, finished_at,
                created_at, version)
            SELECT $1, gen_random_uuid(), $2, $3, id, now(), now(), 1 FROM org.procedure_versions LIMIT 1
            """,
            "fk_last_controls_work_orders_tenant_id_facility_id_work_order_"),
        ["control before a last control"] = new(
            "org.last_controls",
            """
            INSERT INTO org.last_controls (tenant_id, id, facility_id, work_order_id, procedure_version_id, finished_at,
                previous_id, created_at, version)
            SELECT $1, gen_random_uuid(), $2, work_order_id, procedure_version_id, finished_at, $3, now(), 1
            FROM org.last_controls WHERE facility_id = $2 LIMIT 1
            """,
            "fk_last_controls_last_controls_tenant_id_facility_id_previous_"),
        ["team of an environment obligation"] = new(
            "org.teams",
            """
            INSERT INTO org.environment_obligations (tenant_id, id, facility_id, medium, name, source, team_id, procedure_id,
                field_id, unit, period_unit, period_every, starts_on, grace_days, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), $2, 'Air', 'N', 'N', $3, form.id, gen_random_uuid(), 'N', 'Month', 1, '2099-01-01',
                0, gen_random_uuid(), now(), 1
            FROM (SELECT id FROM org.procedures WHERE tenant_id = $1 LIMIT 1) form
            """,
            "fk_environment_obligations_teams_tenant_id_facility_id_team_id"),
        ["case of an environment breach"] = new(
            "org.findings",
            """
            WITH obligation AS (
                INSERT INTO org.environment_obligations (tenant_id, id, facility_id, medium, name, source, responsible_id, procedure_id,
                    field_id, unit, period_unit, period_every, starts_on, grace_days, created_by, created_at, version)
                SELECT $1, gen_random_uuid(), $2, 'Air', 'N', 'N', member.id, form.id, gen_random_uuid(), 'N', 'Month', 1, '2099-01-01',
                    0, gen_random_uuid(), now(), 1
                FROM (SELECT id FROM org.procedures WHERE tenant_id = $1 LIMIT 1) form,
                    (SELECT id FROM identity.memberships WHERE tenant_id = $1 LIMIT 1) member
                RETURNING id),
            period AS (
                INSERT INTO org.environment_periods (tenant_id, id, facility_id, obligation_id, first_day, last_day, due_at)
                SELECT $1, gen_random_uuid(), $2, id, '2099-01-01', '2099-01-31', '2099-02-01Z' FROM obligation
                RETURNING id, obligation_id)
            INSERT INTO org.environment_breaches (tenant_id, id, facility_id, obligation_id, period_id, kind, finding_id,
                created_at)
            SELECT $1, gen_random_uuid(), $2, obligation_id, id, 'Late', $3, now() FROM period
            """,
            "fk_environment_breaches_findings_tenant_id_facility_id_finding"),
        ["last control of an inspection"] = new(
            "org.last_controls",
            """
            INSERT INTO org.inspections (tenant_id, id, facility_id, last_control_id, procedure_version_id, assignee_id,
                status, created_by, created_at, answers_version, version)
            SELECT $1, gen_random_uuid(), $2, $3, version.id, member.id, 'Open', member.user_id, now(), 1, 1
            FROM org.procedure_versions version, identity.memberships member LIMIT 1
            """,
            "fk_inspections_last_controls_tenant_id_facility_id_last_contro"),
        ["inspection of a result link"] = new(
            "org.inspections",
            """
            INSERT INTO org.result_links (tenant_id, id, facility_id, inspection_id, recipient_name, recipient_email, code_hash,
                created_by, created_at, expires_at, version)
            VALUES ($1, gen_random_uuid(), $2, $3, 'N', 'n@example.test', sha256('N'), gen_random_uuid(), now(),
                now() + interval '1 day', 1)
            """,
            "fk_result_links_inspections_tenant_id_facility_id_inspection_id"),
        ["inspection of a held batch"] = new(
            "org.inspections",
            """
            INSERT INTO org.quality_holds (tenant_id, id, facility_id, inspection_id, opened_at)
            VALUES ($1, gen_random_uuid(), $2, $3, now())
            """,
            "fk_quality_holds_inspections_tenant_id_facility_id_inspection_"),
        ["work that isolates a batch"] = new(
            "org.work_orders",
            """
            INSERT INTO org.quality_holds (tenant_id, id, facility_id, inspection_id, isolation_work_order_id, opened_at)
            SELECT $1, gen_random_uuid(), $2, id, $3, now() FROM org.inspections WHERE facility_id = $2 LIMIT 1
            """,
            "fk_quality_holds_work_orders_tenant_id_facility_id_isolation_w"),
        ["warehouse of a bin"] = new(
            "org.warehouses",
            """
            INSERT INTO org.bins (tenant_id, id, facility_id, warehouse_id, code, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), $2, $3, 'N', true, now(), 1)
            """,
            "fk_bins_warehouses_tenant_id_facility_id_warehouse_id"),
        ["bin of a stock"] = new(
            "org.bins",
            """
            INSERT INTO org.stock_balances (tenant_id, id, part_id, bin_id, warehouse_id, facility_id, on_hand, reserved)
            SELECT $1, gen_random_uuid(), part.id, $3, warehouse.id, $2, 1, 0
            FROM org.parts part, org.warehouses warehouse WHERE part.sku = 'other' AND warehouse.facility_id = $2
            """,
            "fk_stock_balances_bins_tenant_id_facility_id_warehouse_id_bin_"),
        ["work of a reservation"] = new(
            "org.work_orders",
            """
            INSERT INTO org.stock_reservations (tenant_id, id, work_order_id, part_id, bin_id, warehouse_id, facility_id,
                quantity, remaining, created_by, created_at)
            SELECT $1, gen_random_uuid(), $3, part_id, bin_id, warehouse_id, $2, 1, 1, gen_random_uuid(), now()
            FROM org.stock_balances WHERE facility_id = $2
            """,
            "fk_stock_reservations_work_orders_tenant_id_facility_id_work_o"),
        ["work of a stock movement"] = new(
            "org.work_orders",
            """
            INSERT INTO org.stock_movements (tenant_id, id, part_id, bin_id, warehouse_id, facility_id, kind, quantity,
                on_hand_after, work_order_id, moved_by, moved_at)
            SELECT $1, gen_random_uuid(), part_id, bin_id, warehouse_id, $2, 'Issue', -1, 1, $3, gen_random_uuid(), now()
            FROM org.stock_balances WHERE facility_id = $2
            """,
            "fk_stock_movements_work_orders_tenant_id_facility_id_work_orde"),
        ["bin of a reservation"] = new(
            "org.bins",
            """
            INSERT INTO org.stock_reservations (tenant_id, id, work_order_id, part_id, bin_id, warehouse_id, facility_id,
                quantity, remaining, created_by, created_at)
            SELECT $1, gen_random_uuid(), work.id, balance.part_id, $3, balance.warehouse_id, $2, 1, 1, gen_random_uuid(), now()
            FROM org.stock_balances balance JOIN org.work_orders work ON work.facility_id = balance.facility_id
            WHERE balance.facility_id = $2 LIMIT 1
            """,
            "fk_stock_reservations_stock_balances_tenant_id_facility_id_war"),
        ["bin of a stock movement"] = new(
            "org.bins",
            """
            INSERT INTO org.stock_movements (tenant_id, id, part_id, bin_id, warehouse_id, facility_id, kind, quantity,
                on_hand_after, moved_by, moved_at)
            SELECT $1, gen_random_uuid(), part_id, $3, warehouse_id, $2, 'Receipt', 1, 1, gen_random_uuid(), now()
            FROM org.stock_balances WHERE facility_id = $2
            """,
            "fk_stock_movements_stock_balances_tenant_id_facility_id_wareho"),
        ["issue of a return"] = new(
            "org.stock_movements",
            """
            INSERT INTO org.stock_movements (tenant_id, id, part_id, bin_id, warehouse_id, facility_id, kind, quantity,
                on_hand_after, returns_id, work_order_id, moved_by, moved_at)
            SELECT $1, gen_random_uuid(), balance.part_id, balance.bin_id, balance.warehouse_id, $2, 'Return', 1, 1, $3,
                work.id, gen_random_uuid(), now()
            FROM org.stock_balances balance JOIN org.work_orders work ON work.facility_id = balance.facility_id
            WHERE balance.facility_id = $2 LIMIT 1
            """,
            "fk_stock_movements_stock_movements_tenant_id_facility_id_part_"),
        ["warehouse of a proposed order"] = new(
            "org.warehouses",
            """
            INSERT INTO org.stock_proposals (tenant_id, id, part_id, warehouse_id, facility_id, state, quantity, on_hand,
                reserved, open_orders, target, created_at, version)
            SELECT $1, gen_random_uuid(), id, $3, $2, 'Open', 1, 0, 0, 0, 1, now(), 1 FROM org.parts WHERE sku = 'other'
            """,
            "fk_stock_proposals_warehouses_tenant_id_facility_id_warehouse_",
            IsOfWorker: true),
        ["work of a vendor"] = new(
            "org.work_orders",
            """
            INSERT INTO org.vendor_jobs (tenant_id, id, facility_id, work_order_id, vendor_id, contract_id, status,
                instructions, dispatched_at, version)
            SELECT $1, gen_random_uuid(), $2, $3, vendor_id, id, 'Offered', 'N', now(), 1 FROM org.vendor_contracts
            """,
            "fk_vendor_jobs_work_orders_tenant_id_facility_id_work_order_id"),
        ["queue of a category"] = new(
            "org.purchase_queues",
            """
            INSERT INTO org.purchase_queue_categories (tenant_id, facility_id, category_id, queue_id)
            SELECT $1, $2, id, $3 FROM org.request_categories LIMIT 1
            """,
            "fk_purchase_queue_categories_purchase_queues_tenant_id_facilit"),
        ["queue of an order"] = new(
            "org.purchase_queues",
            """
            INSERT INTO org.purchase_orders (tenant_id, id, facility_id, warehouse_id, queue_id, vendor_id, year, sequence,
                state, current_version, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), $2, warehouse_id, $3, vendor_id, 2026, 9, 'Draft', 1, gen_random_uuid(), now(), 1
            FROM org.purchase_orders WHERE facility_id = $2
            """,
            "fk_purchase_orders_purchase_queues_tenant_id_facility_id_queue"),
        ["warehouse of an order"] = new(
            "org.warehouses",
            """
            INSERT INTO org.purchase_orders (tenant_id, id, facility_id, warehouse_id, queue_id, vendor_id, year, sequence,
                state, current_version, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), $2, $3, NULL, vendor_id, 2026, 9, 'Draft', 1, gen_random_uuid(), now(), 1
            FROM org.purchase_orders WHERE facility_id = $2
            """,
            "fk_purchase_orders_warehouses_tenant_id_facility_id_warehouse_"),
        ["queue of a purchase request"] = new(
            "org.purchase_queues",
            """
            INSERT INTO org.purchase_requests (tenant_id, id, facility_id, part_id, quantity, state, queue_id, created_by,
                created_at, version)
            SELECT $1, gen_random_uuid(), $2, part_id, 1, 'Open', $3, gen_random_uuid(), now(), 1
            FROM org.purchase_requests WHERE facility_id = $2
            """,
            "fk_purchase_requests_purchase_queues_tenant_id_facility_id_que"),
        ["warehouse of a purchase request"] = new(
            "org.warehouses",
            """
            INSERT INTO org.purchase_requests (tenant_id, id, facility_id, part_id, quantity, state, warehouse_id, created_by,
                created_at, version)
            SELECT $1, gen_random_uuid(), $2, part_id, 1, 'Open', $3, gen_random_uuid(), now(), 1
            FROM org.purchase_requests WHERE facility_id = $2
            """,
            "fk_purchase_requests_warehouses_tenant_id_facility_id_warehous"),
        ["work of a purchase request"] = new(
            "org.work_orders",
            """
            INSERT INTO org.purchase_requests (tenant_id, id, facility_id, part_id, quantity, state, work_order_id, created_by,
                created_at, version)
            SELECT $1, gen_random_uuid(), $2, part_id, 1, 'Open', $3, gen_random_uuid(), now(), 1
            FROM org.purchase_requests WHERE facility_id = $2
            """,
            "fk_purchase_requests_work_orders_tenant_id_facility_id_work_or"),
        ["proposal of a purchase request"] = new(
            "org.stock_proposals",
            """
            INSERT INTO org.purchase_requests (tenant_id, id, facility_id, part_id, quantity, state, stock_proposal_id, created_by,
                created_at, version)
            SELECT $1, gen_random_uuid(), $2, part_id, 1, 'Open', $3, gen_random_uuid(), now(), 1
            FROM org.purchase_requests WHERE facility_id = $2
            """,
            "fk_purchase_requests_stock_proposals_tenant_id_facility_id_sto"),
        ["order of a purchase request"] = new(
            "org.purchase_orders",
            """
            INSERT INTO org.purchase_requests (tenant_id, id, facility_id, part_id, quantity, state, order_id, created_by,
                created_at, version)
            SELECT $1, gen_random_uuid(), $2, part_id, 1, 'Ordered', $3, gen_random_uuid(), now(), 1
            FROM org.purchase_requests WHERE facility_id = $2
            """,
            "fk_purchase_requests_purchase_orders_tenant_id_facility_id_ord"),
        ["order of a receipt"] = new(
            "org.purchase_orders",
            """
            INSERT INTO org.purchase_receipts (tenant_id, id, facility_id, order_id, version_number, kind, recorded_by, recorded_at)
            VALUES ($1, gen_random_uuid(), $2, $3, 1, 'Receipt', gen_random_uuid(), now())
            """,
            "fk_purchase_receipts_purchase_orders_tenant_id_facility_id_ord",
            "fk_purchase_receipts_purchase_order_versions_tenant_id_order_i"),
        ["receipt of a return"] = new(
            "org.purchase_receipts",
            """
            INSERT INTO org.purchase_receipts (tenant_id, id, facility_id, order_id, version_number, kind, source_id, reason,
                recorded_by, recorded_at)
            SELECT $1, gen_random_uuid(), $2, order_id, 1, 'Return', $3, 'R', gen_random_uuid(), now()
            FROM org.purchase_receipts WHERE facility_id = $2
            """,
            "fk_purchase_receipts_purchase_receipts_tenant_id_facility_id_o"),
        ["receipt of a line"] = new(
            "org.purchase_receipts",
            """
            INSERT INTO org.purchase_receipt_lines (tenant_id, id, facility_id, receipt_id, order_id, version_number,
                order_line_id, part_id, movement_id, quantity, source_line_id)
            SELECT $1, gen_random_uuid(), $2, $3, order_id, 1, order_line_id, part_id, (
                SELECT id FROM org.stock_movements WHERE facility_id = $2
                    AND id NOT IN (SELECT movement_id FROM org.purchase_receipt_lines) LIMIT 1), 1, NULL
            FROM org.purchase_receipt_lines WHERE facility_id = $2
            """,
            "fk_purchase_receipt_lines_purchase_receipts_tenant_id_facility"),
        ["movement of a receipt"] = new(
            "org.stock_movements",
            """
            INSERT INTO org.purchase_receipt_lines (tenant_id, id, facility_id, receipt_id, order_id, version_number,
                order_line_id, part_id, movement_id, quantity, source_line_id)
            SELECT $1, gen_random_uuid(), $2, receipt_id, order_id, 1, order_line_id, part_id, $3, 1, NULL
            FROM org.purchase_receipt_lines WHERE facility_id = $2
            """,
            "fk_purchase_receipt_lines_stock_movements_tenant_id_facility_i")
        {
            // A movement belongs to one line at most.
            Target = "id NOT IN (SELECT movement_id FROM org.purchase_receipt_lines)",
        },
        ["line of a returned line"] = new(
            "org.purchase_receipt_lines",
            """
            INSERT INTO org.purchase_receipt_lines (tenant_id, id, facility_id, receipt_id, order_id, version_number,
                order_line_id, part_id, movement_id, quantity, source_line_id)
            SELECT $1, gen_random_uuid(), $2, receipt_id, order_id, 1, order_line_id, part_id, (
                SELECT id FROM org.stock_movements WHERE facility_id = $2
                    AND id NOT IN (SELECT movement_id FROM org.purchase_receipt_lines) LIMIT 1), -1, $3
            FROM org.purchase_receipt_lines WHERE facility_id = $2
            """,
            "fk_purchase_receipt_lines_purchase_receipt_lines_tenant_id_fac"),
        ["asset of a cost"] = new(
            "org.assets",
            """
            INSERT INTO org.cost_entries (tenant_id, id, facility_id, asset_id, kind, cost_on, amount, currency,
                description, entered_by, created_at)
            VALUES ($1, gen_random_uuid(), $2, $3, 'Other', '2026-01-01', 1, 'EUR', 'D', gen_random_uuid(), now())
            """,
            "tr_cost_entries_asset_facility", "fk_cost_entries_assets_tenant_id_asset_id"),
        ["work of a cost"] = new(
            "org.work_orders",
            """
            INSERT INTO org.cost_entries (tenant_id, id, facility_id, work_order_id, kind, cost_on, amount, currency,
                description, entered_by, created_at)
            VALUES ($1, gen_random_uuid(), $2, $3, 'Other', '2026-01-01', 1, 'EUR', 'D', gen_random_uuid(), now())
            """,
            "fk_cost_entries_work_orders_tenant_id_facility_id_work_order_id"),
        ["line that a cost takes back"] = new(
            "org.cost_entries",
            """
            INSERT INTO org.cost_entries (tenant_id, id, facility_id, reverses_id, kind, cost_on, amount, currency,
                description, entered_by, created_at)
            VALUES ($1, gen_random_uuid(), $2, $3, 'Other', '2026-01-01', -1, 'EUR', 'D', gen_random_uuid(), now())
            """,
            "fk_cost_entries_cost_entries_tenant_id_facility_id_reverses_id"),
        ["cost of a line in a ledger"] = new(
            "org.cost_entries",
            """
            INSERT INTO org.ledger_lines (tenant_id, id, facility_id, cost_entry_id, connector_id, quantity, unit, state,
                attempts, sent_by, created_at, version)
            SELECT $1, gen_random_uuid(), $2, $3, id, 1, 'Service', 'Waiting', 0, gen_random_uuid(), now(), 1
            FROM org.connectors WHERE tenant_id = $1 LIMIT 1
            """,
            "fk_ledger_lines_cost_entries_tenant_id_facility_id_cost_entry_")
        {
            Target = "id NOT IN (SELECT cost_entry_id FROM org.ledger_lines)",
        },
        ["line that a line in a ledger takes back"] = new(
            "org.ledger_lines",
            """
            INSERT INTO org.ledger_lines (tenant_id, id, facility_id, cost_entry_id, corrects_id, connector_id, quantity, unit,
                state, attempts, sent_by, created_at, version)
            SELECT $1, gen_random_uuid(), $2, cost.id, $3, connector.id, 1, 'Service', 'Waiting', 0, gen_random_uuid(), now(), 1
            FROM org.connectors connector, org.cost_entries cost
            WHERE connector.tenant_id = $1 AND cost.tenant_id = $1 AND cost.facility_id = $2
                AND cost.id NOT IN (SELECT cost_entry_id FROM org.ledger_lines)
            LIMIT 1
            """,
            "fk_ledger_lines_ledger_lines_tenant_id_facility_id_corrects_id"),
        ["movement of a cost"] = new(
            "org.stock_movements",
            """
            INSERT INTO org.cost_entries (tenant_id, id, facility_id, work_order_id, kind, cost_on, amount, currency, quantity,
                unit_price, part_id, movement_id, created_at)
            SELECT $1, gen_random_uuid(), $2, id, 'Part', '2026-01-01', 1, 'EUR', 1, 1, COALESCE(
                (SELECT part_id FROM org.stock_movements WHERE id = $3),
                (SELECT part_id FROM org.stock_movements WHERE facility_id = $2 LIMIT 1)), $3, now()
            FROM org.work_orders WHERE facility_id = $2 LIMIT 1
            """,
            "fk_cost_entries_stock_movements_tenant_id_facility_id_part_id_"),
        ["issue of a serial number"] = new(
            "org.stock_movements",
            """
            INSERT INTO org.serial_uses (tenant_id, id, facility_id, part_id, serial, issue_id)
            VALUES ($1, gen_random_uuid(), $2, COALESCE((SELECT part_id FROM org.stock_movements WHERE id = $3),
                (SELECT part_id FROM org.stock_movements WHERE facility_id = $2 LIMIT 1)), 'CROSSING', $3)
            """,
            "fk_serial_uses_stock_movements_tenant_id_facility_id_part_id_i"),
        ["store of a source of stock"] = new(
            "org.warehouses",
            """
            INSERT INTO org.stock_sources (tenant_id, id, facility_id, warehouse_id, name, created_at, version)
            VALUES ($1, gen_random_uuid(), $2, $3, 'S', now(), 1)
            """,
            "fk_stock_sources_warehouses_tenant_id_facility_id_warehouse_id"),
        ["rate of a cost"] = new(
            "org.cost_rates",
            """
            INSERT INTO org.cost_entries (tenant_id, id, facility_id, work_order_id, kind, cost_on, amount, currency, minutes,
                unit_price, time_entry_id, rate_id, created_at)
            SELECT $1, gen_random_uuid(), $2, work.id, 'Labour', '2026-01-01', 1, 'EUR', 60, 1, entry.id, $3, now()
            FROM org.time_entries entry JOIN org.work_orders work ON work.id = entry.work_order_id
            WHERE work.facility_id = $2 LIMIT 1
            """,
            "tr_cost_entries_rate_facility", "fk_cost_entries_cost_rates_tenant_id_rate_id"),
        ["job of a cost"] = new(
            "org.vendor_jobs",
            """
            INSERT INTO org.cost_entries (tenant_id, id, facility_id, work_order_id, kind, cost_on, amount, currency, vendor_id,
                vendor_job_id, description, entered_by, created_at)
            SELECT $1, gen_random_uuid(), $2, work_order_id, 'OutsideService', '2026-01-01', 1, 'EUR', vendor_id, $3, 'D',
                gen_random_uuid(), now()
            FROM org.vendor_jobs WHERE facility_id = $2 LIMIT 1
            """,
            "tr_cost_entries_job_facility", "fk_cost_entries_vendor_jobs_tenant_id_vendor_id_vendor_job_id"),
        ["asset of an event"] = new(
            "org.assets",
            """
            INSERT INTO org.asset_events (tenant_id, id, facility_id, asset_id, kind, occurred_on, recorded_by, recorded_at)
            VALUES ($1, gen_random_uuid(), $2, $3, 'Purchase', '2026-01-01', gen_random_uuid(), now())
            """,
            "tr_asset_events_asset_facility", "fk_asset_events_assets_tenant_id_asset_id"),
        ["asset of a transfer"] = new(
            "org.assets",
            """
            INSERT INTO org.asset_transfers (tenant_id, id, asset_id, from_facility_id, to_facility_id, status, reason,
                requested_by, requested_at, version)
            SELECT $1, gen_random_uuid(), $3, $2, id, 'Requested', 'R', gen_random_uuid(), now(), 1
            FROM org.facilities WHERE id <> $2 LIMIT 1
            """,
            "tr_asset_transfers_asset_facility", "fk_asset_transfers_assets_tenant_id_asset_id"),
        ["place of a transfer"] = new(
            "org.locations",
            """
            INSERT INTO org.asset_transfers (tenant_id, id, asset_id, from_facility_id, to_facility_id, status, reason,
                requested_by, requested_at, to_location_id, version)
            SELECT $1, gen_random_uuid(), id, facility_id, $2, 'Requested', 'R', gen_random_uuid(), now(), $3, 1
            FROM org.assets WHERE facility_id <> $2 LIMIT 1
            """,
            "fk_asset_transfers_locations_tenant_id_to_facility_id_to_locat"),
    };

    private const string NewCheckpoint =
        """
        INSERT INTO org.inspection_program_checkpoints (tenant_id, program_id, position, facility_id, asset_id,
            procedure_id, assignee_id)
        SELECT $1, program.id, 2, $2, $3, procedure.id, member.id
        FROM org.inspection_programs program, org.procedures procedure, identity.memberships member
        WHERE program.tenant_id = $1 AND program.facility_id = $2 AND procedure.tenant_id = $1 AND member.tenant_id = $1
        LIMIT 1
        """;

    private sealed record Relation(
        string Table, string Statement, string SiteGuard, string? OrganizationGuard = null, bool IsOfWorker = false)
    {
        /// <summary>Which records of the table the statement can name, when not every one fits.</summary>
        public string Target { get; init; } = "true";
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Names => [.. Relations.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task ARelationStaysInsideItsOrganizationAndItsSite(string name)
    {
        var (table, statement, siteGuard, organizationGuard, isOfWorker) = Relations[name];
        var own = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        await FillAsync(own);
        await FillAsync(other);

        Assert.Null(await TryAsync(own, statement, await TargetAsync(own, table, own.FacilityId, Relations[name].Target), isOfWorker));
        Assert.Equal(
            (PostgresErrorCodes.ForeignKeyViolation, siteGuard),
            await TryAsync(own, statement, await TargetAsync(own, table, await SecondSiteAsync(own), Relations[name].Target), isOfWorker));
        Assert.Equal(
            (PostgresErrorCodes.ForeignKeyViolation, organizationGuard ?? siteGuard),
            await TryAsync(own, statement, await TargetAsync(other, table, other.FacilityId, Relations[name].Target), isOfWorker));
    }

    /// <summary>A policy without a site is for the whole organization.</summary>
    [Fact]
    public async Task APolicyOfTheOrganizationServesEverySite()
    {
        var own = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        await FillAsync(own);
        await FillAsync(other);
        var relation = Relations["policy of a service level"];

        Assert.Null(await TryAsync(own, relation.Statement, await TargetAsync(own, relation.Table, null)));
        Assert.Equal(
            (PostgresErrorCodes.ForeignKeyViolation, relation.OrganizationGuard),
            await TryAsync(own, relation.Statement, await TargetAsync(other, relation.Table, null)));
    }

    /// <summary>A record without a site of its own still stays inside its organization.</summary>
    [Fact]
    public async Task AFileBelongsToAnAssetOfItsOrganization()
    {
        const string File =
            """
            INSERT INTO org.files (tenant_id, id, purpose, asset_id, name, content_type, size, created_by, created_at)
            SELECT $1, gen_random_uuid(), 'Asset', $3, 'N', 'application/pdf', 1, gen_random_uuid(), now()
            FROM org.facilities WHERE id = $2
            """;
        var own = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        await FillAsync(own);
        await FillAsync(other);

        Assert.Null(await TryAsync(own, File, await TargetAsync(own, "org.assets", own.FacilityId)));
        Assert.Equal(
            (PostgresErrorCodes.ForeignKeyViolation, "fk_files_assets_tenant_id_asset_id"),
            await TryAsync(own, File, await TargetAsync(other, "org.assets", other.FacilityId)));
    }

    [Fact]
    public async Task APhotoBelongsToAPartOfItsOrganization()
    {
        const string Photo =
            """
            INSERT INTO org.files (tenant_id, id, purpose, part_id, name, content_type, size, created_by, created_at)
            SELECT $1, gen_random_uuid(), 'Part', $3, 'N', 'image/webp', 1, gen_random_uuid(), now()
            FROM org.facilities WHERE id = $2
            """;
        var own = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        await FillAsync(own);
        await FillAsync(other);

        Assert.Null(await TryAsync(own, Photo, await PartAsync(own)));
        Assert.Equal(
            (PostgresErrorCodes.ForeignKeyViolation, "fk_files_parts_tenant_id_part_id"),
            await TryAsync(own, Photo, await PartAsync(other)));
    }

    private static async Task<Guid> PartAsync(TestOrganization organization) =>
        (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.parts WHERE tenant_id = $1 AND sku = 'part'", organization.Id))!;

    /// <summary>The work keeps its site when its asset moves, and it still goes on (ADR-0018).</summary>
    [Fact]
    public async Task WorkGoesOnAfterItsAssetHasMoved()
    {
        var own = await TestOrganization.CreateAsync(database);
        await FillAsync(own);
        var asset = await TargetAsync(own, "org.assets", own.FacilityId);
        await own.ExecuteAsync(
            "UPDATE org.work_orders SET asset_id = $2 WHERE facility_id = $1", own.FacilityId, asset);
        await own.ExecuteAsync(
            "UPDATE org.assets SET facility_id = $2 WHERE id = $1", asset, await SecondSiteAsync(own));

        Assert.Null(await TryAsync(
            own, "UPDATE org.work_orders SET title = 'N', asset_id = $3 WHERE tenant_id = $1 AND facility_id = $2", asset));
        Assert.Null(await TryAsync(
            own,
            """
            UPDATE org.work_orders SET status = 'Open', postponed_until = NULL
            WHERE tenant_id = $1 AND facility_id = $2 AND asset_id = $3
            """,
            asset));

        // Only a new relation to the asset at its new site is refused.
        Assert.Equal(
            (PostgresErrorCodes.ForeignKeyViolation, "tr_work_orders_asset_facility"),
            await TryAsync(own, NewWork("asset_id"), asset));
    }

    /// <summary>A round copies its program, also when an asset has moved since, and nothing that the program does not name.</summary>
    [Fact]
    public async Task ARoundHasOnlyTheAssetsOfItsProgram()
    {
        const string Copy =
            """
            INSERT INTO org.inspection_round_checkpoints (tenant_id, id, round_id, position, facility_id, asset_id,
                procedure_version_id, assignee_id)
            SELECT $1, gen_random_uuid(), round.id, 2, $2, $3, version.id, member.id
            FROM org.inspection_rounds round, org.procedure_versions version, identity.memberships member
            WHERE round.facility_id = $2 LIMIT 1
            """;
        var unnamed = (PostgresErrorCodes.ForeignKeyViolation, "tr_inspection_round_checkpoints_asset_program");
        var own = await TestOrganization.CreateAsync(database);
        await FillAsync(own);
        var asset = await TargetAsync(own, "org.assets", own.FacilityId);

        Assert.Equal(unnamed, await TryAsync(own, Copy, asset));

        await own.ExecuteAsync(NewCheckpoint, own.Id, own.FacilityId, asset);
        await own.ExecuteAsync("UPDATE org.assets SET facility_id = $2 WHERE id = $1", asset, await SecondSiteAsync(own));

        Assert.Null(await TryAsync(own, Copy, asset));
    }

    private static string NewWork(string column) =>
        $"""
        INSERT INTO org.work_orders (tenant_id, id, year, sequence, is_request, status, facility_id, {column},
            work_type_id, priority, title, description, created_by, created_at, version)
        SELECT $1, gen_random_uuid(), 2026, 2, false, 'Open', $2, $3, id, 'Low', 'N', 'N', gen_random_uuid(), now(), 1
        FROM org.work_types WHERE key = 'inspection'
        """;

    private static string ChangedWork(string column) =>
        $"UPDATE org.work_orders SET {column} = $3 WHERE tenant_id = $1 AND facility_id = $2";

    private static string NewFinding(string column) =>
        $"""
        INSERT INTO org.findings (tenant_id, id, facility_id, {column}, is_critical_question, title, severity, state,
            notices_sent, created_by, created_at, version)
        VALUES ($1, gen_random_uuid(), $2, $3, false, 'N', 'Low', 'Open', 0, gen_random_uuid(), now(), 1)
        """;

    private static string NewFollowUp(string program, string work) =>
        $"""
        INSERT INTO org.cleaning_follow_ups (tenant_id, id, facility_id, program_id, location_id, work_order_id, reports,
            opened_at, reported_at)
        SELECT $1, gen_random_uuid(), $2, {program}, place.id, {work}, 1, now(), now()
        FROM org.locations place WHERE place.facility_id = $2 ORDER BY place.id LIMIT 1
        """;

    private static string NewAsset(string column) =>
        $"""
        INSERT INTO org.assets (tenant_id, id, facility_id, {column}, category_id, code, name, criticality,
            operating_status, is_active, created_at, version)
        SELECT $1, gen_random_uuid(), $2, $3, id, 'N', 'N', 'Low', 'NotTracked', true, now(), 1
        FROM org.asset_categories
        """;

    /// <summary>
    /// Adds a second site, and a target of each kind to it. The seed has none of the policies with a site. Its follow-up of
    /// cleaning goes, because a work serves only one of them.
    /// </summary>
    private static async Task FillAsync(TestOrganization organization)
    {
        await IsolationSeed.FillAsync(organization);
        await organization.ExecuteAsync("DELETE FROM org.cleaning_follow_ups WHERE tenant_id = $1", organization.Id);

        // An inspection makes one case for a batch, so the relations of a case need an inspection without one.
        foreach (var table in new[] { "quality_hold_decisions", "quality_hold_isolations", "quality_holds" })
        {
            await organization.ExecuteAsync($"DELETE FROM org.{table} WHERE tenant_id = $1", organization.Id);
        }

        await organization.ExecuteAsync(
            """
            WITH site AS (
                INSERT INTO org.facilities (tenant_id, id, code, name, time_zone, created_at, version)
                VALUES ($1, gen_random_uuid(), 'SECOND', 'Second', 'UTC', now(), 1) RETURNING id),
            shift AS (
                INSERT INTO org.shifts (tenant_id, id, facility_id, name, start_minute, end_minute, weekdays, is_active,
                    created_at, version)
                SELECT $1, gen_random_uuid(), id, 'S', 480, 960, ARRAY[1], true, now(), 1 FROM site),
            team AS (
                INSERT INTO org.teams (tenant_id, id, facility_id, name, is_active, created_at, version)
                SELECT $1, gen_random_uuid(), id, 'S', true, now(), 1 FROM site),
            location AS (
                INSERT INTO org.locations (tenant_id, id, facility_id, kind, code, name, is_active, created_at, version)
                SELECT $1, gen_random_uuid(), id, 'Area', 'S', 'S', true, now(), 1 FROM site RETURNING id),
            program AS (
                INSERT INTO org.inspection_programs (tenant_id, id, facility_id, name, unit, every, starts_on,
                    local_minute, time_zone, months, skipped_days, window_minutes, is_active, last_on, next_at, created_by,
                    created_at, version)
                SELECT $1, gen_random_uuid(), id, 'S', 'Day', 1, '2099-01-01', 0, 'UTC', '{}', '{}', 60, true, '2098-12-31',
                    '2099-01-01Z', gen_random_uuid(), now(), 1 FROM site RETURNING id),
            cleaning AS (
                INSERT INTO org.cleaning_programs (tenant_id, program_id, facility_id, zone_id, shift, products, equipment)
                SELECT $1, program.id, site.id, location.id, 'S', '{}', '{}' FROM program, site, location),
            asset AS (
                INSERT INTO org.assets (tenant_id, id, facility_id, category_id, code, name, criticality,
                    operating_status, is_active, created_at, version)
                SELECT $1, gen_random_uuid(), site.id, category.id, 'S', 'S', 'Low', 'NotTracked', true, now(), 1
                FROM site, org.asset_categories category WHERE category.tenant_id = $1),
            work AS (
                INSERT INTO org.work_orders (tenant_id, id, year, sequence, is_request, status, facility_id,
                    work_type_id, priority, title, description, created_by, created_at, version)
                SELECT $1, gen_random_uuid(), 2026, 3, false, 'Open', site.id, type.id, 'Low', 'S', 'S',
                    gen_random_uuid(), now(), 1
                FROM site, org.work_types type WHERE type.tenant_id = $1 AND type.key = 'inspection'
                RETURNING id, facility_id),
            control AS (
                INSERT INTO org.last_controls (tenant_id, id, facility_id, work_order_id, procedure_version_id, finished_at,
                    created_at, version)
                SELECT $1, gen_random_uuid(), work.facility_id, work.id, version.id, now(), now(), 1
                FROM work, org.procedure_versions version WHERE version.tenant_id = $1 LIMIT 1),
            inspection AS (
                INSERT INTO org.inspections (tenant_id, id, facility_id, procedure_version_id, assignee_id, status,
                    created_by, created_at, answers_version, version)
                SELECT $1, gen_random_uuid(), site.id, version.id, member.id, 'Open', member.user_id, now(), 1, 1
                FROM site, (SELECT id FROM org.procedure_versions WHERE tenant_id = $1 LIMIT 1) version,
                    (SELECT id, user_id FROM identity.memberships WHERE tenant_id = $1 LIMIT 1) member),
            finding AS (
                INSERT INTO org.findings (tenant_id, id, facility_id, is_critical_question, title, severity, state,
                    notices_sent, created_by, created_at, version)
                SELECT $1, gen_random_uuid(), id, false, 'S', 'Low', 'Open', 0, gen_random_uuid(), now(), 1 FROM site),
            warehouse AS (
                INSERT INTO org.warehouses (tenant_id, id, facility_id, code, name, is_active, created_at, version)
                SELECT $1, gen_random_uuid(), id, 'S', 'S', true, now(), 1 FROM site RETURNING id, facility_id),
            bin AS (
                INSERT INTO org.bins (tenant_id, id, facility_id, warehouse_id, code, is_active, created_at, version)
                SELECT $1, gen_random_uuid(), facility_id, id, 'S', true, now(), 1 FROM warehouse
                RETURNING id, warehouse_id, facility_id),
            balance AS (
                INSERT INTO org.stock_balances (tenant_id, id, part_id, bin_id, warehouse_id, facility_id, on_hand, reserved)
                SELECT $1, gen_random_uuid(), part.id, bin.id, bin.warehouse_id, bin.facility_id, 1, 0
                FROM bin, org.parts part WHERE part.tenant_id = $1 AND part.sku = 'part'
                RETURNING part_id, bin_id, warehouse_id, facility_id),
            movement AS (
                INSERT INTO org.stock_movements (tenant_id, id, part_id, bin_id, warehouse_id, facility_id, kind, quantity,
                    on_hand_after, moved_by, moved_at)
                SELECT $1, gen_random_uuid(), part_id, bin_id, warehouse_id, facility_id, 'Receipt', 1, 1,
                    gen_random_uuid(), now()
                FROM balance),
            link AS (
                INSERT INTO identity.join_links (tenant_id, id, facility_id, role, code_hash, created_at, expires_at,
                    max_uses, uses, version)
                SELECT $1, gen_random_uuid(), id, 'Requester', sha256(gen_random_uuid()::text::bytea), now(), now(),
                    1, 0, 1 FROM site)
            INSERT INTO org.sla_policies (tenant_id, id, facility_id, number, calendar_series_id, targets,
                pausing_reasons, created_at, version)
            SELECT $1, gen_random_uuid(), place.id, 1, calendar.id, '[]', '{}', now(), 1
            FROM (SELECT id FROM site UNION ALL SELECT $2) place, org.work_calendars calendar
            WHERE calendar.tenant_id = $1
            """,
            organization.Id,
            organization.FacilityId);
        await FillPurchasesAsync(organization);
    }

    /// <summary>
    /// Adds an order with a receipt to the second site. At both sites the received line gets a movement of its own, so that
    /// the first movement is free: one movement belongs to one line.
    /// </summary>
    private static async Task FillPurchasesAsync(TestOrganization organization)
    {
        await organization.ExecuteAsync("DELETE FROM org.purchase_queue_categories WHERE tenant_id = $1", organization.Id);
        await organization.ExecuteAsync("DELETE FROM org.purchase_receipt_lines WHERE tenant_id = $1", organization.Id);
        await organization.ExecuteAsync(
            """
            WITH balance AS (SELECT * FROM org.stock_balances WHERE tenant_id = $1),
            moved AS (
                INSERT INTO org.stock_movements (tenant_id, id, part_id, bin_id, warehouse_id, facility_id, kind, quantity,
                    on_hand_after, moved_by, moved_at)
                SELECT $1, gen_random_uuid(), part_id, bin_id, warehouse_id, facility_id, 'Receipt', 1, 1,
                    gen_random_uuid(), now()
                FROM balance),
            stock AS (SELECT * FROM balance WHERE facility_id = $2),
            queue AS (
                INSERT INTO org.purchase_queues (tenant_id, id, facility_id, kind, name, is_active, version)
                VALUES ($1, gen_random_uuid(), $2, 'General', 'S', true, 1)),
            proposal AS (
                INSERT INTO org.stock_proposals (tenant_id, id, part_id, warehouse_id, facility_id, state, quantity, on_hand,
                    reserved, open_orders, target, created_at, version)
                SELECT $1, gen_random_uuid(), part_id, warehouse_id, $2, 'Open', 1, 0, 0, 0, 1, now(), 1 FROM stock),
            purchase AS (
                INSERT INTO org.purchase_orders (tenant_id, id, facility_id, warehouse_id, vendor_id, year, sequence, state,
                    current_version, sent_version, sent_at, created_by, created_at, version)
                SELECT $1, gen_random_uuid(), $2, stock.warehouse_id, vendor.id, 2026, 1, 'Received', 1, 1, now(),
                    gen_random_uuid(), now(), 1
                FROM stock, (SELECT id FROM org.vendors WHERE tenant_id = $1 LIMIT 1) vendor RETURNING id),
            agreed AS (
                INSERT INTO org.purchase_order_versions (tenant_id, order_id, number, currency, delivery_address,
                    invoice_address, net_total, tax_total, gross_total, created_by, created_at)
                SELECT $1, id, 1, 'EUR', 'D', 'I', 1, 0, 1, gen_random_uuid(), now() FROM purchase),
            line AS (
                INSERT INTO org.purchase_order_lines (tenant_id, id, order_id, version_number, position, part_id, sku,
                    part_name, unit, quantity, pack_size, pack_price, discount_percent, tax_percent, carriage, net, tax, gross)
                SELECT $1, gen_random_uuid(), purchase.id, 1, 1, stock.part_id, 'S', 'S', 'Piece', 1, 1, 1, 0, 0, 0, 1, 0, 1
                FROM purchase, stock)
            INSERT INTO org.purchase_receipts (tenant_id, id, facility_id, order_id, version_number, kind, recorded_by,
                recorded_at)
            SELECT $1, gen_random_uuid(), $2, id, 1, 'Receipt', gen_random_uuid(), now() FROM purchase
            """,
            organization.Id,
            await SecondSiteAsync(organization));
        await organization.ExecuteAsync(
            """
            INSERT INTO org.purchase_receipt_lines (tenant_id, id, facility_id, receipt_id, order_id, version_number,
                order_line_id, part_id, movement_id, quantity)
            SELECT $1, gen_random_uuid(), receipt.facility_id, receipt.id, receipt.order_id, 1, line.id, line.part_id,
                (SELECT id FROM org.stock_movements WHERE tenant_id = $1 AND facility_id = receipt.facility_id
                    ORDER BY moved_at DESC LIMIT 1), 1
            FROM org.purchase_receipts receipt
            JOIN org.purchase_order_lines line ON line.tenant_id = $1 AND line.order_id = receipt.order_id
            WHERE receipt.tenant_id = $1
            """,
            organization.Id);
        await organization.ExecuteAsync(
            """
            WITH work AS (
                SELECT work.id, work.facility_id FROM org.work_orders work
                JOIN org.facilities site ON site.tenant_id = work.tenant_id AND site.id = work.facility_id
                WHERE work.tenant_id = $1 AND site.code = 'SECOND' LIMIT 1),
            rate AS (
                INSERT INTO org.cost_rates (tenant_id, id, facility_id, hourly_rate, currency, starts_on, created_by, created_at)
                SELECT $1, gen_random_uuid(), facility_id, 1, 'EUR', '2025-01-01', gen_random_uuid(), now() FROM work),
            covered AS (
                INSERT INTO org.vendor_sites (tenant_id, vendor_id, facility_id)
                SELECT DISTINCT $1::uuid, job.vendor_id, work.facility_id FROM org.vendor_jobs job, work WHERE job.tenant_id = $1),
            job AS (
                INSERT INTO org.vendor_jobs (tenant_id, id, facility_id, work_order_id, vendor_id, contract_id, status,
                    instructions, dispatched_at, submitted_at, closed_at, version)
                SELECT $1, gen_random_uuid(), work.facility_id, work.id, first.vendor_id, first.contract_id, 'Completed', 'I',
                    now(), now(), now(), 1
                FROM work, (SELECT vendor_id, contract_id FROM org.vendor_jobs WHERE tenant_id = $1 LIMIT 1) first)
            INSERT INTO org.cost_entries (tenant_id, id, facility_id, kind, cost_on, amount, currency, description, entered_by,
                created_at)
            SELECT $1, gen_random_uuid(), facility_id, 'Other', '2025-01-01', 1, 'EUR', 'D', gen_random_uuid(), now()
            FROM work, generate_series(1, 2)
            """,
            organization.Id);

        // One of the two costs is in a ledger. The other one is free for a new line.
        await organization.ExecuteAsync(
            """
            INSERT INTO org.ledger_lines (tenant_id, id, facility_id, cost_entry_id, connector_id, quantity, unit, state, attempts,
                sent_by, created_at, version)
            SELECT $1, gen_random_uuid(), cost.facility_id, cost.id, connector.id, 1, 'Service', 'Waiting', 0, gen_random_uuid(),
                now(), 1
            FROM org.cost_entries cost, org.connectors connector
            WHERE cost.tenant_id = $1 AND cost.facility_id = $2 AND connector.tenant_id = $1
            LIMIT 1
            """,
            organization.Id,
            await SecondSiteAsync(organization));
    }

    private static async Task<Guid> SecondSiteAsync(TestOrganization organization) =>
        (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.facilities WHERE tenant_id = $1 AND code = 'SECOND'", organization.Id))!;

    private static async Task<Guid> TargetAsync(
        TestOrganization organization, string table, Guid? site, string condition = "true")
    {
        var place = site is { } id ? $"facility_id = '{id}'" : "facility_id IS NULL";
        return (Guid)(await organization.ExecuteAsync(
            $"SELECT id FROM {table} WHERE tenant_id = $1 AND {place} AND {condition}", organization.Id))!;
    }

    /// <summary>
    /// Runs the statement with the role that writes such records and takes it back, so that no attempt meets the record of another one.
    /// The answer is the error of the database and the rule behind it, if there is one.
    /// </summary>
    private async Task<(string State, string? Rule)?> TryAsync(
        TestOrganization organization, string statement, Guid target, bool isOfWorker = false)
    {
        var person = (Guid)(await organization.ExecuteAsync(
            "SELECT user_id FROM identity.memberships WHERE tenant_id = $1", organization.Id))!;
        await using var connection = await DatabaseFixture.OpenAsync(
            isOfWorker ? database.WorkerConnection : database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using (var choose = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true), set_config('app.user_id', $2, true)", connection, transaction))
        {
            choose.Parameters.AddWithValue(organization.Id.ToString());
            choose.Parameters.AddWithValue(person.ToString());
            await choose.ExecuteNonQueryAsync(Token);
        }

        await using var command = new NpgsqlCommand(statement, connection, transaction);
        command.Parameters.AddWithValue(organization.Id);
        command.Parameters.AddWithValue(organization.FacilityId);
        command.Parameters.AddWithValue(target);
        try
        {
            Assert.Equal(1, await command.ExecuteNonQueryAsync(Token));
            await transaction.RollbackAsync(Token);
            return null;
        }
        catch (PostgresException refused)
        {
            return (refused.SqlState, refused.ConstraintName);
        }
    }
}
