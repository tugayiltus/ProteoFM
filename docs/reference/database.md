# Database

Created by `tools/reference.sh`. Do not edit it by hand. The notes come from `database-notes.json`.

All times are UTC. `version` counts changes and refuses an edit that is based on an old one. Forced row-level security limits every table to one organization or one person (ADR-0003). The tables belong to the role `proteofm_owner`, which only the migrator uses.

## Relationships

```mermaid
erDiagram
  identity_auth_providers ||--o{ identity_auth_provider_domains : ""
  platform_tenants ||--o{ identity_auth_providers : ""
  identity_auth_providers ||--o{ identity_external_identities : ""
  identity_memberships ||--o{ identity_external_identities : ""
  identity_auth_providers ||--o{ identity_identity_link_requests : ""
  org_facilities ||--o{ identity_invitation_grants : ""
  identity_invitations ||--o{ identity_invitation_grants : ""
  identity_memberships ||--o{ identity_invitations : ""
  platform_tenants ||--o{ identity_invitations : ""
  org_vendors ||--o{ identity_invitations : ""
  org_facilities ||--o{ identity_join_links : ""
  platform_tenants ||--o{ identity_join_links : ""
  identity_join_links ||--o{ identity_join_proofs : ""
  org_facilities ||--o{ identity_join_requests : ""
  identity_join_links ||--o{ identity_join_requests : ""
  identity_users ||--o{ identity_join_requests : ""
  platform_tenants ||--o{ identity_memberships : ""
  identity_users ||--o{ identity_memberships : ""
  org_vendors ||--o{ identity_memberships : ""
  platform_tenants ||--o{ identity_onboarding_attempts : ""
  identity_users ||--o{ identity_onboarding_attempts : ""
  identity_users ||--o{ identity_onboarding_sessions : ""
  identity_memberships ||--o{ identity_personal_data_requests : ""
  identity_join_links ||--o{ identity_phone_codes : ""
  platform_tenants ||--o{ identity_phone_codes : ""
  org_facilities ||--o{ identity_role_assignments : ""
  identity_memberships ||--o{ identity_role_assignments : ""
  org_facilities ||--o{ identity_role_profile_grants : ""
  identity_memberships ||--o{ identity_role_profile_grants : ""
  identity_role_profiles ||--o{ identity_role_profile_grants : ""
  platform_tenants ||--o{ identity_role_profiles : ""
  platform_tenants ||--o{ identity_sample_sets : ""
  identity_auth_providers ||--o{ identity_sessions : ""
  identity_memberships ||--o{ identity_sessions : ""
  platform_tenants ||--o{ identity_trial_periods : ""
  identity_users ||--o{ identity_user_claims : ""
  identity_users ||--o{ identity_user_logins : ""
  identity_users ||--o{ identity_user_tokens : ""
  identity_memberships ||--o{ org_absences : ""
  org_inspections ||--o{ org_analysis_runs : ""
  org_meters ||--o{ org_analysis_runs : ""
  platform_tenants ||--o{ org_analysis_runs : ""
  org_annual_budget_versions ||--o{ org_annual_budget_lines : ""
  org_facilities ||--o{ org_annual_budget_lines : ""
  platform_tenants ||--o{ org_annual_budget_lines : ""
  org_annual_budgets ||--o{ org_annual_budget_versions : ""
  platform_tenants ||--o{ org_annual_budget_versions : ""
  platform_tenants ||--o{ org_annual_budgets : ""
  org_asset_categories ||--o{ org_asset_attribute_definitions : ""
  org_assets ||--o{ org_asset_attribute_values : ""
  org_asset_attribute_definitions ||--o{ org_asset_attribute_values : ""
  identity_sample_sets ||--o{ org_asset_categories : ""
  platform_tenants ||--o{ org_asset_categories : ""
  org_asset_transfers ||--o{ org_asset_events : ""
  org_assets ||--o{ org_asset_events : ""
  org_facilities ||--o{ org_asset_events : ""
  platform_tenants ||--o{ org_asset_events : ""
  org_vendors ||--o{ org_asset_events : ""
  org_assets ||--o{ org_asset_labels : ""
  org_assets ||--o{ org_asset_risk_checks : ""
  platform_tenants ||--o{ org_asset_risk_checks : ""
  org_assets ||--o{ org_asset_risks : ""
  platform_tenants ||--o{ org_asset_risks : ""
  org_assets ||--o{ org_asset_transfers : ""
  org_facilities ||--o{ org_asset_transfers : ""
  org_locations ||--o{ org_asset_transfers : ""
  platform_tenants ||--o{ org_asset_transfers : ""
  org_asset_categories ||--o{ org_assets : ""
  org_assets ||--o{ org_assets : ""
  org_departments ||--o{ org_assets : ""
  org_facilities ||--o{ org_assets : ""
  org_locations ||--o{ org_assets : ""
  identity_memberships ||--o{ org_assets : ""
  identity_sample_sets ||--o{ org_assets : ""
  org_work_orders ||--o{ org_assignment_checks : ""
  org_facilities ||--o{ org_assignment_policies : ""
  platform_tenants ||--o{ org_assistance_settings : ""
  platform_tenants ||--o{ org_automation_rules : ""
  org_automation_rules ||--o{ org_automation_versions : ""
  platform_tenants ||--o{ org_bins : ""
  org_warehouses ||--o{ org_bins : ""
  identity_memberships ||--o{ org_bookings : ""
  org_shifts ||--o{ org_bookings : ""
  org_work_orders ||--o{ org_bookings : ""
  org_budgets ||--o{ org_budget_versions : ""
  platform_tenants ||--o{ org_budget_versions : ""
  org_departments ||--o{ org_budgets : ""
  org_facilities ||--o{ org_budgets : ""
  platform_tenants ||--o{ org_budgets : ""
  org_assets ||--o{ org_calibrations : ""
  org_findings ||--o{ org_calibrations : ""
  platform_tenants ||--o{ org_calibrations : ""
  org_certificates ||--o{ org_certificate_versions : ""
  org_files ||--o{ org_certificate_versions : ""
  platform_tenants ||--o{ org_certificate_versions : ""
  org_assets ||--o{ org_certificates : ""
  platform_tenants ||--o{ org_certificates : ""
  org_channels ||--o{ org_channel_choices : ""
  org_channels ||--o{ org_channel_outages : ""
  org_meters ||--o{ org_channels : ""
  org_cleaning_rounds ||--o{ org_cleaning_checks : ""
  platform_tenants ||--o{ org_cleaning_checks : ""
  org_inspection_round_checkpoints ||--o{ org_cleaning_confirmations : ""
  platform_tenants ||--o{ org_cleaning_confirmations : ""
  org_cleaning_programs ||--o{ org_cleaning_follow_ups : ""
  org_locations ||--o{ org_cleaning_follow_ups : ""
  platform_tenants ||--o{ org_cleaning_follow_ups : ""
  org_work_orders ||--o{ org_cleaning_follow_ups : ""
  org_inspection_programs ||--o{ org_cleaning_programs : ""
  org_locations ||--o{ org_cleaning_programs : ""
  platform_tenants ||--o{ org_cleaning_programs : ""
  org_cleaning_rounds ||--o{ org_cleaning_rounds : ""
  org_inspection_rounds ||--o{ org_cleaning_rounds : ""
  org_locations ||--o{ org_cleaning_rounds : ""
  platform_tenants ||--o{ org_cleaning_rounds : ""
  platform_tenants ||--o{ org_closure_codes : ""
  org_compliance_documents ||--o{ org_compliance_documents : ""
  org_inspections ||--o{ org_compliance_documents : ""
  platform_tenants ||--o{ org_compliance_documents : ""
  org_work_orders ||--o{ org_compliance_documents : ""
  org_channels ||--o{ org_condition_pilots : ""
  platform_tenants ||--o{ org_condition_pilots : ""
  platform_tenants ||--o{ org_connectors : ""
  org_assets ||--o{ org_control_plans : ""
  identity_memberships ||--o{ org_control_plans : ""
  platform_tenants ||--o{ org_control_plans : ""
  org_control_plans ||--o{ org_control_records : ""
  identity_memberships ||--o{ org_control_records : ""
  platform_tenants ||--o{ org_control_records : ""
  org_conversations ||--o{ org_conversation_receipts : ""
  platform_tenants ||--o{ org_conversation_receipts : ""
  org_departments ||--o{ org_conversations : ""
  identity_memberships ||--o{ org_conversations : ""
  platform_tenants ||--o{ org_conversations : ""
  org_assets ||--o{ org_cost_entries : ""
  org_cost_entries ||--o{ org_cost_entries : ""
  org_cost_rates ||--o{ org_cost_entries : ""
  org_departments ||--o{ org_cost_entries : ""
  org_facilities ||--o{ org_cost_entries : ""
  org_stock_movements ||--o{ org_cost_entries : ""
  platform_tenants ||--o{ org_cost_entries : ""
  org_time_entries ||--o{ org_cost_entries : ""
  org_vendor_jobs ||--o{ org_cost_entries : ""
  org_vendors ||--o{ org_cost_entries : ""
  org_work_orders ||--o{ org_cost_entries : ""
  org_facilities ||--o{ org_cost_rates : ""
  identity_memberships ||--o{ org_cost_rates : ""
  org_skills ||--o{ org_cost_rates : ""
  platform_tenants ||--o{ org_cost_rates : ""
  platform_tenants ||--o{ org_dashboards : ""
  org_connectors ||--o{ org_dataset_snapshots : ""
  platform_tenants ||--o{ org_dataset_snapshots : ""
  org_connectors ||--o{ org_deliveries : ""
  org_departments ||--o{ org_department_members : ""
  identity_memberships ||--o{ org_department_members : ""
  org_departments ||--o{ org_departments : ""
  identity_memberships ||--o{ org_departments : ""
  platform_tenants ||--o{ org_departments : ""
  org_downtimes ||--o{ org_downtime_corrections : ""
  org_failure_modes ||--o{ org_downtime_corrections : ""
  platform_tenants ||--o{ org_downtime_corrections : ""
  org_work_orders ||--o{ org_downtime_corrections : ""
  org_assets ||--o{ org_downtimes : ""
  org_failure_modes ||--o{ org_downtimes : ""
  platform_tenants ||--o{ org_downtimes : ""
  org_work_orders ||--o{ org_downtimes : ""
  org_environment_documents ||--o{ org_environment_breaches : ""
  org_environment_obligations ||--o{ org_environment_breaches : ""
  org_environment_periods ||--o{ org_environment_breaches : ""
  org_findings ||--o{ org_environment_breaches : ""
  platform_tenants ||--o{ org_environment_breaches : ""
  org_environment_documents ||--o{ org_environment_documents : ""
  org_environment_obligations ||--o{ org_environment_documents : ""
  org_files ||--o{ org_environment_documents : ""
  platform_tenants ||--o{ org_environment_documents : ""
  org_facilities ||--o{ org_environment_obligations : ""
  identity_memberships ||--o{ org_environment_obligations : ""
  org_procedures ||--o{ org_environment_obligations : ""
  org_teams ||--o{ org_environment_obligations : ""
  platform_tenants ||--o{ org_environment_obligations : ""
  org_environment_obligations ||--o{ org_environment_periods : ""
  org_environment_thresholds ||--o{ org_environment_periods : ""
  platform_tenants ||--o{ org_environment_periods : ""
  org_environment_obligations ||--o{ org_environment_thresholds : ""
  platform_tenants ||--o{ org_environment_thresholds : ""
  org_facilities ||--o{ org_escalation_rule_sets : ""
  platform_tenants ||--o{ org_escalation_rule_sets : ""
  org_sla_periods ||--o{ org_escalations : ""
  platform_tenants ||--o{ org_escalations : ""
  org_work_orders ||--o{ org_escalations : ""
  identity_sample_sets ||--o{ org_facilities : ""
  platform_tenants ||--o{ org_facilities : ""
  org_asset_categories ||--o{ org_failure_analyses : ""
  org_assets ||--o{ org_failure_analyses : ""
  org_failure_modes ||--o{ org_failure_analyses : ""
  platform_tenants ||--o{ org_failure_analyses : ""
  org_failure_analyses ||--o{ org_failure_analysis_changes : ""
  platform_tenants ||--o{ org_failure_analysis_changes : ""
  platform_tenants ||--o{ org_failure_modes : ""
  org_field_rule_versions ||--o{ org_field_proofs : ""
  org_files ||--o{ org_field_proofs : ""
  platform_tenants ||--o{ org_field_proofs : ""
  org_work_orders ||--o{ org_field_proofs : ""
  org_field_rule_versions ||--o{ org_field_rule_releases : ""
  platform_tenants ||--o{ org_field_rule_releases : ""
  org_work_orders ||--o{ org_field_rule_releases : ""
  platform_tenants ||--o{ org_field_rule_sets : ""
  org_work_types ||--o{ org_field_rule_sets : ""
  platform_tenants ||--o{ org_field_rule_versions : ""
  org_work_types ||--o{ org_field_rule_versions : ""
  platform_tenants ||--o{ org_file_deletions : ""
  org_assets ||--o{ org_files : ""
  org_facilities ||--o{ org_files : ""
  org_locations ||--o{ org_files : ""
  org_messages ||--o{ org_files : ""
  org_parts ||--o{ org_files : ""
  platform_tenants ||--o{ org_files : ""
  org_work_orders ||--o{ org_files : ""
  org_findings ||--o{ org_finding_corrections : ""
  platform_tenants ||--o{ org_finding_corrections : ""
  platform_tenants ||--o{ org_finding_rules : ""
  org_finding_corrections ||--o{ org_finding_verifications : ""
  platform_tenants ||--o{ org_finding_verifications : ""
  org_assets ||--o{ org_findings : ""
  org_facilities ||--o{ org_findings : ""
  org_inspections ||--o{ org_findings : ""
  org_locations ||--o{ org_findings : ""
  identity_memberships ||--o{ org_findings : ""
  platform_tenants ||--o{ org_findings : ""
  org_work_orders ||--o{ org_findings : ""
  org_facilities ||--o{ org_guest_links : ""
  org_locations ||--o{ org_guest_links : ""
  platform_tenants ||--o{ org_guest_links : ""
  org_guest_links ||--o{ org_guest_requests : ""
  org_work_orders ||--o{ org_guest_requests : ""
  org_procedures ||--o{ org_hold_rules : ""
  platform_tenants ||--o{ org_hold_rules : ""
  org_facilities ||--o{ org_import_batches : ""
  identity_memberships ||--o{ org_import_batches : ""
  platform_tenants ||--o{ org_import_batches : ""
  org_import_batches ||--o{ org_import_rows : ""
  platform_tenants ||--o{ org_import_rows : ""
  org_connectors ||--o{ org_inbox_events : ""
  org_facilities ||--o{ org_inbox_events : ""
  org_purchase_orders ||--o{ org_inbox_events : ""
  org_inspections ||--o{ org_inspection_answers : ""
  platform_tenants ||--o{ org_inspection_answers : ""
  org_files ||--o{ org_inspection_evidence : ""
  org_inspection_evidence ||--o{ org_inspection_evidence : ""
  org_inspections ||--o{ org_inspection_evidence : ""
  platform_tenants ||--o{ org_inspection_evidence : ""
  org_assets ||--o{ org_inspection_program_checkpoints : ""
  org_inspection_programs ||--o{ org_inspection_program_checkpoints : ""
  org_locations ||--o{ org_inspection_program_checkpoints : ""
  identity_memberships ||--o{ org_inspection_program_checkpoints : ""
  org_procedures ||--o{ org_inspection_program_checkpoints : ""
  platform_tenants ||--o{ org_inspection_program_checkpoints : ""
  org_facilities ||--o{ org_inspection_programs : ""
  org_teams ||--o{ org_inspection_programs : ""
  platform_tenants ||--o{ org_inspection_programs : ""
  org_inspections ||--o{ org_inspection_reviews : ""
  platform_tenants ||--o{ org_inspection_reviews : ""
  org_assets ||--o{ org_inspection_round_checkpoints : ""
  org_inspection_rounds ||--o{ org_inspection_round_checkpoints : ""
  org_locations ||--o{ org_inspection_round_checkpoints : ""
  identity_memberships ||--o{ org_inspection_round_checkpoints : ""
  org_procedure_versions ||--o{ org_inspection_round_checkpoints : ""
  platform_tenants ||--o{ org_inspection_round_checkpoints : ""
  org_inspection_programs ||--o{ org_inspection_rounds : ""
  org_teams ||--o{ org_inspection_rounds : ""
  platform_tenants ||--o{ org_inspection_rounds : ""
  org_assets ||--o{ org_inspections : ""
  org_environment_periods ||--o{ org_inspections : ""
  org_facilities ||--o{ org_inspections : ""
  org_inspection_round_checkpoints ||--o{ org_inspections : ""
  org_last_controls ||--o{ org_inspections : ""
  org_locations ||--o{ org_inspections : ""
  identity_memberships ||--o{ org_inspections : ""
  org_procedure_versions ||--o{ org_inspections : ""
  platform_tenants ||--o{ org_inspections : ""
  org_work_orders ||--o{ org_inspections : ""
  org_maintenance_plans ||--o{ org_interval_proposals : ""
  platform_tenants ||--o{ org_interval_proposals : ""
  org_facilities ||--o{ org_last_controls : ""
  org_last_controls ||--o{ org_last_controls : ""
  org_procedure_versions ||--o{ org_last_controls : ""
  platform_tenants ||--o{ org_last_controls : ""
  org_work_orders ||--o{ org_last_controls : ""
  org_absences ||--o{ org_leave_requests : ""
  identity_memberships ||--o{ org_leave_requests : ""
  org_connectors ||--o{ org_ledger_lines : ""
  org_cost_entries ||--o{ org_ledger_lines : ""
  org_facilities ||--o{ org_ledger_lines : ""
  org_ledger_lines ||--o{ org_ledger_lines : ""
  platform_tenants ||--o{ org_ledger_lines : ""
  org_facilities ||--o{ org_location_labels : ""
  org_locations ||--o{ org_location_labels : ""
  org_facilities ||--o{ org_locations : ""
  org_locations ||--o{ org_locations : ""
  identity_sample_sets ||--o{ org_locations : ""
  org_downtimes ||--o{ org_machine_alarms : ""
  org_machine_codes ||--o{ org_machine_alarms : ""
  org_machine_devices ||--o{ org_machine_alarms : ""
  org_work_orders ||--o{ org_machine_alarms : ""
  org_request_categories ||--o{ org_machine_codes : ""
  platform_tenants ||--o{ org_machine_codes : ""
  org_work_types ||--o{ org_machine_codes : ""
  org_assets ||--o{ org_machine_devices : ""
  org_connectors ||--o{ org_machine_events : ""
  org_machine_alarms ||--o{ org_machine_events : ""
  org_machine_codes ||--o{ org_machine_events : ""
  org_machine_devices ||--o{ org_machine_events : ""
  org_maintenance_occurrences ||--o{ org_maintenance_moves : ""
  platform_tenants ||--o{ org_maintenance_moves : ""
  org_maintenance_plan_revisions ||--o{ org_maintenance_occurrences : ""
  org_maintenance_plans ||--o{ org_maintenance_occurrences : ""
  platform_tenants ||--o{ org_maintenance_occurrences : ""
  org_work_orders ||--o{ org_maintenance_occurrences : ""
  org_departments ||--o{ org_maintenance_plan_revisions : ""
  org_maintenance_plans ||--o{ org_maintenance_plan_revisions : ""
  identity_memberships ||--o{ org_maintenance_plan_revisions : ""
  org_procedures ||--o{ org_maintenance_plan_revisions : ""
  org_request_categories ||--o{ org_maintenance_plan_revisions : ""
  org_teams ||--o{ org_maintenance_plan_revisions : ""
  platform_tenants ||--o{ org_maintenance_plan_revisions : ""
  org_work_types ||--o{ org_maintenance_plan_revisions : ""
  org_assets ||--o{ org_maintenance_plans : ""
  platform_tenants ||--o{ org_maintenance_plans : ""
  org_assets ||--o{ org_manual_suggestions : ""
  org_manuals ||--o{ org_manual_suggestions : ""
  org_procedures ||--o{ org_manual_suggestions : ""
  platform_tenants ||--o{ org_manual_suggestions : ""
  org_files ||--o{ org_manuals : ""
  org_manuals ||--o{ org_manuals : ""
  platform_tenants ||--o{ org_manuals : ""
  org_measurement_limits ||--o{ org_measurement_alarms : ""
  org_meter_readings ||--o{ org_measurement_alarms : ""
  org_meters ||--o{ org_measurement_alarms : ""
  org_work_orders ||--o{ org_measurement_alarms : ""
  org_assets ||--o{ org_measurement_definitions : ""
  org_meters ||--o{ org_measurement_definitions : ""
  org_meters ||--o{ org_measurement_limits : ""
  org_meter_readings ||--o{ org_measurement_reviews : ""
  org_conversations ||--o{ org_messages : ""
  platform_tenants ||--o{ org_messages : ""
  org_work_orders ||--o{ org_messages : ""
  org_meter_readings ||--o{ org_meter_crossings : ""
  org_meter_rules ||--o{ org_meter_crossings : ""
  org_work_orders ||--o{ org_meter_crossings : ""
  org_meters ||--o{ org_meter_reading_tasks : ""
  org_work_orders ||--o{ org_meter_reading_tasks : ""
  org_assets ||--o{ org_meter_readings : ""
  org_meter_readings ||--o{ org_meter_readings : ""
  org_meters ||--o{ org_meter_readings : ""
  org_work_orders ||--o{ org_meter_readings : ""
  org_meters ||--o{ org_meter_rules : ""
  org_request_categories ||--o{ org_meter_rules : ""
  org_teams ||--o{ org_meter_rules : ""
  org_work_types ||--o{ org_meter_rules : ""
  org_assets ||--o{ org_meters : ""
  org_locations ||--o{ org_meters : ""
  org_teams ||--o{ org_meters : ""
  platform_tenants ||--o{ org_meters : ""
  org_work_types ||--o{ org_meters : ""
  platform_tenants ||--o{ org_notification_preferences : ""
  org_certificates ||--o{ org_notifications : ""
  org_cleaning_rounds ||--o{ org_notifications : ""
  org_control_plans ||--o{ org_notifications : ""
  org_conversations ||--o{ org_notifications : ""
  org_environment_obligations ||--o{ org_notifications : ""
  org_findings ||--o{ org_notifications : ""
  org_leave_requests ||--o{ org_notifications : ""
  org_patrol_rounds ||--o{ org_notifications : ""
  org_security_incidents ||--o{ org_notifications : ""
  org_stock_proposals ||--o{ org_notifications : ""
  platform_tenants ||--o{ org_notifications : ""
  org_vendors ||--o{ org_notifications : ""
  org_work_orders ||--o{ org_notifications : ""
  org_outside_people ||--o{ org_outside_availabilities : ""
  org_outside_people ||--o{ org_outside_certificates : ""
  org_skills ||--o{ org_outside_certificates : ""
  identity_memberships ||--o{ org_outside_people : ""
  org_assets ||--o{ org_part_assets : ""
  org_parts ||--o{ org_part_assets : ""
  platform_tenants ||--o{ org_part_assets : ""
  org_parts ||--o{ org_part_equivalents : ""
  platform_tenants ||--o{ org_part_equivalents : ""
  org_parts ||--o{ org_part_needs : ""
  platform_tenants ||--o{ org_part_needs : ""
  org_work_orders ||--o{ org_part_needs : ""
  platform_tenants ||--o{ org_parts : ""
  org_inspection_round_checkpoints ||--o{ org_patrol_misses : ""
  platform_tenants ||--o{ org_patrol_misses : ""
  org_inspection_programs ||--o{ org_patrol_programs : ""
  platform_tenants ||--o{ org_patrol_programs : ""
  org_inspection_rounds ||--o{ org_patrol_rounds : ""
  platform_tenants ||--o{ org_patrol_rounds : ""
  org_inspection_round_checkpoints ||--o{ org_patrol_visits : ""
  platform_tenants ||--o{ org_patrol_visits : ""
  org_assets ||--o{ org_place_centers : ""
  org_facilities ||--o{ org_place_centers : ""
  platform_tenants ||--o{ org_place_centers : ""
  org_field_rule_versions ||--o{ org_place_checks : ""
  platform_tenants ||--o{ org_place_checks : ""
  org_work_orders ||--o{ org_place_checks : ""
  platform_tenants ||--o{ org_presences : ""
  org_files ||--o{ org_procedure_files : ""
  org_procedures ||--o{ org_procedure_files : ""
  platform_tenants ||--o{ org_procedure_files : ""
  org_manuals ||--o{ org_procedure_sources : ""
  org_procedures ||--o{ org_procedure_sources : ""
  platform_tenants ||--o{ org_procedure_sources : ""
  org_procedure_files ||--o{ org_procedure_version_files : ""
  org_procedure_versions ||--o{ org_procedure_version_files : ""
  platform_tenants ||--o{ org_procedure_version_files : ""
  org_procedures ||--o{ org_procedure_versions : ""
  platform_tenants ||--o{ org_procedure_versions : ""
  org_asset_categories ||--o{ org_procedures : ""
  platform_tenants ||--o{ org_procedures : ""
  org_work_types ||--o{ org_procedures : ""
  org_assets ||--o{ org_production_records : ""
  platform_tenants ||--o{ org_production_records : ""
  platform_tenants ||--o{ org_purchase_order_counters : ""
  org_parts ||--o{ org_purchase_order_lines : ""
  org_purchase_order_versions ||--o{ org_purchase_order_lines : ""
  org_purchase_requests ||--o{ org_purchase_order_lines : ""
  org_quote_lines ||--o{ org_purchase_order_lines : ""
  platform_tenants ||--o{ org_purchase_order_lines : ""
  org_purchase_order_versions ||--o{ org_purchase_order_updates : ""
  org_purchase_orders ||--o{ org_purchase_order_updates : ""
  platform_tenants ||--o{ org_purchase_order_updates : ""
  org_purchase_orders ||--o{ org_purchase_order_versions : ""
  platform_tenants ||--o{ org_purchase_order_versions : ""
  org_facilities ||--o{ org_purchase_orders : ""
  org_purchase_queues ||--o{ org_purchase_orders : ""
  platform_tenants ||--o{ org_purchase_orders : ""
  org_vendors ||--o{ org_purchase_orders : ""
  org_warehouses ||--o{ org_purchase_orders : ""
  org_facilities ||--o{ org_purchase_queue_categories : ""
  org_purchase_queues ||--o{ org_purchase_queue_categories : ""
  org_request_categories ||--o{ org_purchase_queue_categories : ""
  platform_tenants ||--o{ org_purchase_queue_categories : ""
  identity_memberships ||--o{ org_purchase_queue_members : ""
  org_purchase_queues ||--o{ org_purchase_queue_members : ""
  platform_tenants ||--o{ org_purchase_queue_members : ""
  org_facilities ||--o{ org_purchase_queues : ""
  platform_tenants ||--o{ org_purchase_queues : ""
  org_purchase_order_lines ||--o{ org_purchase_receipt_lines : ""
  org_purchase_receipt_lines ||--o{ org_purchase_receipt_lines : ""
  org_purchase_receipts ||--o{ org_purchase_receipt_lines : ""
  org_stock_movements ||--o{ org_purchase_receipt_lines : ""
  platform_tenants ||--o{ org_purchase_receipt_lines : ""
  org_purchase_order_versions ||--o{ org_purchase_receipts : ""
  org_purchase_orders ||--o{ org_purchase_receipts : ""
  org_purchase_receipts ||--o{ org_purchase_receipts : ""
  platform_tenants ||--o{ org_purchase_receipts : ""
  org_facilities ||--o{ org_purchase_requests : ""
  org_parts ||--o{ org_purchase_requests : ""
  org_purchase_orders ||--o{ org_purchase_requests : ""
  org_purchase_queues ||--o{ org_purchase_requests : ""
  org_stock_proposals ||--o{ org_purchase_requests : ""
  platform_tenants ||--o{ org_purchase_requests : ""
  org_vendors ||--o{ org_purchase_requests : ""
  org_warehouses ||--o{ org_purchase_requests : ""
  org_work_orders ||--o{ org_purchase_requests : ""
  org_files ||--o{ org_qualifications : ""
  identity_memberships ||--o{ org_qualifications : ""
  org_skills ||--o{ org_qualifications : ""
  org_quality_holds ||--o{ org_quality_hold_decisions : ""
  platform_tenants ||--o{ org_quality_hold_decisions : ""
  org_quality_holds ||--o{ org_quality_hold_isolations : ""
  platform_tenants ||--o{ org_quality_hold_isolations : ""
  org_inspections ||--o{ org_quality_holds : ""
  platform_tenants ||--o{ org_quality_holds : ""
  org_work_orders ||--o{ org_quality_holds : ""
  org_parts ||--o{ org_quick_parts : ""
  org_quote_lines ||--o{ org_quick_parts : ""
  platform_tenants ||--o{ org_quick_parts : ""
  org_vendors ||--o{ org_quick_parts : ""
  org_warehouses ||--o{ org_quick_parts : ""
  org_parts ||--o{ org_quote_lines : ""
  org_supplier_offers ||--o{ org_quote_lines : ""
  platform_tenants ||--o{ org_quote_lines : ""
  org_report_schedules ||--o{ org_report_runs : ""
  platform_tenants ||--o{ org_report_runs : ""
  org_facilities ||--o{ org_report_schedules : ""
  platform_tenants ||--o{ org_report_schedules : ""
  org_request_definition_versions ||--o{ org_request_answer_sets : ""
  org_work_orders ||--o{ org_request_answer_sets : ""
  identity_memberships ||--o{ org_request_approval_steps : ""
  org_work_orders ||--o{ org_request_approval_steps : ""
  org_request_categories ||--o{ org_request_categories : ""
  platform_tenants ||--o{ org_request_categories : ""
  org_request_categories ||--o{ org_request_category_teams : ""
  org_teams ||--o{ org_request_category_teams : ""
  org_request_definitions ||--o{ org_request_definition_versions : ""
  org_request_categories ||--o{ org_request_definitions : ""
  platform_tenants ||--o{ org_request_definitions : ""
  org_request_routing_rule_versions ||--o{ org_request_routes : ""
  org_work_orders ||--o{ org_request_routes : ""
  platform_tenants ||--o{ org_request_routing_rule_versions : ""
  platform_tenants ||--o{ org_request_routings : ""
  org_result_links ||--o{ org_result_link_openings : ""
  platform_tenants ||--o{ org_result_link_openings : ""
  org_inspections ||--o{ org_result_links : ""
  platform_tenants ||--o{ org_result_links : ""
  org_automation_versions ||--o{ org_rule_runs : ""
  org_work_orders ||--o{ org_rule_runs : ""
  org_channels ||--o{ org_sample_sums : ""
  org_channels ||--o{ org_samples : ""
  platform_tenants ||--o{ org_saved_filters : ""
  org_security_handovers ||--o{ org_security_handover_incidents : ""
  org_security_incidents ||--o{ org_security_handover_incidents : ""
  platform_tenants ||--o{ org_security_handover_incidents : ""
  org_facilities ||--o{ org_security_handovers : ""
  platform_tenants ||--o{ org_security_handovers : ""
  org_security_incidents ||--o{ org_security_incident_entries : ""
  platform_tenants ||--o{ org_security_incident_entries : ""
  org_files ||--o{ org_security_incident_files : ""
  org_security_incidents ||--o{ org_security_incident_files : ""
  platform_tenants ||--o{ org_security_incident_files : ""
  org_security_incidents ||--o{ org_security_incident_notices : ""
  platform_tenants ||--o{ org_security_incident_notices : ""
  org_facilities ||--o{ org_security_incidents : ""
  org_locations ||--o{ org_security_incidents : ""
  platform_tenants ||--o{ org_security_incidents : ""
  org_facilities ||--o{ org_security_visitors : ""
  platform_tenants ||--o{ org_security_visitors : ""
  org_stock_movements ||--o{ org_serial_uses : ""
  platform_tenants ||--o{ org_serial_uses : ""
  org_departments ||--o{ org_service_calls : ""
  org_work_orders ||--o{ org_service_calls : ""
  identity_memberships ||--o{ org_service_zone_members : ""
  org_service_zones ||--o{ org_service_zone_members : ""
  org_facilities ||--o{ org_service_zone_places : ""
  org_locations ||--o{ org_service_zone_places : ""
  org_service_zones ||--o{ org_service_zone_places : ""
  platform_tenants ||--o{ org_service_zones : ""
  identity_memberships ||--o{ org_sharing_looks : ""
  org_sharing_sessions ||--o{ org_sharing_looks : ""
  org_sharing_sessions ||--o{ org_sharing_points : ""
  platform_tenants ||--o{ org_sharing_policies : ""
  org_facilities ||--o{ org_sharing_sessions : ""
  identity_memberships ||--o{ org_sharing_sessions : ""
  org_sharing_policies ||--o{ org_sharing_sessions : ""
  org_shifts ||--o{ org_sharing_sessions : ""
  platform_tenants ||--o{ org_sharing_sessions : ""
  org_bookings ||--o{ org_shift_handovers : ""
  identity_memberships ||--o{ org_shift_handovers : ""
  org_work_orders ||--o{ org_shift_handovers : ""
  identity_memberships ||--o{ org_shift_members : ""
  org_shifts ||--o{ org_shift_members : ""
  org_facilities ||--o{ org_shifts : ""
  platform_tenants ||--o{ org_shifts : ""
  platform_tenants ||--o{ org_skills : ""
  org_parts ||--o{ org_sku_reviews : ""
  platform_tenants ||--o{ org_sku_reviews : ""
  org_vendors ||--o{ org_sku_reviews : ""
  org_sla_policies ||--o{ org_sla_periods : ""
  platform_tenants ||--o{ org_sla_periods : ""
  org_work_calendars ||--o{ org_sla_periods : ""
  org_work_orders ||--o{ org_sla_periods : ""
  org_facilities ||--o{ org_sla_policies : ""
  platform_tenants ||--o{ org_sla_policies : ""
  org_work_calendars ||--o{ org_sla_policies : ""
  platform_tenants ||--o{ org_status_names : ""
  org_bins ||--o{ org_stock_balances : ""
  org_parts ||--o{ org_stock_balances : ""
  platform_tenants ||--o{ org_stock_balances : ""
  org_stock_balances ||--o{ org_stock_movements : ""
  org_stock_movements ||--o{ org_stock_movements : ""
  platform_tenants ||--o{ org_stock_movements : ""
  org_work_orders ||--o{ org_stock_movements : ""
  org_parts ||--o{ org_stock_proposals : ""
  platform_tenants ||--o{ org_stock_proposals : ""
  org_warehouses ||--o{ org_stock_proposals : ""
  org_stock_balances ||--o{ org_stock_reservations : ""
  platform_tenants ||--o{ org_stock_reservations : ""
  org_work_orders ||--o{ org_stock_reservations : ""
  org_parts ||--o{ org_stock_sources : ""
  platform_tenants ||--o{ org_stock_sources : ""
  org_warehouses ||--o{ org_stock_sources : ""
  org_suggestions ||--o{ org_suggestion_decisions : ""
  platform_tenants ||--o{ org_suggestion_decisions : ""
  org_work_orders ||--o{ org_suggestion_decisions : ""
  org_facilities ||--o{ org_suggestions : ""
  org_files ||--o{ org_suggestions : ""
  org_findings ||--o{ org_suggestions : ""
  org_measurement_alarms ||--o{ org_suggestions : ""
  org_request_categories ||--o{ org_suggestions : ""
  platform_tenants ||--o{ org_suggestions : ""
  org_work_types ||--o{ org_suggestions : ""
  platform_tenants ||--o{ org_supplier_catalog_versions : ""
  org_vendors ||--o{ org_supplier_catalog_versions : ""
  org_supplier_catalog_versions ||--o{ org_supplier_offers : ""
  platform_tenants ||--o{ org_supplier_offers : ""
  org_vendors ||--o{ org_supplier_offers : ""
  identity_memberships ||--o{ org_team_members : ""
  org_teams ||--o{ org_team_members : ""
  org_facilities ||--o{ org_teams : ""
  identity_memberships ||--o{ org_teams : ""
  org_field_proofs ||--o{ org_threshold_follow_ups : ""
  org_findings ||--o{ org_threshold_follow_ups : ""
  platform_tenants ||--o{ org_threshold_follow_ups : ""
  org_work_orders ||--o{ org_threshold_follow_ups : ""
  platform_tenants ||--o{ org_time_entries : ""
  org_work_orders ||--o{ org_time_entries : ""
  org_files ||--o{ org_transcripts : ""
  platform_tenants ||--o{ org_transcripts : ""
  org_work_orders ||--o{ org_transcripts : ""
  platform_tenants ||--o{ org_translation_glossaries : ""
  platform_tenants ||--o{ org_translation_settings : ""
  platform_tenants ||--o{ org_translations : ""
  platform_tenants ||--o{ org_user_preferences : ""
  platform_tenants ||--o{ org_vendor_access_jobs : ""
  org_vendor_accesses ||--o{ org_vendor_access_jobs : ""
  org_vendor_jobs ||--o{ org_vendor_access_jobs : ""
  identity_invitations ||--o{ org_vendor_accesses : ""
  identity_memberships ||--o{ org_vendor_accesses : ""
  platform_tenants ||--o{ org_vendor_accesses : ""
  org_vendors ||--o{ org_vendor_accesses : ""
  org_assets ||--o{ org_vendor_assets : ""
  platform_tenants ||--o{ org_vendor_assets : ""
  org_vendors ||--o{ org_vendor_assets : ""
  org_request_categories ||--o{ org_vendor_categories : ""
  platform_tenants ||--o{ org_vendor_categories : ""
  org_vendors ||--o{ org_vendor_categories : ""
  platform_tenants ||--o{ org_vendor_contracts : ""
  org_vendors ||--o{ org_vendor_contracts : ""
  org_files ||--o{ org_vendor_documents : ""
  platform_tenants ||--o{ org_vendor_documents : ""
  org_vendors ||--o{ org_vendor_documents : ""
  org_files ||--o{ org_vendor_files : ""
  platform_tenants ||--o{ org_vendor_files : ""
  org_vendor_jobs ||--o{ org_vendor_files : ""
  platform_tenants ||--o{ org_vendor_jobs : ""
  org_vendor_contracts ||--o{ org_vendor_jobs : ""
  org_vendors ||--o{ org_vendor_jobs : ""
  org_work_orders ||--o{ org_vendor_jobs : ""
  org_parts ||--o{ org_vendor_parts : ""
  platform_tenants ||--o{ org_vendor_parts : ""
  org_vendors ||--o{ org_vendor_parts : ""
  platform_tenants ||--o{ org_vendor_ratings : ""
  org_vendor_jobs ||--o{ org_vendor_ratings : ""
  org_facilities ||--o{ org_vendor_sites : ""
  platform_tenants ||--o{ org_vendor_sites : ""
  org_vendors ||--o{ org_vendor_sites : ""
  platform_tenants ||--o{ org_vendor_updates : ""
  org_vendor_jobs ||--o{ org_vendor_updates : ""
  platform_tenants ||--o{ org_vendors : ""
  org_visits ||--o{ org_visit_positions : ""
  org_bookings ||--o{ org_visits : ""
  org_facilities ||--o{ org_warehouses : ""
  platform_tenants ||--o{ org_warehouses : ""
  platform_tenants ||--o{ org_work_calendars : ""
  org_procedure_version_files ||--o{ org_work_materials : ""
  org_vendors ||--o{ org_work_materials : ""
  org_work_orders ||--o{ org_work_materials : ""
  platform_tenants ||--o{ org_work_order_comments : ""
  org_work_orders ||--o{ org_work_order_comments : ""
  platform_tenants ||--o{ org_work_order_counters : ""
  platform_tenants ||--o{ org_work_order_dependencies : ""
  org_work_orders ||--o{ org_work_order_dependencies : ""
  platform_tenants ||--o{ org_work_order_recurrences : ""
  org_work_orders ||--o{ org_work_order_recurrences : ""
  org_work_order_templates ||--o{ org_work_order_template_follow_ups : ""
  org_parts ||--o{ org_work_order_template_parts : ""
  org_work_order_templates ||--o{ org_work_order_template_parts : ""
  org_departments ||--o{ org_work_order_templates : ""
  org_procedure_files ||--o{ org_work_order_templates : ""
  org_procedures ||--o{ org_work_order_templates : ""
  platform_tenants ||--o{ org_work_order_templates : ""
  org_vendors ||--o{ org_work_order_templates : ""
  org_work_types ||--o{ org_work_order_templates : ""
  org_assets ||--o{ org_work_orders : ""
  org_closure_codes ||--o{ org_work_orders : ""
  org_departments ||--o{ org_work_orders : ""
  org_facilities ||--o{ org_work_orders : ""
  org_field_rule_versions ||--o{ org_work_orders : ""
  org_locations ||--o{ org_work_orders : ""
  identity_memberships ||--o{ org_work_orders : ""
  org_procedure_versions ||--o{ org_work_orders : ""
  org_request_categories ||--o{ org_work_orders : ""
  identity_sample_sets ||--o{ org_work_orders : ""
  org_teams ||--o{ org_work_orders : ""
  org_work_order_templates ||--o{ org_work_orders : ""
  org_work_orders ||--o{ org_work_orders : ""
  org_work_types ||--o{ org_work_orders : ""
  identity_memberships ||--o{ org_work_permit_crew : ""
  platform_tenants ||--o{ org_work_permit_crew : ""
  org_work_permits ||--o{ org_work_permit_crew : ""
  org_request_categories ||--o{ org_work_permit_requirements : ""
  platform_tenants ||--o{ org_work_permit_requirements : ""
  org_work_orders ||--o{ org_work_permit_requirements : ""
  org_work_permit_types ||--o{ org_work_permit_requirements : ""
  org_work_types ||--o{ org_work_permit_requirements : ""
  platform_tenants ||--o{ org_work_permit_type_versions : ""
  org_work_permit_types ||--o{ org_work_permit_type_versions : ""
  platform_tenants ||--o{ org_work_permit_types : ""
  org_assets ||--o{ org_work_permits : ""
  org_files ||--o{ org_work_permits : ""
  org_locations ||--o{ org_work_permits : ""
  org_request_categories ||--o{ org_work_permits : ""
  platform_tenants ||--o{ org_work_permits : ""
  org_work_orders ||--o{ org_work_permits : ""
  org_work_permit_type_versions ||--o{ org_work_permits : ""
  org_work_permits ||--o{ org_work_permits : ""
  org_work_types ||--o{ org_work_permits : ""
  identity_memberships ||--o{ org_work_support_requests : ""
  org_work_orders ||--o{ org_work_support_requests : ""
  identity_memberships ||--o{ org_work_type_grants : ""
  org_work_types ||--o{ org_work_type_grants : ""
  platform_tenants ||--o{ org_work_types : ""
  identity_memberships ||--o{ org_workforce_profiles : ""
  platform_tenants ||--o{ platform_audit_events : ""
  platform_tenants ||--o{ platform_idempotency_records : ""
  platform_tenants ||--o{ platform_outbox : ""
  platform_outbox ||--o{ platform_outbox_deliveries : ""
```

## identity.auth_provider_domains

Mail domains that suggest a provider. They never grant membership.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `domain` (key) | character varying(253) | no |  |
| `provider_id` (key) | uuid | no |  |
| `is_default` | boolean | no |  |
| `verified_at` | timestamp with time zone | yes |  |

`tenant_id, provider_id` refers to `identity.auth_providers`.

## identity.auth_providers

The LDAP servers and OpenID Connect providers of an organization.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `name` | character varying(200) | no |  |
| `authority_key` | character varying(500) | no | Identifies the server behind the settings. Identities stay valid only for the same one. |
| `settings` | jsonb | no |  |
| `protected_secret` | bytea | yes | Encrypted. The API never returns it. |
| `is_enabled` | boolean | no |  |
| `revision` | integer | no | Counts changes of the settings. |
| `tested_revision` | integer | yes | The revision that has passed its test. Only this one can be switched on. |
| `last_success_at` | timestamp with time zone | yes |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

## identity.external_identities

Which person signs in with which identity of a provider.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `user_id` | uuid | no |  |
| `provider_id` | uuid | no |  |
| `authority_key` | character varying(500) | no |  |
| `subject_id` | character varying(500) | no | The permanent identifier at the provider. |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, provider_id` refers to `identity.auth_providers`.

`tenant_id, user_id` refers to `identity.memberships`.

## identity.identity_link_requests

Unknown identities that wait for an administrator.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `provider_id` | uuid | no |  |
| `authority_key` | character varying(500) | no |  |
| `subject_id` | character varying(500) | no |  |
| `email` | character varying(320) | yes | As the provider reports it. It proves nothing. |
| `display_name` | character varying(320) | yes |  |
| `created_at` | timestamp with time zone | no |  |
| `expires_at` | timestamp with time zone | no |  |

`tenant_id, provider_id` refers to `identity.auth_providers`.

## identity.invitation_grants

The roles that the person gets by accepting.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `invitation_id` | uuid | no |  |
| `facility_id` | uuid | yes | Empty for the whole organization. |
| `role` | character varying(50) | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, invitation_id` refers to `identity.invitations`.

## identity.invitations

Offers of access to one email address or phone number, valid for seven days.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `email` | character varying(254) | yes | Empty for an invitation by phone until the person names an address. |
| `normalized_email` | character varying(254) | yes | Unique among the open invitations of an organization. |
| `status` | character varying(50) | no | `Pending`, `Accepted` or `Revoked`. Whether it has expired follows from `expires_at`. |
| `code_hash` | bytea | yes | The hash of the code in the mail. The code itself is not stored. Empty until the mail is written. |
| `invited_by_membership_id` | uuid | no | The member who answers for the roles. Sending again changes it. |
| `created_at` | timestamp with time zone | no |  |
| `expires_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `phone` | character varying(16) | yes | The invited number in the form E.164. Unique among the open invitations of an organization. |
| `phone_code_hash` | bytea | yes | The hash of the code in the text message. It only lets the person name an email address. |
| `vendor_id` | uuid | yes | Set when the person is invited to work for a vendor. Such an invitation gives no role. |

`tenant_id, invited_by_membership_id` refers to `identity.memberships`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

## identity.join_links

Links and QR codes through which people ask for one role at one site. A link gives no access.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `role` | character varying(50) | no |  |
| `code_hash` | bytea | no | The hash of the code in the link. The code itself is shown once and not stored. |
| `created_at` | timestamp with time zone | no |  |
| `expires_at` | timestamp with time zone | no |  |
| `max_uses` | integer | no |  |
| `uses` | integer | no | How many requests were filed, whatever became of them. |
| `revoked_at` | timestamp with time zone | yes |  |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

## identity.join_proofs

Guests who have to prove an email address. Filing the request deletes the row, and the next guest's message deletes expired rows.

API: read, add, delete. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `join_link_id` | uuid | no |  |
| `email` | character varying(254) | no |  |
| `normalized_email` | character varying(254) | no |  |
| `code_hash` | bytea | yes | The hash of the code in the mail. The code itself is not stored. Empty until the mail is written. |
| `created_at` | timestamp with time zone | no |  |
| `expires_at` | timestamp with time zone | no |  |

`tenant_id, join_link_id` refers to `identity.join_links`.

## identity.join_requests

People who ask to join. An administrator decides.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `join_link_id` | uuid | no |  |
| `user_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `role` | character varying(50) | no |  |
| `email` | character varying(254) | no | A copy from the account, because the organization cannot read the account of a person who is not a member. |
| `display_name` | character varying(200) | no | A copy from the account, for the same reason. |
| `status` | character varying(50) | no | `Pending`, `Approved`, `Rejected` or `Withdrawn`. The last one means that the person closed the account. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `phone` | character varying(16) | yes | A number that the guest confirmed with a code. Empty when none was given. |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, join_link_id` refers to `identity.join_links`.

`user_id` refers to `identity.users`.

## identity.memberships

Which person belongs to which organization.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `user_id` | uuid | no |  |
| `is_active` | boolean | no |  |
| `is_emergency_admin` | boolean | no | A local administrator for the case that all providers fail. A trigger keeps the last one. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `personal_data_cleared_at` | timestamp with time zone | yes | Set after an approved deletion. The organization then sees a neutral name. |
| `vendor_id` | uuid | yes | Set for a person from outside, who then has no role and reaches only the vendor portal. It never changes. |

`tenant_id` refers to `platform.tenants`.

`user_id` refers to `identity.users`.

`tenant_id, vendor_id` refers to `org.vendors`.

## identity.onboarding_attempts

Which organization a person opened with which `Idempotency-Key`. A repeat gives back the same organization.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `user_id` | uuid | no |  |
| `key` | character varying(200) | no | The key that the browser sent. Unique for each person. |
| `request_hash` | bytea | no | Shows whether a repeat has the same content. |
| `created_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

`user_id` refers to `identity.users`.

## identity.onboarding_sessions

Browsers of people who confirmed their address and may open an organization. This is no sign-in to an organization.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `user_id` | uuid | no |  |
| `key_hash` | bytea | no | The hash of the key in the cookie. The key itself is not stored. |
| `created_at` | timestamp with time zone | no |  |
| `expires_at` | timestamp with time zone | no |  |

`user_id` refers to `identity.users`.

## identity.personal_data_requests

What people ask an organization about their own data. A row changes nothing by itself. An administrator decides.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `user_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `details` | character varying(1000) | yes |  |
| `organization_name` | character varying(200) | no | The name at the time of the request. The person can still read it after leaving. |
| `confirmation` | character varying(50) | no | How the person proved who they are, before the request was stored. |
| `status` | character varying(50) | no |  |
| `created_at` | timestamp with time zone | no |  |
| `decided_at` | timestamp with time zone | yes |  |
| `decided_by` | uuid | yes |  |
| `reason` | character varying(1000) | yes | The answer to the person. |
| `cleared_at` | timestamp with time zone | yes | When an approved deletion was carried out. Empty while the person still belongs to the organization. |
| `version` | integer | no |  |

`tenant_id, decided_by` refers to `identity.memberships`.

`tenant_id, user_id` refers to `identity.memberships`.

## identity.phone_codes

Requests for a code by text message. They also count for the limits, so the first request a day later deletes them. An attempt that got no message because of the limit of somebody else is a row without a number.

API: read, add, change, delete. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `subject_id` | uuid | no | The person, or a part of the SHA-256 hash of the organization and the address of a guest. It is only compared. |
| `proof_id` | uuid | yes | The row of `identity.join_proofs` of a guest. The code works with this proof only. Empty for a person in the own profile. |
| `join_link_id` | uuid | yes | The link through which a guest came. Empty for a person in the own profile, and when no message went out. |
| `phone` | character varying(16) | yes | The number in the form E.164. Empty when no message went out, and after the number was cleared. |
| `code_hash` | bytea | yes | The keyed hash of the six digits. Empty until the message is written, and after the use. |
| `code_key` | bytea | yes | The key of that hash, encrypted with the keys of the installation, which are not in the database. |
| `tries` | integer | no | Entered codes. After five the code is worthless. |
| `used_at` | timestamp with time zone | yes |  |
| `created_at` | timestamp with time zone | no |  |
| `expires_at` | timestamp with time zone | no |  |

`tenant_id, join_link_id` refers to `identity.join_links`.

`tenant_id` refers to `platform.tenants`.

## identity.registrations

Email addresses that a person without an organization wants to confirm. One row for each address. The worker deletes expired rows.

API: read, add, delete. Worker: read, change, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `email` | character varying(254) | no |  |
| `normalized_email` | character varying(254) | no |  |
| `locale` | character varying(10) | no |  |
| `code_hash` | bytea | yes | The hash of the code in the mail. The code itself is not stored. Empty until the mail is written. |
| `mail_attempts` | integer | no | How often the worker tried to send the mail. |
| `next_mail_at` | timestamp with time zone | yes | When the worker sends the mail. Empty after it was sent. |
| `created_at` | timestamp with time zone | no |  |
| `expires_at` | timestamp with time zone | no |  |

## identity.role_assignments

The roles of a membership.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `membership_id` | uuid | no |  |
| `facility_id` | uuid | yes | Empty for the whole organization. |
| `role` | character varying(50) | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, membership_id` refers to `identity.memberships`.

## identity.role_profile_grants

Which member has which own role.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `membership_id` | uuid | no |  |
| `profile_id` | uuid | no |  |
| `facility_id` | uuid | yes | Empty for the whole organization. |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id, profile_id` refers to `identity.role_profiles`.

## identity.role_profiles

The roles that an organization made itself. They never make an administrator.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `permissions` | text[] | no | Names of permissions. The database refuses those that stay with administrators, and the app ignores a name that it does not know. |
| `is_active` | boolean | no | An inactive role gives nothing. |
| `version` | integer | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

## identity.sample_sets

The samples of an organization, at most one set. It goes when its last record is removed.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `created_by` | uuid | no | The administrator who added it. History, without a foreign key. |

`tenant_id` refers to `platform.tenants`.

## identity.sessions

Signed-in browsers.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `user_id` | uuid | no |  |
| `provider_id` | uuid | yes | The provider of the sign-in, empty for a local one. |
| `key_hash` | bytea | no | The hash of the key in the cookie. The key itself is not stored. |
| `created_at` | timestamp with time zone | no |  |
| `last_seen_at` | timestamp with time zone | no |  |
| `expires_at` | timestamp with time zone | no |  |
| `upstream_session_id` | character varying(500) | yes | The session at the provider, for logout from there. |
| `authenticated_at` | timestamp with time zone | yes | When the provider last asked the person to prove who they are. Empty for a local sign-in, or when the provider does not say it. |

`tenant_id, provider_id` refers to `identity.auth_providers`.

`tenant_id, user_id` refers to `identity.memberships`.

## identity.trial_periods

The trial of an organization, at most one. The state is computed from the dates (ADR-0039).

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `started_at` | timestamp with time zone | no |  |
| `ends_at` | timestamp with time zone | no | Fixed at the start. A later change of the settings does not move it. |
| `data_kept_until` | timestamp with time zone | yes | Only information for the administrator. Nothing deletes data at this time. Empty without a limit. |
| `started_by` | uuid | no | The administrator who started it. History, without a foreign key. |
| `continued_at` | timestamp with time zone | yes | Set by the operator. From then on the organization has no limits of a trial. |

`tenant_id` refers to `platform.tenants`.

## identity.user_claims

Required by ASP.NET Core Identity. Not used.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | integer | no |  |
| `user_id` | uuid | no |  |
| `claim_type` | text | yes |  |
| `claim_value` | text | yes |  |

`user_id` refers to `identity.users`.

## identity.user_logins

Required by ASP.NET Core Identity. Not used; see `identity.external_identities`.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `login_provider` (key) | text | no |  |
| `provider_key` (key) | text | no |  |
| `provider_display_name` | text | yes |  |
| `user_id` | uuid | no |  |

`user_id` refers to `identity.users`.

## identity.user_tokens

Protected keys of the second factor and the recovery codes.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `user_id` (key) | uuid | no |  |
| `login_provider` (key) | text | no |  |
| `name` (key) | text | no |  |
| `value` | text | yes |  |

`user_id` refers to `identity.users`.

## identity.users

People. One person can belong to several organizations.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `display_name` | character varying(200) | no |  |
| `locale` | character varying(10) | yes |  |
| `time_zone` | character varying(64) | yes |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `user_name` | character varying(200) | yes |  |
| `normalized_user_name` | character varying(200) | yes |  |
| `email` | character varying(200) | yes |  |
| `normalized_email` | character varying(200) | yes |  |
| `email_confirmed` | boolean | no |  |
| `password_hash` | text | yes | Empty for people who only sign in through a provider. |
| `security_stamp` | text | yes | Changes with the password or the second factor and makes mailed links invalid. |
| `concurrency_stamp` | text | yes | Used by ASP.NET Core Identity. |
| `phone_number` | text | yes |  |
| `phone_number_confirmed` | boolean | no |  |
| `two_factor_enabled` | boolean | no |  |
| `lockout_end` | timestamp with time zone | yes |  |
| `lockout_enabled` | boolean | no |  |
| `access_failed_count` | integer | no |  |
| `cleared_at` | timestamp with time zone | yes | When name and address were cleared, after every organization had cleared its part. |
| `closed_at` | timestamp with time zone | yes | When the person closed the account. It then has no user name and no password. |

## org.absences

A time in which a person is not there. It says nothing about the reason.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `membership_id` | uuid | no |  |
| `starts_at` | timestamp with time zone | no |  |
| `ends_at` | timestamp with time zone | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, membership_id` refers to `identity.memberships`.

## org.analysis_runs

One explanation of data (ADR-0085). An accepted one is the note itself. The others go after 180 days.

API: read, add, change, delete. Worker: read, change, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `meter_id` | uuid | yes |  |
| `inspection_id` | uuid | yes |  |
| `report` | jsonb | yes |  |
| `from` | date | yes |  |
| `to` | date | yes |  |
| `unit` | character varying(50) | yes |  |
| `language` | character varying(10) | no |  |
| `read_at` | timestamp with time zone | no |  |
| `source_ids` | uuid[] | no | What was read for it: readings, the inspection or the entries of the report. They have no foreign key, because a source may go earlier. |
| `work_ids` | uuid[] | no | The work behind the sources. When one of them is sensitive or gone, nothing is sent. |
| `procedure_ids` | uuid[] | no | The procedures of the inspections behind the sources. A sensitive one keeps the data here. |
| `is_origin_known` | boolean | no | False when the work behind the numbers cannot be found. Then the data counts as sensitive. |
| `digest` | bytea | no | Compared again with the start and the acceptance. Data that changed needs a new run. |
| `facts` | jsonb | no | Filled by the server from real values. Nothing in it comes from a model. |
| `unanswered` | jsonb | no | The questions without an answer. The note keeps them, whatever the model says. |
| `state` | character varying(50) | no |  |
| `refusal` | character varying(50) | yes |  |
| `model` | character varying(200) | yes |  |
| `prompt_version` | integer | no |  |
| `explanations` | jsonb | no | The guesses of the model, exactly as they came. A person edits only the text. |
| `text` | character varying(4000) | yes |  |
| `decision` | character varying(50) | no |  |
| `reason` | character varying(1000) | yes |  |
| `decided_by` | uuid | yes |  |
| `decided_at` | timestamp with time zone | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, inspection_id` refers to `org.inspections`.

`tenant_id, meter_id` refers to `org.meters`.

`tenant_id` refers to `platform.tenants`.

## org.annual_budget_lines

The amounts of a version for a site, a kind of cost and a month. A trigger refuses every change once the version is approved.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `budget_id` (key) | uuid | no |  |
| `version_number` (key) | integer | no |  |
| `facility_id` (key) | uuid | no |  |
| `kind` (key) | character varying(50) | no |  |
| `month` (key) | integer | no |  |
| `amount` | numeric(16,2) | no |  |

`tenant_id, budget_id, version_number` refers to `org.annual_budget_versions`.

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

## org.annual_budget_versions

The versions of such a plan. One is approved and at most one more is a draft. An approved version is only replaced by a later one.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `budget_id` (key) | uuid | no |  |
| `number` (key) | integer | no |  |
| `state` | character varying(50) | no |  |
| `reason` | character varying(1000) | yes | Why the plan changed. Required from the second version on. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `approved_by` | uuid | yes |  |
| `approved_at` | timestamp with time zone | yes |  |
| `replaced_at` | timestamp with time zone | yes |  |

`tenant_id, budget_id` refers to `org.annual_budgets`.

`tenant_id` refers to `platform.tenants`.

## org.annual_budgets

What the organization plans to spend on maintenance in a year and a currency. A site stands in one plan for each year and currency.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `year` | integer | no |  |
| `currency` | character varying(3) | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.asset_attribute_definitions

The attributes that the assets of a category have.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `category_id` | uuid | no |  |
| `key` | character varying(50) | no | Names the attribute for good. Unique in the category, also among inactive ones. |
| `group` | character varying(50) | no |  |
| `label` | character varying(200) | no |  |
| `type` | character varying(50) | no |  |
| `unit` | character varying(50) | yes | Only for numbers. |
| `options` | text[] | no | Only for choices. |
| `is_required` | boolean | no |  |
| `position` | integer | no |  |
| `is_active` | boolean | no | False when it was removed while assets still have a value. |

`tenant_id, category_id` refers to `org.asset_categories`.

## org.asset_attribute_values

One row for each asset and attribute. A change of the category never deletes one.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `asset_id` (key) | uuid | no |  |
| `definition_id` (key) | uuid | no |  |
| `value` | character varying(2000) | no | Numbers with a point, dates as yyyy-MM-dd, true or false. |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, definition_id` refers to `org.asset_attribute_definitions`.

## org.asset_categories

The kinds of assets. A category belongs to the whole organization.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `code` | character varying(50) | no | Unique in the organization. |
| `name` | character varying(200) | no |  |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `sample_set_id` | uuid | yes | Set when the record was made as a sample, and never changed. The API can delete such rows only. |

`tenant_id, sample_set_id` refers to `identity.sample_sets`.

`tenant_id` refers to `platform.tenants`.

## org.asset_events

The history of an asset from its purchase to its retirement. Rows are only added.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | no |  |
| `facility_id` | uuid | no | The site where the asset stood when the event was recorded. |
| `kind` | character varying(50) | no |  |
| `occurred_on` | date | no |  |
| `ends_on` | date | yes | The last day of a contract, a warranty or an insurance. |
| `amount` | numeric(16,2) | yes | What the event cost or brought. It is information and not a line of cost. |
| `currency` | character varying(3) | yes |  |
| `vendor_id` | uuid | yes |  |
| `reference` | character varying(200) | yes |  |
| `note` | character varying(1000) | yes |  |
| `transfer_id` | uuid | yes |  |
| `recorded_by` | uuid | no |  |
| `recorded_at` | timestamp with time zone | no |  |

`tenant_id, asset_id, transfer_id` refers to `org.asset_transfers`.

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

## org.asset_labels

Printed codes that lead to an asset. A code gives no right.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | no |  |
| `code` | character varying(10) | no | Ten letters and digits without look-alikes. Unique over all organizations. |
| `created_at` | timestamp with time zone | no |  |
| `revoked_at` | timestamp with time zone | yes | Empty while the label is valid. An asset has at most one valid label. A revoked one stays, so that its code is refused. |

`tenant_id, asset_id` refers to `org.assets`.

## org.asset_risk_checks

When the worker looked at an asset last. It looks once a day.

API: nothing. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `asset_id` (key) | uuid | no |  |
| `checked_at` | timestamp with time zone | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id` refers to `platform.tenants`.

## org.asset_risks

What the method found out about one asset. A sign, never a probability (ADR-0084).

API: read. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `method` | character varying(50) | no |  |
| `method_version` | integer | no |  |
| `confidence` | character varying(50) | no |  |
| `reason` | character varying(50) | no |  |
| `horizon_days` | integer | no |  |
| `action` | character varying(50) | no |  |
| `factors` | jsonb | no | The values that led to the observation, also the hours for which a sensor was silent. |
| `sources` | jsonb | no |  |
| `counts_work` | boolean | no | The observation counts repairs. Only a person who sees all of them at the site sees it. |
| `observed_at` | timestamp with time zone | no |  |
| `checked_at` | timestamp with time zone | no |  |
| `ended_at` | timestamp with time zone | yes | Null while it is open. An asset has one open observation of a kind at most. |
| `version` | integer | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id` refers to `platform.tenants`.

## org.asset_transfers

Moves of an asset to another site. The asset moves when both sites have accepted.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | no |  |
| `from_facility_id` | uuid | no |  |
| `to_facility_id` | uuid | no |  |
| `status` | character varying(50) | no |  |
| `reason` | character varying(1000) | no |  |
| `requested_by` | uuid | no |  |
| `requested_at` | timestamp with time zone | no |  |
| `from_accepted_by` | uuid | yes | Never the person who accepts for the new site. |
| `from_accepted_at` | timestamp with time zone | yes |  |
| `to_accepted_by` | uuid | yes |  |
| `to_accepted_at` | timestamp with time zone | yes |  |
| `to_location_id` | uuid | yes |  |
| `serial_choice` | character varying(50) | yes | What a person chose for a serial number that the new site has already. |
| `new_serial_number` | character varying(200) | yes |  |
| `closed_by` | uuid | yes |  |
| `closed_at` | timestamp with time zone | yes |  |
| `close_reason` | character varying(1000) | yes |  |
| `version` | integer | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, from_facility_id` refers to `org.facilities`.

`tenant_id, to_facility_id` refers to `org.facilities`.

`tenant_id, to_facility_id, to_location_id` refers to `org.locations`.

`tenant_id` refers to `platform.tenants`.

## org.assets

The things that are looked after.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no | Never changes. The parent and the location belong to the same facility. |
| `location_id` | uuid | yes | Null means directly in the facility. |
| `parent_id` | uuid | yes | The asset that this one is a part of. |
| `category_id` | uuid | no |  |
| `code` | character varying(50) | no | Unique in the organization. |
| `name` | character varying(200) | no |  |
| `brand` | character varying(200) | yes |  |
| `model` | character varying(200) | yes |  |
| `serial_number` | character varying(200) | yes |  |
| `criticality` | character varying(50) | no |  |
| `operating_status` | character varying(50) | no |  |
| `installed_on` | date | yes | A calendar day without a time zone, like the days of the warranty. |
| `warranty_starts_on` | date | yes |  |
| `warranty_ends_on` | date | yes |  |
| `department_id` | uuid | yes |  |
| `responsible_id` | uuid | yes | A membership. It gives no right to take over work orders. |
| `maintainer_id` | uuid | yes |  |
| `inspector_id` | uuid | yes |  |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `sample_set_id` | uuid | yes | Set when the record was made as a sample, and never changed. The API can delete such rows only. |
| `operating_status_reason` | character varying(1000) | yes | Why the asset is in this state. It is not the reason of a downtime. |
| `operating_status_since` | timestamp with time zone | yes | When the state began. Null for a state that nobody follows, and for one from before this was kept. |
| `operating_status_source` | character varying(50) | yes | How the person knows the state. |

`tenant_id, category_id` refers to `org.asset_categories`.

`tenant_id, facility_id, parent_id` refers to `org.assets`.

`tenant_id, department_id` refers to `org.departments`.

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, location_id` refers to `org.locations`.

`tenant_id, inspector_id` refers to `identity.memberships`.

`tenant_id, maintainer_id` refers to `identity.memberships`.

`tenant_id, responsible_id` refers to `identity.memberships`.

`tenant_id, sample_set_id` refers to `identity.sample_sets`.

## org.assignment_checks

Why the assistant left a piece of open work without a person.

API: read, add, change, delete. Worker: read, add, change, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `work_order_id` (key) | uuid | no |  |
| `code` | character varying(50) | no | An error code. `schedule.left_by_hand` means that a planner took the work from a person. |
| `checked_at` | timestamp with time zone | no |  |

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.assignment_policies

How the open work of a site finds a person. A site without a row leaves it to the planners.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `facility_id` (key) | uuid | no |  |
| `mode` | character varying(50) | no |  |
| `next_run_at` | timestamp with time zone | no | When the worker looks at the site again. It counts only in the automatic mode. |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

## org.assistance_settings

Which servers write out recordings and draft work. Without a row nothing leaves the installation (ADR-0080).

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `transcribes` | boolean | no |  |
| `transcription_address` | character varying(500) | yes | The base address of a server that the organization runs. The operator has to approve the host. |
| `transcription_key` | bytea | yes | The access key, encrypted for this organization and this address. |
| `drafts` | boolean | no |  |
| `drafting_address` | character varying(500) | yes | The same for the server that drafts work. |
| `drafting_key` | bytea | yes | The same for the server that drafts work. |
| `sends_sensitive` | boolean | no | Whether the servers may see sensitive categories, incidents and hidden kinds of work. |
| `version` | integer | no |  |
| `explains` | boolean | no | Turns on the explanations of data. It needs the server for drafts. |
| `suggests_steps` | boolean | no | Whether the server that drafts may read a manual and suggest steps. Off until the organization switches it on (ADR-0086). |

`tenant_id` refers to `platform.tenants`.

## org.automation_rules

The rules of an organization with their drafts.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `definition` | jsonb | no | The draft: trigger, condition and action. |
| `published_number` | integer | no | The newest version, or 0 before the first. |
| `is_active` | boolean | no | Whether the newest version runs. The older ones never run. |
| `version` | integer | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

## org.automation_versions

The published rules. The app has no right to change or delete a row.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `rule_id` | uuid | no |  |
| `number` | integer | no |  |
| `name` | character varying(200) | no |  |
| `trigger` | character varying(50) | no |  |
| `definition` | jsonb | no |  |
| `published_by` | uuid | no | The user in whose name the rule acts, with the rights of that moment. |
| `published_at` | timestamp with time zone | no |  |

`tenant_id, rule_id` refers to `org.automation_rules`.

## org.bins

The shelves and drawers of a warehouse.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no | The facility of the warehouse, kept so that the relations below it cannot leave the site. |
| `warehouse_id` | uuid | no |  |
| `code` | character varying(50) | no |  |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, facility_id, warehouse_id` refers to `org.warehouses`.

## org.bookings

The time of a person for a piece of work. The database refuses two that overlap and that nobody took back.

API: read, add, change. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `membership_id` | uuid | no |  |
| `starts_at` | timestamp with time zone | no |  |
| `ends_at` | timestamp with time zone | no |  |
| `shift_id` | uuid | no |  |
| `shift_on` | date | no | The day on which the shift starts. A shift that passes midnight keeps this day. |
| `is_automatic` | boolean | no | Set when the assistant made the booking without a person. |
| `released_at` | timestamp with time zone | yes | When the time was given back. The row stays for the history, and the time counts no more. |
| `created_by` | uuid | yes |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id, shift_id` refers to `org.shifts`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.budget_versions

The amounts of a budget. A new plan is a new row with a reason.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `budget_id` (key) | uuid | no |  |
| `number` (key) | integer | no |  |
| `amount` | numeric(16,2) | no |  |
| `reason` | character varying(1000) | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, budget_id` refers to `org.budgets`.

`tenant_id` refers to `platform.tenants`.

## org.budgets

What a department of a site plans to spend in a period and a currency.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `department_id` | uuid | no |  |
| `starts_on` | date | no |  |
| `ends_on` | date | no |  |
| `currency` | character varying(3) | no |  |
| `version` | integer | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, department_id` refers to `org.departments`.

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

## org.calibrations

A comparison of what a device shows with what it should show. A record is only added, never changed.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `reference_value` | numeric(18,6) | no | What the device should show. |
| `tolerance` | numeric(18,6) | no | How far the measured value may be away from the reference value, in both directions. The edge is inside. |
| `measured_value` | numeric(18,6) | no |  |
| `unit` | character varying(50) | no | The unit of the reference value, the tolerance and the measured value. |
| `is_within_tolerance` | boolean | no | The server decides it. A check compares it with the values. |
| `measured_at` | timestamp with time zone | no |  |
| `note` | character varying(4000) | yes |  |
| `finding_id` | uuid | yes | The one finding that a value outside opened. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, finding_id` refers to `org.findings`.

`tenant_id` refers to `platform.tenants`.

## org.certificate_versions

What a certificate said from one day to another. No version is changed or deleted, also after its end.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `certificate_id` | uuid | no |  |
| `number` | integer | no | Counts from 1. A renewal adds the next one, and it always ends later than the one before. |
| `document_number` | character varying(200) | no | The number on the paper. |
| `issuer` | character varying(200) | no |  |
| `valid_from` | date | no |  |
| `valid_until` | date | no |  |
| `file_id` | uuid | yes | The scan of the paper. It is added once. The worker empties it when the file was harmful and is deleted. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, certificate_id` refers to `org.certificates`.

`tenant_id, file_id` refers to `org.files`.

`tenant_id` refers to `platform.tenants`.

## org.certificates

A certificate of an asset. What it says stands in its versions.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `next_notice_at` | timestamp with time zone | yes | When the worker reminds that the newest version ends soon. Empty after the reminder and for a version that has ended. It moves on by a day while the asset is out of use. |
| `version` | integer | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id` refers to `platform.tenants`.

## org.channel_choices

From when a channel is the one that counts for its meter, with who and why. Rows are only added.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `meter_id` | uuid | no |  |
| `channel_id` | uuid | no |  |
| `valid_from` | timestamp with time zone | no |  |
| `chosen_by` | uuid | no |  |
| `reason` | character varying(1000) | yes |  |

`tenant_id, meter_id, channel_id` refers to `org.channels`.

## org.channel_outages

A time in which the values of a channel stopped coming. An event of the connection, never a stop of the machine (ADR-0087).

API: read. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `channel_id` | uuid | no |  |
| `last_sample_at` | timestamp with time zone | no |  |
| `opened_at` | timestamp with time zone | no |  |
| `ended_at` | timestamp with time zone | yes | Null while no value comes. A channel has one open event at most. |
| `next_sample_at` | timestamp with time zone | yes | The first value after the break. Null when the channel went out of use before one came. |

`tenant_id, channel_id` refers to `org.channels`.

## org.channels

What brings the values of one meter: the machine, a gateway or a person. Nothing goes back through it (ADR-0079).

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `meter_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `quantity` | character varying(50) | no |  |
| `unit` | character varying(20) | no |  |
| `source` | character varying(50) | no |  |
| `source_system` | character varying(50) | yes |  |
| `key` | character varying(200) | yes | What the outside system calls the channel. With the source system it finds the channel for a sample. |
| `expected_seconds` | integer | yes | The time between two values. A pause of more than one and a half times this is a gap. Null for readings by hand, where the interval of the meter counts. |
| `is_submeter` | boolean | no | Another meter counts this use too, so the sum of the site leaves it out. |
| `is_active` | boolean | no |  |
| `version` | integer | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `deactivated_at` | timestamp with time zone | yes | From when a person turned the channel off. It takes no value from this time on, also not after its removal. |
| `installed_at` | timestamp with time zone | yes | From when the sensor is at the machine of the meter. Null when nobody has said it (ADR-0087). |
| `reactivated_at` | timestamp with time zone | yes | When it was turned on again. Silence before this time is no break of the connection. |
| `removal_reason` | character varying(1000) | yes |  |
| `removed_at` | timestamp with time zone | yes | Until when it was there. Its samples stay with this machine, and the sensor gets a new channel elsewhere. |
| `removed_by` | uuid | yes |  |

`tenant_id, meter_id` refers to `org.meters`.

## org.cleaning_checks

What the supervisor decided about a round that ended. It is made once and never changed.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `round_id` (key) | uuid | no |  |
| `facility_id` | uuid | no |  |
| `verdict` | character varying(50) | no |  |
| `reason` | character varying(1000) | yes | Needed when places are cleaned again. |
| `checked_by` | uuid | no |  |
| `checked_at` | timestamp with time zone | no |  |

`tenant_id, facility_id, round_id` refers to `org.cleaning_rounds`.

`tenant_id` refers to `platform.tenants`.

## org.cleaning_confirmations

Who read the label of a checkpoint, and when. The first one stays.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `checkpoint_id` (key) | uuid | no |  |
| `facility_id` | uuid | no |  |
| `confirmed_by` | uuid | no |  |
| `confirmed_at` | timestamp with time zone | no |  |

`tenant_id, facility_id, checkpoint_id` refers to `org.inspection_round_checkpoints`.

`tenant_id` refers to `platform.tenants`.

## org.cleaning_follow_ups

The one open work for whatever is reported at a place of a program. A row that has ended never changes.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `program_id` | uuid | no |  |
| `location_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `reports` | integer | no | How many hand-ins reported something while the work was open. |
| `opened_at` | timestamp with time zone | no |  |
| `reported_at` | timestamp with time zone | no |  |
| `closed_at` | timestamp with time zone | yes | When a report found that the work had ended and began a new row. Work can be over while this is still empty. |

`tenant_id, program_id` refers to `org.cleaning_programs`.

`tenant_id, facility_id, location_id` refers to `org.locations`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.cleaning_programs

What a program of cleaning says besides its rounds. A program of inspections with a row here is one of cleaning.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `program_id` (key) | uuid | no |  |
| `facility_id` | uuid | no |  |
| `zone_id` | uuid | no | The place that holds every checkpoint of the program. |
| `shift` | character varying(200) | no | The name of the time of day at which the round is done. It does not point to a shift of persons. |
| `products` | text[] | no |  |
| `equipment` | text[] | no |  |

`tenant_id, facility_id, program_id` refers to `org.inspection_programs`.

`tenant_id, facility_id, zone_id` refers to `org.locations`.

`tenant_id` refers to `platform.tenants`.

## org.cleaning_rounds

What stands beside a round of cleaning, as it was when the round was made.

API: read, add, change. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `round_id` (key) | uuid | no |  |
| `facility_id` | uuid | no |  |
| `zone_id` | uuid | no |  |
| `shift` | character varying(200) | no |  |
| `products` | text[] | no |  |
| `equipment` | text[] | no |  |
| `repeats` | character varying(50) | yes | Why the round repeats places of an earlier one: they were left out, the check sent them back, or nobody began the round. One round for each reason. |
| `repeats_round_id` | uuid | yes |  |
| `notice_at` | timestamp with time zone | yes | When the worker tells that the round is late. Empty after that, and after the round has ended. |

`tenant_id, facility_id, repeats_round_id` refers to `org.cleaning_rounds`.

`tenant_id, facility_id, round_id` refers to `org.inspection_rounds`.

`tenant_id, facility_id, zone_id` refers to `org.locations`.

`tenant_id` refers to `platform.tenants`.

## org.closure_codes

How work ended, chosen when it is delivered.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `name` | character varying(200) | no | Unique in the organization. |
| `is_active` | boolean | no | An inactive code cannot be chosen any more. Delivered work keeps it. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.compliance_documents

The record of one approved closing of maintenance work, or of one hand-in of an inspection. The worker makes the file from it.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `inspection_id` | uuid | yes |  |
| `work_order_id` | uuid | yes |  |
| `number` | integer | no | Counts the approvals of the same work or inspection from 1. |
| `previous_id` | uuid | yes | The record of the approval before. That one and its file stay. |
| `snapshot` | jsonb | no | Everything that the file says, as it was at the approval. It holds names of persons as evidence and never changes. |
| `form_ids` | uuid[] | no | The inspections that the snapshot names. Who may not see all of them cannot open the file, unless they plan at the facility. |
| `finding_ids` | uuid[] | no | The findings that the snapshot names. Who may not see all of them cannot open the file, unless they plan at the facility. |
| `approved_by` | uuid | no | The person who closed the work or handed in the inspection. |
| `approved_at` | timestamp with time zone | no |  |
| `requested_at` | timestamp with time zone | no | When the file was last asked for. An hour later it can be asked for again. |
| `size` | bigint | yes | The bytes of the file. Empty until the file is in the store. |
| `stored_at` | timestamp with time zone | yes | When the worker put the file into the store. Its key is made of the organization and the id. |

`tenant_id, previous_id` refers to `org.compliance_documents`.

`tenant_id, inspection_id` refers to `org.inspections`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.condition_pilots

One run that compares the days before failures with normal days of the same machine. Rows are only added (ADR-0087).

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `channel_id` | uuid | no |  |
| `from_day` | date | no |  |
| `to_day` | date | no |  |
| `method` | character varying(50) | no |  |
| `method_version` | integer | no |  |
| `unit` | character varying(50) | no |  |
| `inputs` | jsonb | no | The hours, the stops and the limits that the run used, so that the same run gives the same answer again. |
| `input_hash` | bytea | no | Tells the same inputs and the same work again without reading them. |
| `result` | jsonb | no |  |
| `work_ids` | uuid[] | no | The work whose end is part of the inputs. Only a person who may see each of them sees the run. |
| `is_without_repairs` | boolean | no | A repair was left out, because the person who started the run may not see its work. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, channel_id` refers to `org.channels`.

`tenant_id` refers to `platform.tenants`.

## org.connectors

The access of one outside system. The key is kept only as a hash (ADR-0076).

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `source_system` | character varying(50) | no |  |
| `key_hash` | bytea | no | The hash of the key. It finds the connection before the organization is known. |
| `scopes` | text[] | no | What the system can do. They never change. |
| `facility_ids` | uuid[] | no | The sites that the system can reach. They never change. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `valid_until` | timestamp with time zone | no |  |
| `revoked_at` | timestamp with time zone | yes |  |
| `webhook_address` | character varying(500) | yes |  |
| `webhook_secret` | bytea | yes | Encrypted. It signs the messages and belongs to this address only. |
| `webhook_events` | text[] | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.control_plans

A control of an asset in a period of its own. It knows no maintenance plan and no work, so none of them can end or move it.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | no |  |
| `title` | character varying(200) | no |  |
| `type` | character varying(50) | no |  |
| `inspector_id` | uuid | yes | The membership of the person who makes the control. Exactly one of this and `outside_body` is set. |
| `outside_body` | character varying(200) | yes | The company or authority that makes the control. |
| `standard` | character varying(200) | yes | The standard or rule that asks for the control. The record is no guarantee that it is met. |
| `unit` | character varying(50) | no |  |
| `every` | integer | no |  |
| `next_due_on` | date | no | The day of the next control. Only a control that passed, or a person, moves it. |
| `reminder_days` | integer | no |  |
| `is_active` | boolean | no |  |
| `next_notice_at` | timestamp with time zone | yes | When the worker reminds. Empty after the reminder and while the plan is out of use. It moves on by a day while the asset is out of use. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, inspector_id` refers to `identity.memberships`.

`tenant_id` refers to `platform.tenants`.

## org.control_records

What each control found. A record is only added, never changed.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `plan_id` | uuid | no |  |
| `due_on` | date | no | The due day that the control was for. |
| `performed_on` | date | no |  |
| `outcome` | character varying(50) | no |  |
| `inspector_id` | uuid | yes | Who the plan named as the inspector at that time. |
| `outside_body` | character varying(200) | yes |  |
| `note` | character varying(4000) | yes |  |
| `recorded_by` | uuid | no |  |
| `recorded_at` | timestamp with time zone | no |  |

`tenant_id, plan_id` refers to `org.control_plans`.

`tenant_id, inspector_id` refers to `identity.memberships`.

`tenant_id` refers to `platform.tenants`.

## org.conversation_receipts

What a person has read and muted in a conversation. There is no row before the first of them.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `conversation_id` (key) | uuid | no |  |
| `user_id` (key) | uuid | no |  |
| `read_sequence` | bigint | no |  |
| `is_muted` | boolean | no |  |

`tenant_id, conversation_id` refers to `org.conversations`.

`tenant_id` refers to `platform.tenants`.

## org.conversations

The talk of two members, or of a department. The comments of work are not kept here (ADR-0062).

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `department_id` | uuid | yes | Set exactly for a department. Who takes part is not stored: it is always the members of the department at that moment. |
| `first_membership_id` | uuid | yes | The two memberships of a direct conversation, in a fixed order, so a pair has only one. |
| `second_membership_id` | uuid | yes |  |
| `last_sequence` | bigint | no | The number of the latest message. A message takes the next number under a lock on this row, so there is never a gap. |
| `last_message_at` | timestamp with time zone | yes |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, department_id` refers to `org.departments`.

`tenant_id, first_membership_id` refers to `identity.memberships`.

`tenant_id, second_membership_id` refers to `identity.memberships`.

`tenant_id` refers to `platform.tenants`.

## org.cost_entries

The cost of work and assets. Every source counts once, and rows are only added.

API: read, add. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no | The site where the cost arose. It stays when the asset moves. |
| `asset_id` | uuid | yes |  |
| `work_order_id` | uuid | yes |  |
| `department_id` | uuid | yes |  |
| `kind` | character varying(50) | no |  |
| `cost_on` | date | no | The day at the site. A line that takes back another one has the day of that line. |
| `amount` | numeric(16,2) | no | Below zero for returned parts and for a line that takes back another one. |
| `currency` | character varying(3) | no |  |
| `minutes` | integer | yes | The time of the labour. For an outside service the hours of the job, when the cost was entered by the hour. |
| `quantity` | numeric(14,3) | yes |  |
| `unit_price` | numeric(14,4) | yes |  |
| `time_entry_id` | uuid | yes | The time that the line counts. Set exactly for labour. |
| `rate_id` | uuid | yes | The rate that priced the time. Only whoever may read this rate sees the line. |
| `part_id` | uuid | yes |  |
| `movement_id` | uuid | yes | The movement in the ledger of the stock. Set exactly for parts. |
| `vendor_id` | uuid | yes |  |
| `vendor_job_id` | uuid | yes | The job of a vendor. It is paid once until its line is taken back. |
| `reverses_id` | uuid | yes | The line that this one takes back. |
| `description` | character varying(1000) | yes |  |
| `entered_by` | uuid | yes |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, facility_id, reverses_id` refers to `org.cost_entries`.

`tenant_id, rate_id` refers to `org.cost_rates`.

`tenant_id, department_id` refers to `org.departments`.

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, part_id, movement_id` refers to `org.stock_movements`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id, time_entry_id` refers to `org.time_entries`.

`tenant_id, vendor_id, vendor_job_id` refers to `org.vendor_jobs`.

`tenant_id, vendor_id` refers to `org.vendors`.

`tenant_id, facility_id, work_order_id` refers to `org.work_orders`.

## org.cost_rates

What an hour of work costs from a day on. A new rate is a new row, so counted time keeps its amount.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `membership_id` | uuid | yes | The person. Exactly one of person, skill and site is set. The person comes first, then the skill, then the site. |
| `skill_id` | uuid | yes |  |
| `facility_id` | uuid | yes |  |
| `hourly_rate` | numeric(16,4) | no |  |
| `currency` | character varying(3) | no |  |
| `starts_on` | date | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id, skill_id` refers to `org.skills`.

`tenant_id` refers to `platform.tenants`.

## org.dashboards

Own dashboards. They keep the questions of their cards and no answers (ADR-0073).

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `user_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `shared_with` | character varying(50) | yes | The permission that lets others read it. Null for a private one. |
| `cards` | jsonb | no | The report, filter, form, size, colour, refresh and target of each card, in their order. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.dataset_snapshots

Frozen readings of datasets, so that pages fit together. The worker deletes them without a right to read the content.

API: read, add, delete. Worker: read, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `connector_id` | uuid | no |  |
| `dataset_id` | character varying(50) | no |  |
| `content` | jsonb | no |  |
| `created_at` | timestamp with time zone | no |  |
| `expires_at` | timestamp with time zone | no | The end of the reading and of its cursors. |

`tenant_id, connector_id` refers to `org.connectors`.

`tenant_id` refers to `platform.tenants`.

## org.deliveries

Messages to outside systems. The worker sends them (ADR-0076).

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `connector_id` | uuid | no |  |
| `event_type` | character varying(50) | no |  |
| `payload` | text | no |  |
| `state` | character varying(50) | no |  |
| `attempts` | integer | no |  |
| `next_try_at` | timestamp with time zone | yes | When a failed message is tried again without anybody. |
| `last_error` | character varying(200) | yes | The kind of the last failure, never its message. |
| `answer_status` | integer | yes |  |
| `answer` | character varying(500) | yes | The beginning of the answer. Only administrators of the integrations see it. |
| `created_at` | timestamp with time zone | no |  |
| `sent_at` | timestamp with time zone | yes |  |
| `version` | integer | no |  |

`tenant_id, connector_id` refers to `org.connectors`.

## org.department_members

Which members belong to a department. A person can belong to several.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `department_id` (key) | uuid | no |  |
| `membership_id` (key) | uuid | no |  |

`tenant_id, department_id` refers to `org.departments`.

`tenant_id, membership_id` refers to `identity.memberships`.

## org.departments

The departments of an organization, as a tree.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `parent_id` | uuid | yes | Empty at the top. |
| `manager_membership_id` | uuid | yes | A title only. It gives no right. |
| `code` | character varying(50) | no | Unique in the organization. |
| `name` | character varying(200) | no |  |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, parent_id` refers to `org.departments`.

`tenant_id, manager_membership_id` refers to `identity.memberships`.

`tenant_id` refers to `platform.tenants`.

## org.downtime_corrections

The values before a correction, with its person and its reason. Rows are only added.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `downtime_id` | uuid | no |  |
| `is_planned` | boolean | no |  |
| `started_at` | timestamp with time zone | no |  |
| `ended_at` | timestamp with time zone | yes |  |
| `failure_mode_id` | uuid | yes |  |
| `reason` | character varying(1000) | no |  |
| `effect` | character varying(2000) | yes |  |
| `root_cause` | character varying(2000) | yes |  |
| `work_order_id` | uuid | yes |  |
| `correction_reason` | character varying(1000) | no |  |
| `corrected_by` | uuid | no |  |
| `corrected_at` | timestamp with time zone | no |  |

`tenant_id, downtime_id` refers to `org.downtimes`.

`tenant_id, failure_mode_id` refers to `org.failure_modes`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.downtimes

One time in which an asset stood still. Times of one asset may overlap. The figures count them once.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | no |  |
| `is_planned` | boolean | no |  |
| `started_at` | timestamp with time zone | no |  |
| `ended_at` | timestamp with time zone | yes | Null while the asset still stands still. An asset has one such row at most. |
| `failure_mode_id` | uuid | yes | Only for a downtime that nobody planned. |
| `reason` | character varying(1000) | no |  |
| `effect` | character varying(2000) | yes |  |
| `root_cause` | character varying(2000) | yes |  |
| `work_order_id` | uuid | yes | Work on the same asset. The work does not change the downtime. |
| `recorded_by` | uuid | no |  |
| `recorded_at` | timestamp with time zone | no |  |
| `ended_by` | uuid | yes |  |
| `version` | integer | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, failure_mode_id` refers to `org.failure_modes`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.environment_breaches

Joins each breach with its one case, a finding. One period has at most one of each kind, and a document has one.

API: read, add. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `obligation_id` | uuid | no |  |
| `period_id` | uuid | yes |  |
| `document_id` | uuid | yes |  |
| `kind` | character varying(50) | no | `Late`, `Threshold` or `RenewalLapsed`. |
| `finding_id` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, facility_id, obligation_id, document_id` refers to `org.environment_documents`.

`tenant_id, facility_id, obligation_id` refers to `org.environment_obligations`.

`tenant_id, facility_id, obligation_id, period_id` refers to `org.environment_periods`.

`tenant_id, facility_id, finding_id` refers to `org.findings`.

`tenant_id` refers to `platform.tenants`.

## org.environment_documents

The papers of an obligation, such as a permit. A renewal is a new one.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `obligation_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `document_number` | character varying(200) | yes |  |
| `valid_until` | date | yes | The last day. Empty: it does not end. |
| `renews_id` | uuid | yes | The document that this one takes the place of. Each has at most one renewal. |
| `file_id` | uuid | yes | The scan. Empty until somebody adds it, and again when it was harmful and is deleted. |
| `reminded_at` | timestamp with time zone | yes | When people were told that it ends soon. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, facility_id, obligation_id, renews_id` refers to `org.environment_documents`.

`tenant_id, facility_id, obligation_id` refers to `org.environment_obligations`.

`tenant_id, file_id` refers to `org.files`.

`tenant_id` refers to `platform.tenants`.

## org.environment_obligations

What an organization has to measure at a site, again and again. The rule and the limits are its own; the application ships none.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `medium` | character varying(50) | no |  |
| `name` | character varying(200) | no |  |
| `source` | character varying(1000) | no | Where the requirement comes from, as the organization writes it down. |
| `responsible_id` | uuid | yes |  |
| `team_id` | uuid | yes |  |
| `procedure_id` | uuid | no |  |
| `field_id` | uuid | no | The number in the form that is held against the limits. |
| `unit` | character varying(200) | no | The unit of that number. A form that measures in another one records nothing any more. |
| `period_unit` | character varying(50) | no |  |
| `period_every` | integer | no |  |
| `starts_on` | date | no | The first day of the first period. All others are counted from it. |
| `grace_days` | integer | no | The days after a period in which its record is still in time. |
| `ends_on` | date | yes | No period begins after this day. Empty: without an end. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `next_look_at` | timestamp with time zone | yes | When the worker looks again. Empty when nothing can become due any more. |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, responsible_id` refers to `identity.memberships`.

`tenant_id, procedure_id` refers to `org.procedures`.

`tenant_id, facility_id, team_id` refers to `org.teams`.

`tenant_id` refers to `platform.tenants`.

## org.environment_periods

One period of an obligation. A row is made with its record, or when the record is late. Lists count the periods from the calendar, so one without a row is not lost.

API: read, add, change. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `obligation_id` | uuid | no |  |
| `first_day` | date | no |  |
| `last_day` | date | no |  |
| `due_at` | timestamp with time zone | no | From this moment on the record is late. |
| `value` | numeric | yes |  |
| `threshold_id` | uuid | yes | The version of the limits that judged the value. A later one never judges it again. |
| `outcome` | character varying(50) | yes | `Within`, `Outside`, or `Unjudged` without approved limits. Empty until the record is handed in. A missing value is never within. |
| `recorded_at` | timestamp with time zone | yes |  |
| `recorded_by` | uuid | yes |  |

`tenant_id, facility_id, obligation_id` refers to `org.environment_obligations`.

`tenant_id, facility_id, obligation_id, threshold_id` refers to `org.environment_thresholds`.

`tenant_id` refers to `platform.tenants`.

## org.environment_thresholds

The versions of the limits. A decided one never changes, and it judges only what is handed in after its approval.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `obligation_id` | uuid | no |  |
| `number` | integer | no |  |
| `least` | numeric | yes |  |
| `most` | numeric | yes |  |
| `basis` | character varying(1000) | no | Why the organization sets these limits. |
| `state` | character varying(50) | no |  |
| `written_by` | uuid | no |  |
| `written_at` | timestamp with time zone | no |  |
| `decided_by` | uuid | yes | Who approved or refused it. Never the person who wrote it. |
| `decided_at` | timestamp with time zone | yes |  |
| `refusal_reason` | character varying(1000) | yes |  |

`tenant_id, facility_id, obligation_id` refers to `org.environment_obligations`.

`tenant_id` refers to `platform.tenants`.

## org.escalation_rule_sets

The levels at which late work reaches other people. One set for the organization and one for each site that has its own.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | yes | Empty for the set of the whole organization. The set of a site replaces it. |
| `levels` | jsonb | no | One to three, each with a percentage of the time for the resolution, its recipients and, if chosen, the team or the person that gets the work. The first one is level 1. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

## org.escalations

Work that needed attention, by a level or by a person. A record is only added, never changed.

API: read, add, delete. Worker: add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `period_id` | uuid | yes | The period whose level was reached. Empty when a person escalated. |
| `level` | integer | yes | 1 to 3, once in each period. Empty when a person escalated. |
| `recipients` | text[] | no | The assigned person or roles at the site of the work. |
| `reason` | character varying(1000) | yes | Set exactly when a person escalated. |
| `actor_user_id` | uuid | yes | The person who escalated. Empty for a level. |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, work_order_id, period_id` refers to `org.sla_periods`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.facilities

The sites of an organization.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `code` | character varying(50) | no |  |
| `name` | character varying(200) | no |  |
| `time_zone` | character varying(64) | no | An IANA name, for example `Europe/Berlin`. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `is_active` | boolean | no | An inactive site keeps its history but takes no new entries. |
| `sample_set_id` | uuid | yes | Set when the record was made as a sample, and never changed. The API can delete such rows only. |

`tenant_id, sample_set_id` refers to `identity.sample_sets`.

`tenant_id` refers to `platform.tenants`.

## org.failure_analyses

One kind of failure of an asset or of a class of assets, with its effect, cause, control and ratings.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | yes |  |
| `category_id` | uuid | yes | The class of assets. Exactly one of the asset and the category is there. |
| `failure_mode_id` | uuid | no |  |
| `effect` | character varying(1000) | no |  |
| `cause` | character varying(1000) | no |  |
| `control` | character varying(1000) | yes |  |
| `severity` | integer | no |  |
| `occurrence` | integer | no |  |
| `detection` | integer | no |  |
| `is_active` | boolean | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, category_id` refers to `org.asset_categories`.

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, failure_mode_id` refers to `org.failure_modes`.

`tenant_id` refers to `platform.tenants`.

## org.failure_analysis_changes

The values of an analysis before a change, with the reason. A row is only added.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `analysis_id` | uuid | no |  |
| `effect` | character varying(1000) | no |  |
| `cause` | character varying(1000) | no |  |
| `control` | character varying(1000) | yes |  |
| `severity` | integer | no |  |
| `occurrence` | integer | no |  |
| `detection` | integer | no |  |
| `is_active` | boolean | no |  |
| `reason` | character varying(1000) | no |  |
| `changed_by` | uuid | no |  |
| `changed_at` | timestamp with time zone | no |  |

`tenant_id, analysis_id` refers to `org.failure_analyses`.

`tenant_id` refers to `platform.tenants`.

## org.failure_modes

The ways in which assets of the organization fail.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `name` | character varying(200) | no | Unique in the organization. |
| `is_active` | boolean | no | An inactive one cannot be chosen any more. Recorded downtimes keep it. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.field_proofs

What a person recorded for a condition: a file, a declaration, a signature or a measurement. It is only added.

API: read, add. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `field_rule_version_id` | uuid | no |  |
| `condition_id` | uuid | no | A condition in the definition of the version. |
| `kind` | character varying(50) | no |  |
| `recorded_by` | uuid | no |  |
| `recorded_at` | timestamp with time zone | no |  |
| `file_id` | uuid | yes | Empty when there is no file, or when the scan refused it and its quarantine is over. |
| `value` | numeric(18,6) | yes |  |
| `unit` | character varying(50) | yes |  |
| `source` | character varying(50) | yes | Where a picture comes from. Always `NotProven`: a browser cannot prove that the camera took it. |

`tenant_id, field_rule_version_id` refers to `org.field_rule_versions`.

`tenant_id, file_id` refers to `org.files`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.field_rule_releases

Exceptions: one condition of one work order that a planner released, with the reason. It never counts for that planner.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `field_rule_version_id` | uuid | no |  |
| `condition_id` | uuid | no | A condition in the definition of the version. |
| `reason` | character varying(1000) | no |  |
| `granted_by` | uuid | no |  |
| `granted_at` | timestamp with time zone | no |  |

`tenant_id, field_rule_version_id` refers to `org.field_rule_versions`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.field_rule_sets

The draft of the rules for a type of work: what must be true before work is created, started, passes a step or is handed in.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `work_type_id` (key) | uuid | no |  |
| `draft` | jsonb | no | The conditions as they are edited now. Work never reads them. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_type_id` refers to `org.work_types`.

## org.field_rule_versions

The published rules of a type of work. A version never changes. Work keeps the version it was created with.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_type_id` | uuid | no |  |
| `number` | integer | no |  |
| `definition` | jsonb | no | The conditions with their identifiers. The proofs name them. |
| `published_at` | timestamp with time zone | no |  |
| `published_by` | uuid | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_type_id` refers to `org.work_types`.

## org.file_deletions

Files whose record is gone and whose content still has to leave the object store. Only the worker reads and changes it.

API: nothing. Worker: read, add, change, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `file_id` (key) | uuid | no | The id of the record that is gone. The keys in the object store are made of it. |
| `due_at` | timestamp with time zone | no | Not before this time. Every try moves it on, so that a broken one is repeated. |
| `attempts` | integer | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

## org.files

Photos and documents of assets and locations, photos of requests, evidence of work and of inspections, files that explain a procedure, and the logo of the organization. The content is in the object store.

API: read, add, change, delete. Worker: read, change, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `purpose` | character varying(50) | no | `Asset`, `Location`, `Request`, `Work`, `Procedure`, `Inspection`, `Certificate`, `Logo`, `Qualification`, `Answer`, `MessageDraft`, `Message` or `Incident`. An organization has at most one logo. `org.procedure_files` says which procedures have a file. An answer waits for its request, and becomes a file of it. A draft waits for its message in the same way. |
| `asset_id` | uuid | yes | Set exactly when the purpose is `Asset`. |
| `name` | character varying(205) | no |  |
| `content_type` | character varying(50) | no |  |
| `size` | bigint | no | The bytes that are stored. An image is encoded again, so it differs from the upload. |
| `created_by` | uuid | no | The user who added the file. It has no foreign key, like in the audit log. |
| `created_at` | timestamp with time zone | no |  |
| `work_order_id` | uuid | yes | Set exactly when the purpose is `Request` or `Work`. |
| `action_due_at` | timestamp with time zone | yes | The next try of a waiting or failed file, or the end of the quarantine of a refused one. Empty exactly when the file is clean or cannot be checked. |
| `scan_attempts` | integer | no | Counts the tries. A result counts only when it belongs to the last try. |
| `scan_state` | character varying(50) | no | `Waiting`, `Clean`, `Refused`, `Failed` or `Uncheckable`. The content is given out only when it is `Clean`. A policy lets the API add only waiting files, and it has no right to change one. |
| `scanned_at` | timestamp with time zone | yes | The time of the result `Clean`, `Refused` or `Uncheckable`. |
| `preview_size` | bigint | yes | The bytes of the preview of an image. Empty for a document, and for an image from before this was written down. |
| `location_id` | uuid | yes | The building, floor or area. For the purpose `Location` exactly this or `owner_facility_id` is set. |
| `owner_facility_id` | uuid | yes | The facility that has the file itself. Empty for every other file, also for one of a location inside. |
| `part_id` | uuid | yes | The part of a photo. Set exactly when the purpose is a part. |
| `message_id` | uuid | yes | Set exactly for the file of a message. |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, owner_facility_id` refers to `org.facilities`.

`tenant_id, location_id` refers to `org.locations`.

`tenant_id, message_id` refers to `org.messages`.

`tenant_id, part_id` refers to `org.parts`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.finding_corrections

Each hand-over of a correction, with its root cause. A record is only added, never changed.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `finding_id` | uuid | no |  |
| `root_cause` | character varying(4000) | no |  |
| `correction` | character varying(4000) | no |  |
| `prevention` | character varying(4000) | yes |  |
| `corrected_by` | uuid | no |  |
| `corrected_at` | timestamp with time zone | no |  |

`tenant_id, finding_id` refers to `org.findings`.

`tenant_id` refers to `platform.tenants`.

## org.finding_rules

Which findings of inspections and measurements get corrective work at once. Without a row there is none.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `automatic_work` | character varying(50) | no |  |
| `changed_by` | uuid | no | The person in whose name the rule makes the work. |
| `changed_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.finding_verifications

Each decision of a second person about a correction, and each reopening. A record is only added, never changed.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `finding_id` | uuid | no |  |
| `correction_id` | uuid | no |  |
| `outcome` | character varying(50) | no |  |
| `reason` | character varying(1000) | no |  |
| `decided_by` | uuid | no |  |
| `decided_at` | timestamp with time zone | no |  |

`tenant_id, finding_id, correction_id` refers to `org.finding_corrections`.

`tenant_id` refers to `platform.tenants`.

## org.findings

Something that is not as it should be, from a failed question of an inspection, from a final measurement outside its limits or written down by a person. It stays until a second person has verified its correction.

API: read, add, change. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `inspection_id` | uuid | yes |  |
| `field_id` | uuid | yes | The failed question. Unique together with the inspection, so a repeated hand-in makes no second finding. |
| `work_order_id` | uuid | yes |  |
| `asset_id` | uuid | yes |  |
| `location_id` | uuid | yes |  |
| `is_critical_question` | boolean | no | The procedure calls the question critical. The severity then stays critical. |
| `title` | character varying(300) | no |  |
| `description` | character varying(4000) | yes |  |
| `severity` | character varying(50) | no |  |
| `state` | character varying(50) | no |  |
| `corrective_work_order_id` | uuid | yes | The one work that corrects it. It stays also when that work was cancelled. |
| `responsible_id` | uuid | yes | The membership of the person who sees to the correction. Set together with the due time. |
| `due_at` | timestamp with time zone | yes |  |
| `due_set_at` | timestamp with time zone | yes | When the due time was agreed. The escalation levels count from here. |
| `escalation_levels` | jsonb | no | A copy of the escalation rules from the moment at which the due time was agreed. |
| `notices_sent` | integer | no | How many reminders and levels are done. Only a new due time starts again. |
| `next_notice_at` | timestamp with time zone | yes | When the worker looks again. Empty while nobody owes a correction. |
| `corrected_at` | timestamp with time zone | yes |  |
| `closed_at` | timestamp with time zone | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `origin_work_order_id` | uuid | yes | For a finding of a cleaning round, the work about the same matter whose category counts for new work. Stored with the report, or with the first work of the matter when there was none yet. Empty for the finding of that first work. |
| `needs_service` | boolean | no | The correction needs another company. It orders nothing. |
| `serial_number` | character varying(200) | yes | The piece that the failed question is about. The person who handed the inspection in named it. |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, inspection_id` refers to `org.inspections`.

`tenant_id, facility_id, location_id` refers to `org.locations`.

`tenant_id, responsible_id` refers to `identity.memberships`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, facility_id, corrective_work_order_id` refers to `org.work_orders`.

`tenant_id, facility_id, origin_work_order_id` refers to `org.work_orders`.

`tenant_id, facility_id, work_order_id` refers to `org.work_orders`.

## org.guest_links

Places that an administrator opened for requests of people without an account.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `location_id` | uuid | yes |  |
| `definition_ids` | uuid[] | no | The services that the administrator chose. Each one is checked again whenever a guest asks. |
| `code_hash` | bytea | no | The hash of the code in the address. The code itself is shown once and not stored. |
| `created_at` | timestamp with time zone | no |  |
| `expires_at` | timestamp with time zone | yes | Empty for a printed label, which works until somebody revokes it. |
| `revoked_at` | timestamp with time zone | yes |  |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, location_id` refers to `org.locations`.

`tenant_id` refers to `platform.tenants`.

## org.guest_requests

What makes a request one of a guest. The guest has no name and no address here.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no | Stands for the guest where a person with an account would be named. It cannot be turned into the key. |
| `tenant_id` | uuid | no |  |
| `guest_link_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `key_hash` | bytea | no | The hash of the key with which the guest reads the state. The key is not stored. |
| `content_hash` | bytea | no | Shows whether a repeat has the same content. |
| `title` | character varying(200) | no | What the guest wrote. The title of the work can be changed by the organization. |
| `description` | character varying(4000) | no | What the guest wrote. The guest reads this one again. |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, guest_link_id` refers to `org.guest_links`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.hold_rules

When a failed inspection of a procedure holds the batch that it names. Without a row nothing is held.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `procedure_id` (key) | uuid | no |  |
| `trigger` | character varying(50) | no |  |
| `batch_field_id` | uuid | no | The question whose answer names the batch. |
| `product_field_id` | uuid | yes | The question whose answer names the product. |
| `isolation_title` | character varying(200) | no |  |
| `changed_by` | uuid | no | The person in whose name the rule makes the work. |
| `changed_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, procedure_id` refers to `org.procedures`.

`tenant_id` refers to `platform.tenants`.

## org.import_batches

One checked CSV file. The file itself is never kept.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no | The site that the whole file is for. |
| `created_by_membership_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `file_hash` | bytea | no | SHA-256 of the file. With the mapping it recognizes content that was applied before. |
| `mapping_hash` | bytea | no | SHA-256 of the fields that the columns were given. |
| `source_hash` | bytea | no | SHA-256 of the results and of the versions of the records that the check used. |
| `status` | character varying(50) | no | Ready can be applied. Blocked has a faulty row. Expired was cleared by the worker. |
| `row_count` | integer | no |  |
| `valid_count` | integer | no | Rows that become a new record. |
| `invalid_count` | integer | no |  |
| `skipped_count` | integer | no | Rows whose record existed already. It stays as it is. |
| `error_count` | integer | no |  |
| `created_at` | timestamp with time zone | no |  |
| `applied_at` | timestamp with time zone | yes |  |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, created_by_membership_id` refers to `identity.memberships`.

`tenant_id` refers to `platform.tenants`.

## org.import_rows

One row of a file until it is used. A blocked batch has only the rows that are reported.

API: read, add, change. Worker: read, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `batch_id` (key) | uuid | no |  |
| `position` (key) | integer | no | The number of the row in the file. The first one below the headers is 1. |
| `status` | character varying(50) | no |  |
| `data` | jsonb | no | The values, only while the batch is ready. |
| `issues` | jsonb | no | Fields and reasons, without any value of the file. |
| `created_id` | uuid | yes | The location, asset or invitation that the row became. |

`tenant_id, batch_id` refers to `org.import_batches`.

`tenant_id` refers to `platform.tenants`.

## org.inbox_events

What outside systems sent. Source system, kind, key and version are there once (ADR-0076). Entries about a person go with the match (ADR-0081).

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `connector_id` | uuid | no |  |
| `source_system` | character varying(50) | no |  |
| `kind` | character varying(50) | no |  |
| `external_key` | character varying(200) | no |  |
| `external_version` | bigint | no |  |
| `facility_id` | uuid | no |  |
| `payload` | jsonb | no |  |
| `content_hash` | bytea | no | Tells a repeated entry from another content under the same version. |
| `state` | character varying(50) | no |  |
| `attempts` | integer | no |  |
| `last_error` | character varying(50) | yes | The code of the refusal, never its message. |
| `error_fields` | text[] | no |  |
| `received_at` | timestamp with time zone | no |  |
| `applied_at` | timestamp with time zone | yes |  |
| `purchase_order_id` | uuid | yes |  |
| `purchase_order_version` | integer | yes | The version of the order that the entry left. When it moved on, a person changed the order. |
| `version` | integer | no |  |

`tenant_id, connector_id` refers to `org.connectors`.

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, purchase_order_id` refers to `org.purchase_orders`.

## org.inspection_answers

Every answer that was given. A changed answer is a new row, so the table is the history.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `inspection_id` (key) | uuid | no |  |
| `field_id` (key) | uuid | no | A field in the definition of the version. |
| `version` (key) | integer | no |  |
| `content` | jsonb | yes | The answer in the format of the procedures. Empty when the answer was taken back. |
| `answered_by` | uuid | no |  |
| `answered_at` | timestamp with time zone | no |  |

`tenant_id, inspection_id` refers to `org.inspections`.

`tenant_id` refers to `platform.tenants`.

## org.inspection_evidence

Photos, files and signatures of an inspection. No role of the application can delete one.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `inspection_id` | uuid | no |  |
| `field_id` | uuid | no | A field in the definition of the version. |
| `file_id` | uuid | yes | A file of the purpose `Inspection`. Empty when the scan refused the file and its quarantine is over. |
| `original_id` | uuid | yes | The photo of the same field that this one is an edited copy of. The original stays as it was. |
| `note` | character varying(1000) | yes |  |
| `marks` | jsonb | no | What was drawn on an edited copy: arrows, lines and words with their color and their place as parts of the photo. It is written once. |
| `signer_role` | character varying(200) | yes | In which role the person signed, in their own words. It is a drawn signature and no qualified electronic one. |
| `declaration` | character varying(1000) | yes |  |
| `signed_answers_version` | integer | yes | The state of the answers that the signature covers. It counts only while the inspection still has this state. |
| `signed_at` | timestamp with time zone | yes |  |
| `removed_at` | timestamp with time zone | yes | When it was taken away. It then counts for nothing and stays readable. |
| `removed_by` | uuid | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, file_id` refers to `org.files`.

`tenant_id, inspection_id, field_id, original_id` refers to `org.inspection_evidence`.

`tenant_id, inspection_id` refers to `org.inspections`.

`tenant_id` refers to `platform.tenants`.

## org.inspection_program_checkpoints

The checkpoints that the next rounds get. A change replaces them and leaves the rounds that exist as they are.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `program_id` (key) | uuid | no |  |
| `position` (key) | integer | no |  |
| `facility_id` | uuid | no |  |
| `location_id` | uuid | yes |  |
| `asset_id` | uuid | yes |  |
| `procedure_id` | uuid | no | The procedure, without a version. Each round gets the newest one. |
| `assignee_id` | uuid | no |  |
| `hint` | character varying(1000) | yes | How the person finds the place. |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, facility_id, program_id` refers to `org.inspection_programs`.

`tenant_id, facility_id, location_id` refers to `org.locations`.

`tenant_id, assignee_id` refers to `identity.memberships`.

`tenant_id, procedure_id` refers to `org.procedures`.

`tenant_id` refers to `platform.tenants`.

## org.inspection_programs

What makes rounds of one facility again and again. It has a window and its checkpoints in order.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `team_id` | uuid | yes |  |
| `unit` | character varying(50) | no |  |
| `every` | integer | no |  |
| `starts_on` | date | no | The day from which the periods count, by the rules of the maintenance plans. |
| `ends_on` | date | yes | The last day that can be a period. |
| `local_minute` | integer | no | The minute of the day on which the window opens, in the time zone of the program. |
| `time_zone` | character varying(64) | no |  |
| `months` | integer[] | no |  |
| `skipped_days` | date[] | no |  |
| `window_minutes` | integer | no | How long a round can be begun. It is never longer than one period. |
| `is_active` | boolean | no |  |
| `last_on` | date | no | The last period that has its round. No change makes it or an earlier one again. |
| `next_at` | timestamp with time zone | yes | When the worker has to look at the program. Empty while it is not active and after the end. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, team_id` refers to `org.teams`.

`tenant_id` refers to `platform.tenants`.

## org.inspection_reviews

The word of a person that they looked at the document or the video of a step. It proves no qualification and never changes.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `inspection_id` (key) | uuid | no |  |
| `field_id` (key) | uuid | no |  |
| `reviewed_by` (key) | uuid | no |  |
| `document_id` | uuid | yes | The file that the version of the procedure shows at the step. |
| `video_id` | uuid | yes | The video that the version of the procedure shows at the step. |
| `reviewed_at` | timestamp with time zone | no |  |

`tenant_id, inspection_id` refers to `org.inspections`.

`tenant_id` refers to `platform.tenants`.

## org.inspection_round_checkpoints

The checkpoints of one round as they were when it was made.

API: read, add, change. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `round_id` | uuid | no |  |
| `position` | integer | no |  |
| `facility_id` | uuid | no |  |
| `location_id` | uuid | yes |  |
| `asset_id` | uuid | yes |  |
| `procedure_version_id` | uuid | no | The newest version when the round was made. It never changes. |
| `assignee_id` | uuid | no |  |
| `hint` | character varying(1000) | yes |  |
| `outcome` | character varying(50) | yes | Set when it was settled without an inspection: it did not apply or was left out. It then never changes. |
| `outcome_reason` | character varying(1000) | yes | Why, in the words of the person. |
| `outcome_by` | uuid | yes |  |
| `outcome_at` | timestamp with time zone | yes |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, facility_id, round_id` refers to `org.inspection_rounds`.

`tenant_id, facility_id, location_id` refers to `org.locations`.

`tenant_id, assignee_id` refers to `identity.memberships`.

`tenant_id, procedure_version_id` refers to `org.procedure_versions`.

`tenant_id` refers to `platform.tenants`.

## org.inspection_rounds

One round, made by the worker for a period or started by hand. After its end no role of the application can change it.

API: read, add, change. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `program_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `team_id` | uuid | yes |  |
| `period_on` | date | yes | The day of the schedule, once for each program. Empty when a person started the round. |
| `starts_at` | timestamp with time zone | no |  |
| `due_at` | timestamp with time zone | no |  |
| `started_at` | timestamp with time zone | yes | When the first checkpoint was opened or settled. A round without it is missed when its window is over, which is computed and never stored. |
| `finished_at` | timestamp with time zone | yes |  |
| `score` | numeric(5,2) | yes | The mean of the checkpoints that count, in percent, as it was at the end. Empty when none counted. |
| `is_nonconforming` | boolean | yes | Whether an inspection of the round was nonconforming, whatever the score is. Empty until the end. |
| `created_by` | uuid | yes | Who started it by hand. Empty when the worker made it. |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, facility_id, program_id` refers to `org.inspection_programs`.

`tenant_id, facility_id, team_id` refers to `org.teams`.

`tenant_id` refers to `platform.tenants`.

## org.inspections

One filling of a published procedure, for work or on its own. After the hand-in or the cancellation no role of the application can change it.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `procedure_version_id` | uuid | no | The version that it asks. It never changes. |
| `work_order_id` | uuid | yes | Empty when it stands alone. Work has at most one open inspection. Place, asset, person and due time are then those of the work. |
| `round_checkpoint_id` | uuid | yes | The checkpoint of the round that it belongs to. Place, person and due time are then those of the round. |
| `location_id` | uuid | yes |  |
| `asset_id` | uuid | yes |  |
| `assignee_id` | uuid | yes | Who fills an inspection that stands alone. |
| `due_at` | timestamp with time zone | yes |  |
| `status` | character varying(50) | no | `Open`, `HandedIn` or `Cancelled`. Late is computed and never stored. |
| `started_at` | timestamp with time zone | yes |  |
| `handed_in_at` | timestamp with time zone | yes |  |
| `handed_in_by` | uuid | yes |  |
| `score` | numeric(5,2) | yes | In percent, as it was at the hand-in. Empty when no item counted. |
| `is_nonconforming` | boolean | yes | Whether a critical item failed, whatever the score is. Empty until the hand-in. |
| `heading` | jsonb | yes | The names on the print, as they were at the hand-in. It holds no names of persons. Empty until then. |
| `cancelled_at` | timestamp with time zone | yes |  |
| `cancel_reason` | character varying(1000) | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `answers_version` | integer | no | Counts every change of an answer and of its evidence. A signature names it. |
| `version` | integer | no | Counts every change of the inspection, of its answers and of its evidence. |
| `last_control_id` | uuid | yes | The last control that it fills. It then stands alone, with the place of the work. |
| `environment_period_id` | uuid | yes | The period that this form records. A period has at most one live form. |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, facility_id, environment_period_id` refers to `org.environment_periods`.

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, round_checkpoint_id` refers to `org.inspection_round_checkpoints`.

`tenant_id, facility_id, last_control_id` refers to `org.last_controls`.

`tenant_id, facility_id, location_id` refers to `org.locations`.

`tenant_id, assignee_id` refers to `identity.memberships`.

`tenant_id, procedure_version_id` refers to `org.procedure_versions`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, facility_id, work_order_id` refers to `org.work_orders`.

## org.interval_proposals

Another interval for a plan, with its grounds. It changes nothing until a person accepts it (ADR-0084).

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `plan_id` | uuid | no |  |
| `plan_version` | integer | no | Compared again with the acceptance. A plan that changed needs a new proposal. |
| `method` | character varying(50) | no |  |
| `method_version` | integer | no |  |
| `confidence` | character varying(50) | no |  |
| `reason` | character varying(50) | no |  |
| `present_unit` | character varying(50) | no |  |
| `present_every` | integer | no |  |
| `proposed_unit` | character varying(50) | no |  |
| `proposed_every` | integer | no |  |
| `from_at` | timestamp with time zone | no |  |
| `until_at` | timestamp with time zone | no |  |
| `failures` | integer | no |  |
| `present_work_minutes` | integer | no |  |
| `proposed_work_minutes` | integer | no |  |
| `present_downtime_minutes` | integer | no |  |
| `proposed_downtime_minutes` | integer | no |  |
| `planned_work_ids` | uuid[] | no | The work of the plan in the figures. Costs are summed from it for each reader and never stored. |
| `repair_ids` | uuid[] | no | The repairs in the figures. Their type or category can change later. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `state` | character varying(50) | no |  |
| `decision_reason` | character varying(1000) | yes |  |
| `decided_by` | uuid | yes |  |
| `decided_at` | timestamp with time zone | yes |  |
| `version` | integer | no |  |

`tenant_id, plan_id` refers to `org.maintenance_plans`.

`tenant_id` refers to `platform.tenants`.

## org.last_controls

The control that somebody else makes after work was finished. Its result is read from its inspection and is stored nowhere.

API: read, add, change. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `procedure_version_id` | uuid | no | What is asked: the newest version at the finish of the work. |
| `finished_at` | timestamp with time zone | no | The finish of the work that it looks at. One finish asks for one control. |
| `previous_id` | uuid | yes | The failed control that it repeats. One failed control is repeated once. |
| `cancelled_at` | timestamp with time zone | yes | When the work went back or was cancelled before there was a result. |
| `cancel_reason` | character varying(1000) | yes |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, previous_id` refers to `org.last_controls`.

`tenant_id, procedure_version_id` refers to `org.procedure_versions`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, facility_id, work_order_id` refers to `org.work_orders`.

## org.leave_requests

The wish of a person not to work on some days. It holds no reason and no balance, and a waiting one changes nothing in the plan.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `membership_id` | uuid | no |  |
| `first_day` | date | no |  |
| `last_day` | date | no | The last day. It belongs to the leave. |
| `status` | character varying(50) | no |  |
| `absence_id` | uuid | yes | The absence that the approval made. Set exactly while the leave is approved. |
| `decided_by` | uuid | yes | The user who decided. It has no foreign key, like in the audit log. |
| `decided_at` | timestamp with time zone | yes |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, absence_id` refers to `org.absences`.

`tenant_id, membership_id` refers to `identity.memberships`.

## org.ledger_lines

The costs of work orders on their way to an outside ledger. Each line of cost has at most one row (ADR-0081).

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `cost_entry_id` | uuid | no | The line of cost. It is there once, so nothing is booked twice. |
| `connector_id` | uuid | no |  |
| `corrects_id` | uuid | yes | The first line that this one takes back. It is sent only after that line was accepted. |
| `quantity` | numeric(14,3) | no |  |
| `unit` | character varying(50) | no |  |
| `cost_centre` | character varying(50) | yes |  |
| `state` | character varying(50) | no |  |
| `problem` | character varying(50) | yes | The kind of the refusal, never the words of the ledger. |
| `attempts` | integer | no |  |
| `next_try_at` | timestamp with time zone | yes | When a line without an answer is sent again without anybody. |
| `acceptance_number` | character varying(200) | yes | The number that the ledger gave the line. Set exactly for an accepted one. |
| `sent_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `answered_at` | timestamp with time zone | yes |  |
| `version` | integer | no |  |

`tenant_id, connector_id` refers to `org.connectors`.

`tenant_id, facility_id, cost_entry_id` refers to `org.cost_entries`.

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, corrects_id` refers to `org.ledger_lines`.

`tenant_id` refers to `platform.tenants`.

## org.location_labels

Printed codes that lead to a location. A code gives no right.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no | The facility of the location. The code belongs to the facility itself when it has no location. |
| `location_id` | uuid | yes | Empty for the label of the facility itself. |
| `code` | character varying(10) | no | Ten letters and digits without look-alikes. Unique over all organizations. |
| `created_at` | timestamp with time zone | no |  |
| `revoked_at` | timestamp with time zone | yes | Empty while the label is valid. A location has at most one valid label. A revoked one stays, so that its code is refused. |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, location_id` refers to `org.locations`.

## org.locations

Buildings, floors and areas of a site.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no | Never changes. It is part of the parent key, so a parent in another site is impossible. |
| `parent_id` | uuid | yes | Empty when the location is directly below the site. |
| `kind` | character varying(50) | no |  |
| `code` | character varying(50) | no | Unique in the site. |
| `name` | character varying(200) | no |  |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `sample_set_id` | uuid | yes | Set when the record was made as a sample, and never changed. The API can delete such rows only. |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, parent_id` refers to `org.locations`.

`tenant_id, sample_set_id` refers to `identity.sample_sets`.

## org.machine_alarms

The time from the start to the end of an alarm. The same alarm of a machine is open once.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `device_id` | uuid | no |  |
| `code_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `opened_at` | timestamp with time zone | no |  |
| `ended_at` | timestamp with time zone | yes |  |
| `ended_by` | uuid | yes |  |
| `end_reason` | character varying(1000) | yes |  |
| `downtime_id` | uuid | yes | The downtime that the alarm belongs to. It can be one that a person recorded. |
| `opened_downtime` | boolean | no | True when this alarm recorded the downtime, so a machine may end it. |
| `work_order_id` | uuid | yes | The follow-up work. The end of the alarm changes nothing in it. |
| `version` | integer | no |  |

`tenant_id, downtime_id` refers to `org.downtimes`.

`tenant_id, code_id` refers to `org.machine_codes`.

`tenant_id, device_id` refers to `org.machine_devices`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.machine_codes

What the codes of an outside system mean. A code that nobody named has no meaning and opens nothing (ADR-0083).

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `source_system` | character varying(50) | no |  |
| `code` | character varying(50) | no |  |
| `meaning` | character varying(200) | yes |  |
| `is_downtime` | boolean | no | An alarm with this code is a confirmed downtime. It opens a downtime and one follow-up work. |
| `work_type_id` | uuid | yes |  |
| `category_id` | uuid | yes |  |
| `priority` | character varying(50) | yes |  |
| `changed_by` | uuid | yes | The planner who decided last. Null until somebody named the code. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, category_id` refers to `org.request_categories`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_type_id` refers to `org.work_types`.

## org.machine_devices

Which asset a machine of an outside system is.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `source_system` | character varying(50) | no |  |
| `key` | character varying(200) | no | What the outside system calls the machine. Only one device in use has it. |
| `asset_id` | uuid | no |  |
| `is_active` | boolean | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, asset_id` refers to `org.assets`.

## org.machine_events

The messages of machines as they arrived, once for each id. Nothing goes back to a machine.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `source_system` | character varying(50) | no |  |
| `message_id` | character varying(200) | no |  |
| `device_id` | uuid | no |  |
| `code_id` | uuid | no | The code of the message, also when nobody named it yet. |
| `kind` | character varying(50) | no |  |
| `state` | character varying(50) | no |  |
| `occurred_at` | timestamp with time zone | no | The time of the machine. It decides the order, not the arrival. |
| `received_at` | timestamp with time zone | no |  |
| `connector_id` | uuid | no |  |
| `alarm_id` | uuid | yes |  |
| `review` | character varying(50) | yes | Why the message changed nothing and a person has to look at it. |
| `reviewed_by` | uuid | yes |  |
| `reviewed_at` | timestamp with time zone | yes |  |
| `review_note` | character varying(1000) | yes |  |
| `version` | integer | no |  |

`tenant_id, connector_id` refers to `org.connectors`.

`tenant_id, alarm_id` refers to `org.machine_alarms`.

`tenant_id, code_id` refers to `org.machine_codes`.

`tenant_id, device_id` refers to `org.machine_devices`.

## org.maintenance_moves

One move of a period, with its person and its reason. Rows are only added.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `occurrence_id` | uuid | no |  |
| `from_due_at` | timestamp with time zone | no |  |
| `to_due_at` | timestamp with time zone | no |  |
| `reason` | character varying(1000) | no |  |
| `moved_by` | uuid | no |  |
| `moved_at` | timestamp with time zone | no |  |

`tenant_id, occurrence_id` refers to `org.maintenance_occurrences`.

`tenant_id` refers to `platform.tenants`.

## org.maintenance_occurrences

One period of a plan that was made, moved or passed over. The coming ones have no row.

API: read, add, change. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `plan_id` | uuid | no |  |
| `revision_id` | uuid | no |  |
| `period_on` | date | no | The day of the schedule. It names the period, also after a move, and stands once for each plan. |
| `first_due_at` | timestamp with time zone | no | The target of the schedule. Nobody has the right to change it. |
| `due_at` | timestamp with time zone | no | The present target. |
| `state` | character varying(50) | no | Made is set exactly together with the work order. |
| `work_order_id` | uuid | yes |  |

`tenant_id, plan_id, revision_id` refers to `org.maintenance_plan_revisions`.

`tenant_id, plan_id` refers to `org.maintenance_plans`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.maintenance_plan_revisions

What a plan says. A published revision never changes, and a plan has at most one draft.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `plan_id` | uuid | no |  |
| `number` | integer | no | 1, 2, 3 and so on for one plan. The published one with the highest number counts. |
| `title` | character varying(200) | no |  |
| `description` | character varying(4000) | no |  |
| `work_type_id` | uuid | no |  |
| `category_id` | uuid | no |  |
| `priority` | character varying(50) | no |  |
| `estimate_minutes` | integer | no | The estimate of the work, and the length of the window in the conflict check. |
| `assignee_id` | uuid | yes |  |
| `team_id` | uuid | yes |  |
| `department_id` | uuid | yes |  |
| `unit` | character varying(50) | no |  |
| `every` | integer | no | 1 to 365 days, weeks or months. |
| `starts_on` | date | no | The day from which the periods count. A 31st comes back after a short month. |
| `ends_on` | date | yes | The last day that can be a period. |
| `local_minute` | integer | no | The minute of the day of the target, in the time zone of the revision. |
| `time_zone` | character varying(64) | no |  |
| `months` | integer[] | no | The months of the season. Empty means the whole year. |
| `skipped_days` | date[] | no | Days on which there is no period. |
| `warning_days` | integer | no | The work is made this many days before its target. |
| `reason` | character varying(1000) | yes | Why the plan was changed. |
| `published_at` | timestamp with time zone | yes |  |
| `published_by` | uuid | yes | The work of this revision names this person. Set exactly together with the time. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `procedure_id` | uuid | yes | The procedure, without a version. The work of each period gets the newest one. |

`tenant_id, department_id` refers to `org.departments`.

`tenant_id, plan_id` refers to `org.maintenance_plans`.

`tenant_id, assignee_id` refers to `identity.memberships`.

`tenant_id, procedure_id` refers to `org.procedures`.

`tenant_id, category_id` refers to `org.request_categories`.

`tenant_id, team_id` refers to `org.teams`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_type_id` refers to `org.work_types`.

## org.maintenance_plans

The planned maintenance of one asset. A plan goes with its asset, so it has no site of its own.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | no |  |
| `last_on` | date | yes | The last period that was dealt with in order. No revision makes it or an earlier one again. |
| `next_at` | timestamp with time zone | yes | When the worker has to look at the plan. Empty for a draft, a suspended plan and after the end. |
| `suspended_at` | timestamp with time zone | yes | Set while the plan makes no work. The work that exists stays as it is. |
| `suspended_by` | uuid | yes | Empty when the asset or its place went out of use and nobody suspended the plan by hand. |
| `suspension_reason` | character varying(1000) | yes |  |
| `version` | integer | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id` refers to `platform.tenants`.

## org.manual_suggestions

Steps that a server read from the manual of an asset. They change nothing until a person copies them.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | no |  |
| `manual_id` | uuid | no |  |
| `language` | character varying(10) | no |  |
| `state` | character varying(50) | no |  |
| `steps` | jsonb | no | Each step with its page, its quote and whether the quote was compared with the file. Empty unless the server answered. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `procedure_id` | uuid | yes | The one procedure that steps were copied into. |
| `copied_at` | timestamp with time zone | yes |  |
| `version` | integer | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, manual_id` refers to `org.manuals`.

`tenant_id, procedure_id` refers to `org.procedures`.

`tenant_id` refers to `platform.tenants`.

## org.manuals

The manuals of manufacturers. One row is one edition for exactly one manufacturer and model. The app has no right to delete a row (ADR-0086).

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `series_id` | uuid | no | The first edition of the same manual. |
| `title` | character varying(200) | no |  |
| `manufacturer` | character varying(200) | no |  |
| `model` | character varying(200) | no |  |
| `edition` | character varying(200) | no |  |
| `starts_on` | date | no |  |
| `ends_on` | date | yes | The first day on which it is not in force any more. |
| `page_count` | integer | yes | As a person entered it. A step on a later page is dropped. |
| `file_id` | uuid | yes |  |
| `replaced_by_id` | uuid | yes | The next edition. It asks for a review of the drafts, also before that edition starts. |
| `withdrawn_at` | timestamp with time zone | yes |  |
| `withdrawal_reason` | character varying(1000) | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, file_id` refers to `org.files`.

`tenant_id, replaced_by_id` refers to `org.manuals`.

`tenant_id, series_id` refers to `org.manuals`.

`tenant_id` refers to `platform.tenants`.

## org.measurement_alarms

One time that the values were outside the limits, from the first bad reading to the first good one.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `meter_id` | uuid | no |  |
| `limit_id` | uuid | no | The version that was broken. |
| `reading_id` | uuid | no |  |
| `work_order_id` | uuid | yes | The corrective work. Empty when the limit makes none, or when none could be made. |
| `started_at` | timestamp with time zone | no | When the first bad value was read. |
| `opened_at` | timestamp with time zone | no |  |
| `ending_reading_id` | uuid | yes |  |
| `ended_at` | timestamp with time zone | yes | When the first good value was read. A measurement has at most one alarm without it. The work goes on. |

`tenant_id, meter_id, limit_id` refers to `org.measurement_limits`.

`tenant_id, meter_id, ending_reading_id` refers to `org.meter_readings`.

`tenant_id, meter_id, reading_id` refers to `org.meter_readings`.

`tenant_id, meter_id` refers to `org.meters`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.measurement_definitions

Makes a gauge a measurement: a value that is held against limits.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `meter_id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `kind` | character varying(50) | no | What is measured, for example a voltage. Free text. |
| `decimals` | integer | no | So many decimals a value can have. |
| `device_id` | uuid | yes | The asset with which people measure. |
| `reviews_invalid_device` | boolean | no | Whether a reading waits when the device is out of use or its calibration ended. |

`tenant_id, device_id` refers to `org.assets`.

`tenant_id, meter_id` refers to `org.meters`.

## org.measurement_limits

A version of the limits. Rows are only added, and a reading is judged by the version of its own time.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `meter_id` | uuid | no |  |
| `number` | integer | no | 1, 2, 3 and so on for one measurement. |
| `valid_from` | timestamp with time zone | no | It counts for readings from this moment on. Never before the version was added. |
| `operator` | character varying(50) | no |  |
| `lower` | numeric(18,4) | yes |  |
| `upper` | numeric(18,4) | yes |  |
| `makes_work` | boolean | no |  |
| `title` | character varying(200) | yes | The title of the corrective work. Set exactly together with makes_work. |
| `priority` | character varying(50) | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, meter_id` refers to `org.meters`.

## org.measurement_reviews

The decision about a reading of a device that was not valid. Rows are only added.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `reading_id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `is_accepted` | boolean | no |  |
| `reason` | character varying(1000) | no |  |
| `decided_by` | uuid | no |  |
| `decided_at` | timestamp with time zone | no |  |

`tenant_id, reading_id` refers to `org.meter_readings`.

## org.messages

What was written. A message is only added. The worker has no right on this table, so no text reaches a mail.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `conversation_id` | uuid | no |  |
| `sequence` | bigint | no | Counts from 1 inside its conversation. A client that was away asks for what follows its last number. |
| `author_id` | uuid | no |  |
| `text` | character varying(2000) | no |  |
| `mentioned_ids` | uuid[] | no | The memberships of the people it names. |
| `work_order_id` | uuid | yes | A link to work. Whoever may not see the work sees only that there is a link. |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, conversation_id` refers to `org.conversations`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.meter_crossings

One time that a rule was met. It makes one work order.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `rule_id` | uuid | no |  |
| `period` | integer | no | 1, 2, 3 and so on for one rule. Each number exists once, so no crossing makes two work orders. |
| `reading_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `crossed_at` | timestamp with time zone | no |  |
| `ended_at` | timestamp with time zone | yes | When the value was good again, or the rule was taken out of use. Always empty for EveryUse. |

`tenant_id, reading_id` refers to `org.meter_readings`.

`tenant_id, rule_id` refers to `org.meter_rules`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.meter_reading_tasks

Work that asks for a reading. It never begins a period of use, and a meter has at most one without an answer.

API: read, change. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `meter_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `asked_at` | timestamp with time zone | no |  |
| `answered_at` | timestamp with time zone | yes |  |

`tenant_id, meter_id` refers to `org.meters`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.meter_readings

The history of a meter. A line is only added.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `meter_id` | uuid | no |  |
| `kind` | character varying(50) | no | A reading, or a reset after which the counter starts again. |
| `epoch` | integer | no | The number of resets before it. The use of all epochs is added up. |
| `value` | numeric(18,4) | no |  |
| `observed_at` | timestamp with time zone | no | When the meter was read. It can be long before recorded_at. |
| `recorded_at` | timestamp with time zone | no |  |
| `recorded_by` | uuid | no |  |
| `work_order_id` | uuid | yes | The work during which it was read. For maintenance, this value begins the next period of use. |
| `corrects_id` | uuid | yes | The line whose place it takes. That one no longer counts, and it can be corrected only once. |
| `reason` | character varying(1000) | yes | Set exactly for a correction and a reset. |
| `device_id` | uuid | yes | The measuring device that the measurement named at that time. |
| `external_id` | character varying(200) | yes | The name of the reading there. The pair exists once for each meter, so a message is not handled twice. |
| `origin` | character varying(50) | yes | The system that sent it, as the sender says. It proves nothing. Empty for a reading that a person typed in. |
| `review_reason` | character varying(50) | yes | Why it waits for a planner. It counts only after a decision that accepts it. |

`tenant_id, device_id` refers to `org.assets`.

`tenant_id, meter_id, corrects_id` refers to `org.meter_readings`.

`tenant_id, meter_id` refers to `org.meters`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.meter_rules

Which value of a meter makes work, and what the work says.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `meter_id` | uuid | no |  |
| `condition` | character varying(50) | no |  |
| `threshold` | numeric(18,4) | no | The limit, or for EveryUse the units of use between two maintenances. |
| `start_value` | numeric(18,4) | yes | Only for EveryUse: the counter at the last maintenance, as a planner named it. Later finished work counts instead. |
| `start_epoch` | integer | no | The number of resets when the start was named. |
| `start_set_at` | timestamp with time zone | no |  |
| `title` | character varying(200) | no |  |
| `description` | character varying(4000) | no |  |
| `work_type_id` | uuid | no |  |
| `category_id` | uuid | yes |  |
| `priority` | character varying(50) | no |  |
| `team_id` | uuid | no |  |
| `is_active` | boolean | no |  |
| `version` | integer | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `changed_by` | uuid | no |  |

`tenant_id, meter_id` refers to `org.meters`.

`tenant_id, category_id` refers to `org.request_categories`.

`tenant_id, team_id` refers to `org.teams`.

`tenant_id, work_type_id` refers to `org.work_types`.

## org.meters

What is measured on one asset or, for a measurement, at one location. A meter goes with its place, so it has no site of its own.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | yes |  |
| `name` | character varying(200) | no |  |
| `unit` | character varying(20) | no | Never changes, because the history is written in it. |
| `kind` | character varying(50) | no | A counter only rises, a gauge shows a value of the moment. Never changes. |
| `interval_days` | integer | no | So many days after a present reading the next one is due. |
| `reading_title` | character varying(200) | no | The title of the work that asks for a reading. |
| `reading_work_type_id` | uuid | no |  |
| `reading_team_id` | uuid | no |  |
| `next_reading_at` | timestamp with time zone | no |  |
| `ask_at` | timestamp with time zone | yes | When the worker looks whether it has to ask for a reading. Empty for a meter out of use. |
| `epoch` | integer | no | How often the counter was reset. |
| `is_active` | boolean | no |  |
| `version` | integer | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `changed_by` | uuid | no | The work that asks for a reading names this person. |
| `location_id` | uuid | yes | The building, floor or area. Set exactly when asset_id is empty, and only for a measurement. |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, location_id` refers to `org.locations`.

`tenant_id, reading_team_id` refers to `org.teams`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, reading_work_type_id` refers to `org.work_types`.

## org.notification_preferences

What a person wants to be told in one organization. Without a row everything is on. A person reads only their own row.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `user_id` (key) | uuid | no |  |
| `comments` | boolean | no |  |
| `mentions` | boolean | no |  |
| `overdue` | boolean | no | Reminders, and promised times that come near or are over. |
| `status` | boolean | no |  |
| `email` | boolean | no | Whether each notification also goes out by mail. |
| `stock` | boolean | no | Parts that run low. On for every row from before this choice existed. |
| `email_comments` | boolean | no |  |
| `email_mentions` | boolean | no |  |
| `email_messages` | boolean | no | This and the other `email_` columns choose which notifications also come by mail. `email` turns all of them off. |
| `email_overdue` | boolean | no |  |
| `email_status` | boolean | no |  |
| `messages` | character varying(50) | no | Which messages make a notification: `All`, `Direct`, `Mentions` or `Silent`. |

`tenant_id` refers to `platform.tenants`.

## org.notifications

One row for each person and event. It holds no text, because the text is made from the present state and rights. A person reads only their own rows.

API: read, change. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `user_id` | uuid | no |  |
| `work_order_id` | uuid | yes | Empty exactly when the event is about a file, a finding, a leave, a control, a certificate, a round of cleaning, low stock, a vendor, a conversation, a patrol or a security incident. |
| `kind` | character varying(50) | no | Why the person is told. It decides about the text, the preference and the link. |
| `event_key` | character varying(200) | no | Names the event. Unique for each person, so a second delivery adds nothing. |
| `actor_id` | uuid | yes | The user who caused the event. Empty for the system. |
| `created_at` | timestamp with time zone | no |  |
| `read_at` | timestamp with time zone | yes |  |
| `file_id` | uuid | yes | A file that was refused. It has no foreign key, because the record goes at the end of the quarantine. |
| `finding_id` | uuid | yes | Set exactly when the event is about a finding. |
| `round_id` | uuid | yes |  |
| `certificate_id` | uuid | yes | Set exactly when the event is about a certificate. |
| `control_plan_id` | uuid | yes | Set exactly when the event is about a control. |
| `proposal_id` | uuid | yes | The proposed order. Set exactly when the notification is about low stock. |
| `leave_request_id` | uuid | yes | Set exactly when the event is about a leave. The notification goes with the leave. |
| `conversation_id` | uuid | yes | The conversation of a message. Neither the message nor its text is named. |
| `vendor_id` | uuid | yes | The vendor. Set exactly when the notification is about the end of a document or a contract. |
| `incident_id` | uuid | yes | Set exactly when the event is about a security incident. The row never has its words. |
| `patrol_round_id` | uuid | yes | Set exactly when the event is about a patrol. |
| `environment_obligation_id` | uuid | yes |  |

`tenant_id, certificate_id` refers to `org.certificates`.

`tenant_id, round_id` refers to `org.cleaning_rounds`.

`tenant_id, control_plan_id` refers to `org.control_plans`.

`tenant_id, conversation_id` refers to `org.conversations`.

`tenant_id, environment_obligation_id` refers to `org.environment_obligations`.

`tenant_id, finding_id` refers to `org.findings`.

`tenant_id, leave_request_id` refers to `org.leave_requests`.

`tenant_id, patrol_round_id` refers to `org.patrol_rounds`.

`tenant_id, incident_id` refers to `org.security_incidents`.

`tenant_id, proposal_id` refers to `org.stock_proposals`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.outside_availabilities

When a person is away by the word of an outside system. It holds no reason.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `starts_at` | timestamp with time zone | no |  |
| `ends_at` | timestamp with time zone | no |  |
| `state` | character varying(50) | no |  |
| `tenant_id` | uuid | no |  |
| `outside_person_id` | uuid | no |  |
| `membership_id` | uuid | no |  |
| `source_system` | character varying(50) | no |  |
| `record_key` | character varying(200) | no |  |
| `review` | character varying(50) | no | What a planner decided about an entry that does not fit. Our own plan never changes by it. |
| `conflict` | character varying(50) | yes | What of our own plan the entry does not fit. Null when it fits. |
| `decided_by` | uuid | yes |  |
| `decided_at` | timestamp with time zone | yes |  |
| `received_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, outside_person_id, membership_id` refers to `org.outside_people`.

## org.outside_certificates

Which proof of a skill an outside system knows. It holds no document and no result.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `skill_id` | uuid | no |  |
| `valid_from` | date | no |  |
| `valid_until` | date | yes |  |
| `is_withdrawn` | boolean | no |  |
| `tenant_id` | uuid | no |  |
| `outside_person_id` | uuid | no |  |
| `membership_id` | uuid | no |  |
| `source_system` | character varying(50) | no |  |
| `record_key` | character varying(200) | no |  |
| `review` | character varying(50) | no | An entry that nobody accepted takes a proof away and never gives one. |
| `conflict` | character varying(50) | yes | Set when our own proofs count on other days. |
| `decided_by` | uuid | yes |  |
| `decided_at` | timestamp with time zone | yes |  |
| `received_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, outside_person_id, membership_id` refers to `org.outside_people`.

`tenant_id, skill_id` refers to `org.skills`.

## org.outside_people

Which member the number of an outside system for people means. An administrator matches them (ADR-0081).

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `source_system` | character varying(50) | no |  |
| `outside_id` | character varying(200) | no |  |
| `membership_id` | uuid | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, membership_id` refers to `identity.memberships`.

## org.part_assets

The assets that use a part.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `part_id` (key) | uuid | no |  |
| `asset_id` (key) | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, part_id` refers to `org.parts`.

`tenant_id` refers to `platform.tenants`.

## org.part_equivalents

Other parts that can stand in for a part, with the reason. People read it; nothing is exchanged by itself.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `part_id` (key) | uuid | no |  |
| `equivalent_id` (key) | uuid | no |  |
| `reason` | character varying(1000) | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, equivalent_id` refers to `org.parts`.

`tenant_id, part_id` refers to `org.parts`.

`tenant_id` refers to `platform.tenants`.

## org.part_needs

What work needs of a part. It takes nothing from any bin.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `work_order_id` (key) | uuid | no |  |
| `part_id` (key) | uuid | no |  |
| `quantity` | numeric(14,3) | no | Zero when the work does not need the part any more. |
| `changed_by` | uuid | no |  |
| `changed_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `needs_serial` | boolean | no | An issue has to name the serial number of each piece. |
| `spare_quantity` | numeric(14,3) | no | What the person takes along as well. |

`tenant_id, part_id` refers to `org.parts`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.parts

The catalogue of spare parts and consumables. It belongs to the organization; the stock is held per bin.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `sku` | character varying(50) | no |  |
| `normalized_sku` | character varying(50) | no | The SKU in capitals. It makes two parts that differ only in the case of their letters impossible. |
| `name` | character varying(200) | no |  |
| `category` | character varying(200) | yes |  |
| `barcode` | character varying(200) | yes | What a scanner reads. A scan only looks the part up. |
| `unit` | character varying(50) | no | What a quantity counts. The application says which units can be divided. It stays once the ledger has a line. |
| `properties` | jsonb | no | Technical properties as pairs of a short name and a value. |
| `supplier_code` | character varying(200) | yes |  |
| `supplier_name` | character varying(200) | yes | Plain text. It is not a link to a vendor. |
| `lead_time_days` | integer | yes |  |
| `minimum_stock` | numeric(14,3) | yes | What should always be there. The three levels hold for each warehouse. |
| `maximum_stock` | numeric(14,3) | yes | The target that a proposed order fills up to. |
| `reorder_point` | numeric(14,3) | yes | Below it the worker proposes an order. Empty when nobody wants proposals. |
| `unit_cost` | numeric(14,4) | yes | The present cost of a unit. Only shown to people with the right to see costs. |
| `currency` | character varying(3) | yes |  |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.patrol_misses

The points that were not visited in time. The key lets each point be raised once.

API: read, add. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `checkpoint_id` (key) | uuid | no |  |
| `facility_id` | uuid | no |  |
| `reason` | character varying(50) | no | `NotVisited`, or `LeftOut` when somebody gave a reason. |
| `raised_at` | timestamp with time zone | no |  |

`tenant_id, facility_id, checkpoint_id` refers to `org.inspection_round_checkpoints`.

`tenant_id` refers to `platform.tenants`.

## org.patrol_programs

What a patrol route says besides its rounds. A program of inspections with a row here is a patrol route.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `program_id` (key) | uuid | no |  |
| `facility_id` | uuid | no |  |
| `shift` | character varying(200) | no | The name of the shift that walks the route. It does not point to a shift of persons. |

`tenant_id, facility_id, program_id` refers to `org.inspection_programs`.

`tenant_id` refers to `platform.tenants`.

## org.patrol_rounds

What stands beside a patrol, as it was when the patrol was made.

API: read, add, change. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `round_id` (key) | uuid | no |  |
| `facility_id` | uuid | no |  |
| `shift` | character varying(200) | no |  |
| `notice_at` | timestamp with time zone | yes | When the worker looks for points that nobody visited. Empty after that. |

`tenant_id, facility_id, round_id` refers to `org.inspection_rounds`.

`tenant_id` refers to `platform.tenants`.

## org.patrol_visits

Who read the label of a point, and when. The first one stays. No position is stored.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `checkpoint_id` (key) | uuid | no |  |
| `facility_id` | uuid | no |  |
| `visited_by` | uuid | no |  |
| `visited_at` | timestamp with time zone | no |  |

`tenant_id, facility_id, checkpoint_id` refers to `org.inspection_round_checkpoints`.

`tenant_id` refers to `platform.tenants`.

## org.place_centers

The center of a facility or an asset. The place of a person is compared with it.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | yes |  |
| `asset_id` | uuid | yes |  |
| `latitude` | double precision | no |  |
| `longitude` | double precision | no |  |
| `version` | integer | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

## org.place_checks

The result of comparing a place with a center. The position itself is not stored.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `field_rule_version_id` | uuid | no |  |
| `condition_id` | uuid | no | A condition in the definition of the version. |
| `target_id` | uuid | no | The asset or the facility whose center was compared. The check counts only while the work still has it. No foreign key. |
| `checked_by` | uuid | no |  |
| `checked_at` | timestamp with time zone | no |  |
| `measured_at` | timestamp with time zone | yes | Personal data. Empty after `keep_until`, and when the data of the person is cleared. The same holds for the accuracy and the distance. |
| `accuracy_meters` | double precision | yes |  |
| `distance_meters` | double precision | yes |  |
| `radius_meters` | integer | no |  |
| `outcome` | character varying(50) | no |  |
| `keep_until` | timestamp with time zone | no | When the worker empties the measurement. The outcome stays. |
| `reviewed_by` | uuid | yes |  |
| `reviewed_at` | timestamp with time zone | yes |  |
| `is_accepted` | boolean | yes |  |
| `review_reason` | character varying(1000) | yes |  |

`tenant_id, field_rule_version_id` refers to `org.field_rule_versions`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.presences

When a live connection of a person last gave a sign. It says nothing about the duty.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `user_id` (key) | uuid | no |  |
| `last_seen_at` | timestamp with time zone | no | After 90 seconds without a new sign the person counts as not connected. |

`tenant_id` refers to `platform.tenants`.

## org.procedure_files

Which files a procedure has for its draft and its versions. A copy of a procedure has rows of its own for the same files.

API: read, add, delete. Worker: read, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `procedure_id` (key) | uuid | no |  |
| `file_id` (key) | uuid | no | A file of the purpose `Procedure`. It goes with the last procedure that has it. |

`tenant_id, file_id` refers to `org.files`.

`tenant_id, procedure_id` refers to `org.procedures`.

`tenant_id` refers to `platform.tenants`.

## org.procedure_sources

Which manual, page and quote a step of a procedure came from.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `procedure_id` (key) | uuid | no |  |
| `field_id` (key) | uuid | no | The step in the definition of the procedure. It has no foreign key, because the definition is one value. A source without its step counts for nothing. |
| `manual_id` | uuid | no |  |
| `page` | integer | no |  |
| `quote` | character varying(1000) | no |  |
| `is_quote_checked` | boolean | no | False means that nobody compared the quote with the file. |
| `reviewed_at` | timestamp with time zone | yes | When a person confirmed the step after the manual ended. Emptied when the manual is replaced or withdrawn after that. |
| `reviewed_by` | uuid | yes |  |

`tenant_id, manual_id` refers to `org.manuals`.

`tenant_id, procedure_id` refers to `org.procedures`.

`tenant_id` refers to `platform.tenants`.

## org.procedure_version_files

Which files a published version uses. No role of the application has the right to change or delete a row, so the file stays.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `version_id` (key) | uuid | no |  |
| `file_id` (key) | uuid | no | A file that the procedure of the version has. |
| `procedure_id` | uuid | no |  |

`tenant_id, procedure_id, file_id` refers to `org.procedure_files`.

`tenant_id, procedure_id, version_id` refers to `org.procedure_versions`.

`tenant_id` refers to `platform.tenants`.

## org.procedure_versions

What was published. The application can add and read a version. No role of it has the right to change or delete one.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `procedure_id` | uuid | no |  |
| `number` | integer | no | 1, 2, 3 and so on for one procedure. |
| `title` | character varying(200) | no | The title of the procedure when the version was published. |
| `description` | character varying(4000) | no | The description of the procedure when the version was published. |
| `definition` | jsonb | no | Sections, fields and conditions with the number of their format, without faults. |
| `published_at` | timestamp with time zone | no |  |

`tenant_id, procedure_id` refers to `org.procedures`.

`tenant_id` refers to `platform.tenants`.

## org.procedures

The procedures of the library, each with its one draft. An archived one stays, because there is no right to delete it.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `code` | character varying(50) | no | Unique in the organization. Tells two procedures with the same title apart. |
| `title` | character varying(200) | no |  |
| `description` | character varying(4000) | no |  |
| `sector` | character varying(50) | yes |  |
| `sub_sector` | character varying(200) | yes | A free text that narrows the sector. |
| `asset_category_id` | uuid | yes | The kind of equipment that the procedure is made for. |
| `work_type_id` | uuid | yes |  |
| `draft` | jsonb | no | Sections, fields and conditions with the number of their format. It can have faults. |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no | Counts every change of the procedure and of its draft. |
| `gallery_code` | character varying(50) | yes | The ready form that the procedure was copied from. Empty for every other procedure. The application has no right to change it. |
| `gallery_version` | integer | yes | The version of the ready form at the moment of the copy. |

`tenant_id, asset_category_id` refers to `org.asset_categories`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_type_id` refers to `org.work_types`.

## org.production_records

The amounts of one period of production, as a person entered them. Null means not known, never zero.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `asset_id` | uuid | no |  |
| `started_at` | timestamp with time zone | no |  |
| `ended_at` | timestamp with time zone | no |  |
| `planned_minutes` | integer | yes |  |
| `produced` | numeric(18,4) | yes |  |
| `good` | numeric(18,4) | yes |  |
| `ideal_per_hour` | numeric(18,4) | yes |  |
| `unit` | character varying(50) | no |  |
| `recorded_by` | uuid | no |  |
| `recorded_at` | timestamp with time zone | no |  |
| `withdrawn_at` | timestamp with time zone | yes | A wrong record is withdrawn and stays in the list. It does not count any more. |
| `withdrawn_by` | uuid | yes |  |
| `withdrawal_reason` | character varying(1000) | yes |  |
| `version` | integer | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id` refers to `platform.tenants`.

## org.purchase_order_counters

The last number of an order for each organization and year.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `year` (key) | integer | no |  |
| `last` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.purchase_order_lines

The lines of a version with a copy of the price. They stay once the version was submitted.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `order_id` | uuid | no |  |
| `version_number` | integer | no |  |
| `position` | integer | no |  |
| `part_id` | uuid | no |  |
| `sku` | character varying(50) | no |  |
| `part_name` | character varying(200) | no |  |
| `unit` | character varying(50) | no |  |
| `request_id` | uuid | yes |  |
| `quote_line_id` | uuid | yes | The offer that the price was copied from. |
| `vendor_code` | character varying(200) | yes |  |
| `quantity` | numeric(14,3) | no |  |
| `pack_size` | numeric(14,3) | no |  |
| `pack_price` | numeric(16,4) | no |  |
| `discount_percent` | numeric(5,2) | no |  |
| `tax_percent` | numeric(5,2) | no |  |
| `carriage` | numeric(16,2) | no |  |
| `delivery_days` | integer | yes |  |
| `net` | numeric(16,2) | no | Rounded to the cent. The totals of the version are sums of rounded lines. |
| `tax` | numeric(16,2) | no |  |
| `gross` | numeric(16,2) | no |  |

`tenant_id, part_id` refers to `org.parts`.

`tenant_id, order_id, version_number` refers to `org.purchase_order_versions`.

`tenant_id, part_id, request_id` refers to `org.purchase_requests`.

`tenant_id, part_id, quote_line_id` refers to `org.quote_lines`.

`tenant_id` refers to `platform.tenants`.

## org.purchase_order_updates

What the vendor answered, in the portal or by other ways.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `vendor_id` | uuid | no |  |
| `order_id` | uuid | no |  |
| `version_number` | integer | no |  |
| `kind` | character varying(50) | no |  |
| `source` | character varying(50) | no |  |
| `text` | character varying(1000) | yes |  |
| `expected_on` | date | yes |  |
| `recorded_by` | uuid | no |  |
| `recorded_at` | timestamp with time zone | no |  |

`tenant_id, order_id, version_number` refers to `org.purchase_order_versions`.

`tenant_id, vendor_id, order_id` refers to `org.purchase_orders`.

`tenant_id` refers to `platform.tenants`.

## org.purchase_order_versions

The versions of an order with their addresses, totals and decision. A decided version never changes.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `order_id` (key) | uuid | no |  |
| `number` (key) | integer | no |  |
| `currency` | character varying(3) | no |  |
| `delivery_address` | character varying(1000) | no |  |
| `invoice_address` | character varying(1000) | no |  |
| `note` | character varying(2000) | yes |  |
| `net_total` | numeric(16,2) | no |  |
| `tax_total` | numeric(16,2) | no |  |
| `gross_total` | numeric(16,2) | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `submitted_by` | uuid | yes |  |
| `submitted_at` | timestamp with time zone | yes |  |
| `decision` | character varying(50) | yes |  |
| `decided_by` | uuid | yes | Never the person who wrote or submitted the version. |
| `decided_at` | timestamp with time zone | yes |  |
| `decision_reason` | character varying(1000) | yes |  |

`tenant_id, order_id` refers to `org.purchase_orders`.

`tenant_id` refers to `platform.tenants`.

## org.purchase_orders

The orders. What was agreed stands in their versions.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `warehouse_id` | uuid | no |  |
| `queue_id` | uuid | yes |  |
| `vendor_id` | uuid | no |  |
| `year` | integer | no |  |
| `sequence` | integer | no |  |
| `state` | character varying(50) | no |  |
| `current_version` | integer | no |  |
| `sent_version` | integer | yes | The version that the vendor sees. It stays while a newer version is a draft, and then the vendor sees none. |
| `sent_at` | timestamp with time zone | yes |  |
| `closed_at` | timestamp with time zone | yes |  |
| `close_reason` | character varying(1000) | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no | Counts every change of the record. It is not the number of the version of the order. |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, queue_id` refers to `org.purchase_queues`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

`tenant_id, facility_id, warehouse_id` refers to `org.warehouses`.

## org.purchase_queue_categories

The categories of requests that lead to a queue. A category has one queue at a site.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `facility_id` (key) | uuid | no |  |
| `category_id` (key) | uuid | no |  |
| `queue_id` | uuid | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, queue_id` refers to `org.purchase_queues`.

`tenant_id, category_id` refers to `org.request_categories`.

`tenant_id` refers to `platform.tenants`.

## org.purchase_queue_members

The purchasers who see and handle a queue.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `queue_id` (key) | uuid | no |  |
| `membership_id` (key) | uuid | no |  |

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id, queue_id` refers to `org.purchase_queues`.

`tenant_id` refers to `platform.tenants`.

## org.purchase_queues

The purchasing queues of a site: general, maintenance and production.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `name` | character varying(200) | no |  |
| `is_active` | boolean | no |  |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

## org.purchase_receipt_lines

What a receipt booked, with the movement in the ledger of the stock. Goods that left count below zero.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `receipt_id` | uuid | no |  |
| `order_id` | uuid | no |  |
| `version_number` | integer | no |  |
| `order_line_id` | uuid | no |  |
| `part_id` | uuid | no |  |
| `movement_id` | uuid | no |  |
| `quantity` | numeric(14,3) | no |  |
| `source_line_id` | uuid | yes |  |

`tenant_id, order_id, version_number, part_id, order_line_id` refers to `org.purchase_order_lines`.

`tenant_id, facility_id, order_line_id, source_line_id` refers to `org.purchase_receipt_lines`.

`tenant_id, facility_id, order_id, version_number, receipt_id` refers to `org.purchase_receipts`.

`tenant_id, facility_id, part_id, movement_id` refers to `org.stock_movements`.

`tenant_id` refers to `platform.tenants`.

## org.purchase_receipts

Goods that arrived, went back or were booked by mistake. Rows are only added.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `order_id` | uuid | no |  |
| `version_number` | integer | no |  |
| `kind` | character varying(50) | no |  |
| `source_id` | uuid | yes | The receipt that this return or reversal belongs to. |
| `delivery_note` | character varying(200) | yes |  |
| `reason` | character varying(1000) | yes |  |
| `recorded_by` | uuid | no |  |
| `recorded_at` | timestamp with time zone | no |  |

`tenant_id, order_id, version_number` refers to `org.purchase_order_versions`.

`tenant_id, facility_id, order_id` refers to `org.purchase_orders`.

`tenant_id, facility_id, order_id, version_number, source_id` refers to `org.purchase_receipts`.

`tenant_id` refers to `platform.tenants`.

## org.purchase_requests

What somebody wants to have bought. One order at most takes a request.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `queue_id` | uuid | yes | Null when the site has no queue that fits. Then purchasers without a queue handle the request. |
| `part_id` | uuid | no |  |
| `quantity` | numeric(14,3) | no |  |
| `warehouse_id` | uuid | yes |  |
| `work_order_id` | uuid | yes |  |
| `stock_proposal_id` | uuid | yes | Set when an accepted proposal of the store made the request. |
| `vendor_id` | uuid | yes |  |
| `needed_on` | date | yes |  |
| `note` | character varying(2000) | yes |  |
| `state` | character varying(50) | no |  |
| `order_id` | uuid | yes | The order that took the request. Set exactly while the request is ordered. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `cancel_reason` | character varying(1000) | yes |  |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, part_id` refers to `org.parts`.

`tenant_id, facility_id, order_id` refers to `org.purchase_orders`.

`tenant_id, facility_id, queue_id` refers to `org.purchase_queues`.

`tenant_id, facility_id, stock_proposal_id` refers to `org.stock_proposals`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

`tenant_id, facility_id, warehouse_id` refers to `org.warehouses`.

`tenant_id, facility_id, work_order_id` refers to `org.work_orders`.

## org.qualifications

The proof that a person has a skill. A renewal is a new row.

API: read, add, change, delete. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `membership_id` | uuid | no |  |
| `skill_id` | uuid | no |  |
| `valid_from` | date | no | The first day, in the time zone of the site where the work is. |
| `valid_until` | date | yes | The last day. Empty when the qualification does not end. |
| `file_id` | uuid | yes | The document. Empty while nobody has added one. |
| `created_by` | uuid | no | The user who added it. It has no foreign key, like in the audit log. |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, file_id` refers to `org.files`.

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id, skill_id` refers to `org.skills`.

## org.quality_hold_decisions

The one decision about a held batch. Until there is a row, the batch is held.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `hold_id` (key) | uuid | no |  |
| `outcome` | character varying(50) | no |  |
| `reason` | character varying(1000) | no |  |
| `decided_by` | uuid | no |  |
| `decided_at` | timestamp with time zone | no |  |

`tenant_id, hold_id` refers to `org.quality_holds`.

`tenant_id` refers to `platform.tenants`.

## org.quality_hold_isolations

Somebody saw that the batch stands apart. There is at most one for each case, and it releases nothing.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `hold_id` (key) | uuid | no |  |
| `place` | character varying(200) | no |  |
| `note` | character varying(1000) | yes |  |
| `confirmed_by` | uuid | no |  |
| `confirmed_at` | timestamp with time zone | no |  |

`tenant_id, hold_id` refers to `org.quality_holds`.

`tenant_id` refers to `platform.tenants`.

## org.quality_holds

A batch that waits for a decision about its quality. An inspection makes at most one. The row never changes.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `inspection_id` | uuid | no |  |
| `product` | character varying(4000) | yes |  |
| `batch` | character varying(4000) | yes | As the inspection named it. Empty when the question was not answered. |
| `isolation_work_order_id` | uuid | yes | The work to put the batch apart. Its state says nothing about the batch. |
| `opened_at` | timestamp with time zone | no |  |

`tenant_id, facility_id, inspection_id` refers to `org.inspections`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, facility_id, isolation_work_order_id` refers to `org.work_orders`.

## org.quick_parts

Which part an outside code of a supplier means at one store. Each catalogue replaces the rows of the one before.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `source_system` | character varying(50) | no |  |
| `facility_id` | uuid | no |  |
| `warehouse_id` | uuid | no |  |
| `vendor_id` | uuid | no |  |
| `part_id` | uuid | no |  |
| `outside_code` | character varying(200) | no |  |
| `maker_code` | character varying(200) | yes |  |
| `variant` | character varying(200) | yes |  |
| `quote_line_id` | uuid | no |  |
| `stock_quantity` | numeric(14,3) | yes |  |
| `stock_at` | timestamp with time zone | yes | The time of the figure in the outside system. A figure is information and reserves nothing. |
| `updated_at` | timestamp with time zone | no |  |

`tenant_id, part_id` refers to `org.parts`.

`tenant_id, part_id, quote_line_id` refers to `org.quote_lines`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

`tenant_id, facility_id, warehouse_id` refers to `org.warehouses`.

## org.quote_lines

Leads the product code of a vendor to an own part, with its price. A line never changes.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `vendor_id` | uuid | no |  |
| `offer_id` | uuid | no |  |
| `part_id` | uuid | no |  |
| `vendor_code` | character varying(200) | no |  |
| `pack_size` | numeric(14,3) | no | How much of the unit of the part one pack holds. |
| `pack_price` | numeric(16,4) | no | The price of one pack before the discount and without tax. |
| `discount_percent` | numeric(5,2) | no |  |
| `tax_percent` | numeric(5,2) | no |  |
| `carriage` | numeric(16,2) | no | What the delivery of the line costs without tax, however many packs it has. |
| `delivery_days` | integer | yes |  |

`tenant_id, part_id` refers to `org.parts`.

`tenant_id, vendor_id, offer_id` refers to `org.supplier_offers`.

`tenant_id` refers to `platform.tenants`.

## org.report_runs

Deliveries of planned reports, one for each recipient and period. They keep no file (ADR-0073).

API: read, change. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `schedule_id` | uuid | no |  |
| `owner_id` | uuid | no | The person who planned it. |
| `recipient_id` | uuid | no | The only person who can open the file. |
| `name` | character varying(200) | no |  |
| `report_id` | character varying(50) | no |  |
| `filter` | jsonb | no | The filter with the days of the period. The file is written from it at the download. |
| `format` | character varying(50) | no |  |
| `period_from` | date | no |  |
| `period_to` | date | no |  |
| `state` | character varying(50) | no |  |
| `attempts` | integer | no | How often the message was tried. |
| `last_error` | character varying(200) | yes | The kind of the last failure, never its message. |
| `next_try_at` | timestamp with time zone | yes | When a failed delivery is tried again without anybody. |
| `created_at` | timestamp with time zone | no |  |
| `sent_at` | timestamp with time zone | yes |  |
| `expires_at` | timestamp with time zone | yes | The end of the link. |
| `downloaded_at` | timestamp with time zone | yes | The first time that the recipient opened the file. |
| `version` | integer | no |  |
| `language` | character varying(10) | yes | The language of the schedule at that time. Null for the one of the recipient. |

`tenant_id, schedule_id` refers to `org.report_schedules`.

`tenant_id` refers to `platform.tenants`.

## org.report_schedules

Reports that people get regularly (ADR-0073).

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `user_id` | uuid | no |  |
| `facility_id` | uuid | no | The site whose clock and calendar count. |
| `name` | character varying(200) | no |  |
| `report_id` | character varying(50) | no |  |
| `filter` | jsonb | no | The filter without days. Each run has its own period. |
| `format` | character varying(50) | no |  |
| `frequency` | character varying(50) | no |  |
| `day` | integer | yes | The day of the week from 1 for Monday, or the day of the month. Null for a daily one. |
| `minute` | integer | no | The minute of the day at the site. |
| `recipient_ids` | uuid[] | no | Memberships. Their rights are checked at each run, sending and download. |
| `valid_until` | date | no | The last day on which it runs. |
| `state` | character varying(50) | no |  |
| `next_run_at` | timestamp with time zone | yes | Null when it does not run any more. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `language` | character varying(10) | yes | The language of the message and the file. Null for the one of each recipient. |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

## org.request_answer_sets

The answers of one request, with the version of the form that it was made with.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `work_order_id` (key) | uuid | no |  |
| `definition_version_id` | uuid | no |  |
| `answers` | jsonb | no | Only the answers of fields that were visible. The labels come from the version. |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, definition_version_id` refers to `org.request_definition_versions`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.request_approval_steps

The people who decide about a request before the last approval, one after the other.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `position` | integer | no |  |
| `approver_id` | uuid | no | Who decides now. The history of the work names the people before. |
| `allowed_minutes` | integer | yes |  |
| `opened_at` | timestamp with time zone | yes | Since when the approver is asked. Empty while an earlier step is open. |
| `due_at` | timestamp with time zone | yes | Starts again when the step is passed on. Empty for a step without a time. |
| `escalated_at` | timestamp with time zone | yes | When others were told that the time has passed. |
| `decided_at` | timestamp with time zone | yes |  |
| `decision` | character varying(50) | yes | Ended means that the request was taken back. |
| `reason` | character varying(1000) | yes |  |

`tenant_id, approver_id` refers to `identity.memberships`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.request_categories

What requests are about. A category belongs to the whole organization.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `name` | character varying(200) | no | Unique in the organization. |
| `priority` | character varying(50) | no | What a new request of this category starts with. |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `least_minutes` | integer | yes | The time that has to be recorded before the work is delivered. |
| `requires_closure_code` | boolean | no | Work of this category is delivered with a closure code. |
| `requires_photo` | boolean | no | Work of this category is delivered with a photo of the person who did it. |
| `description` | character varying(4000) | yes |  |
| `icon` | character varying(50) | yes |  |
| `is_sensitive` | boolean | no | Only the teams of the category and the requester see the work. It is never taken back. |
| `parent_id` | uuid | yes | The category above this one. Empty at the top. |
| `position` | integer | no | The order inside the same parent. Equal positions follow the name. |

`tenant_id, parent_id` refers to `org.request_categories`.

`tenant_id` refers to `platform.tenants`.

## org.request_category_teams

The teams that handle a sensitive category, each for its own facility.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `category_id` (key) | uuid | no |  |
| `team_id` (key) | uuid | no |  |
| `facility_id` | uuid | no |  |

`tenant_id, category_id` refers to `org.request_categories`.

`tenant_id, facility_id, team_id` refers to `org.teams`.

## org.request_definition_versions

A published form. The API can only add a version, never change one.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `definition_id` | uuid | no |  |
| `number` | integer | no | Counts from 1 inside the service. The highest one is open for new requests. |
| `title` | character varying(200) | no |  |
| `description` | character varying(4000) | no |  |
| `definition` | jsonb | no |  |
| `published_at` | timestamp with time zone | no |  |

`tenant_id, definition_id` refers to `org.request_definitions`.

## org.request_definitions

A service of the request catalog with the draft of its form.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `category_id` | uuid | no |  |
| `title` | character varying(200) | no |  |
| `description` | character varying(4000) | no |  |
| `icon` | character varying(50) | yes |  |
| `position` | integer | no |  |
| `facility_ids` | uuid[] | no | Where the service is open. Empty means in every facility. |
| `department_ids` | uuid[] | no | For whom the service is open. Empty means for every department. |
| `draft` | jsonb | no | The form that is worked on. Requests never use it. |
| `is_active` | boolean | no | False for an archived service. Its published versions stay. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, category_id` refers to `org.request_categories`.

`tenant_id` refers to `platform.tenants`.

## org.request_routes

Which rule of which version decided about a request. A request that no rule fits has no row.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `work_order_id` (key) | uuid | no |  |
| `rule_version_id` | uuid | no |  |
| `rule_id` | uuid | no | The rule inside the version. Rules have no table of their own. |

`tenant_id, rule_version_id` refers to `org.request_routing_rule_versions`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.request_routing_rule_versions

Published rules. The API can only add a version, never change one.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `number` | integer | no | Counts from 1. The highest one decides about new requests. |
| `rules` | jsonb | no |  |
| `published_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

## org.request_routings

The draft of the rules that send requests to teams and approvers. An organization has one.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `draft` | jsonb | no | The rules that are worked on. Requests never use them. |
| `updated_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.result_link_openings

Each time that a link opened its result. Rows are only added.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `link_id` | uuid | no |  |
| `kind` | character varying(50) | no | Whether the page was read or printed. |
| `opened_at` | timestamp with time zone | no |  |

`tenant_id, link_id` refers to `org.result_links`.

`tenant_id` refers to `platform.tenants`.

## org.result_links

Opens the result of one inspection to one named person without an account.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `inspection_id` | uuid | no |  |
| `recipient_name` | character varying(200) | no | Whom the link is for. The person is named, not checked. |
| `recipient_email` | character varying(254) | no |  |
| `code_hash` | bytea | no | The hash of the code in the address. The code itself is shown once and not stored. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `expires_at` | timestamp with time zone | no | At most 90 days after it was made. |
| `revoked_at` | timestamp with time zone | yes | When somebody withdrew it. It never opens again. |
| `version` | integer | no |  |

`tenant_id, facility_id, inspection_id` refers to `org.inspections`.

`tenant_id` refers to `platform.tenants`.

## org.rule_runs

What a version did about an event. Unique for both, so the same event counts once.

API: read. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `version_id` | uuid | no |  |
| `event_id` | uuid | no | The event of the outbox. It has no foreign key, because the outbox is cleared earlier. |
| `work_order_id` | uuid | no |  |
| `outcome` | character varying(50) | no |  |
| `code` | character varying(50) | yes | Why nothing happened. Set exactly when the action was refused. |
| `made_work_order_id` | uuid | yes | The follow-up work, when the rule made one. |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, version_id` refers to `org.automation_versions`.

`tenant_id, made_work_order_id` refers to `org.work_orders`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.sample_sums

Quarters of an hour of a channel, made of samples before they are deleted.

API: read. Worker: read, add, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `channel_id` (key) | uuid | no |  |
| `start_at` (key) | timestamp with time zone | no |  |
| `epoch` (key) | integer | no | The number of resets of the meter before this value. A counter that began again has a new row. |
| `first_at` | timestamp with time zone | yes |  |
| `first_value` | numeric(22,8) | yes |  |
| `last_at` | timestamp with time zone | yes |  |
| `last_value` | numeric(22,8) | yes |  |
| `used` | numeric(22,8) | no |  |
| `used_in_gaps` | numeric(22,8) | no | The use of steps over a gap. Its sum is known, its course is not. |
| `gap_seconds` | double precision | no | The part of the quarter of an hour whose use is unknown. |
| `lowest` | numeric(22,8) | yes |  |
| `highest` | numeric(22,8) | yes |  |
| `total` | numeric(30,8) | no |  |
| `good` | bigint | no |  |
| `uncertain` | bigint | no |  |
| `bad` | bigint | no |  |
| `lower` | bigint | no | Values of a counter below an earlier one. They count for nothing until somebody enters a reset. |

`tenant_id, channel_id` refers to `org.channels`.

## org.samples

The values of channels as they arrived, once for each channel and time. The worker sums and deletes old ones.

API: read, add. Worker: read, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `channel_id` (key) | uuid | no |  |
| `observed_at` (key) | timestamp with time zone | no |  |
| `value` | numeric(22,8) | no |  |
| `quality` | character varying(50) | no | A bad value is kept and shown, and never counts. |
| `received_at` | timestamp with time zone | no | When the value arrived. A late one makes no alarm and no work. |

`tenant_id, channel_id` refers to `org.channels`.

## org.saved_filters

What a person looks for in the list of the work, under a name. A person reads only their own rows.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `user_id` | uuid | no |  |
| `name` | character varying(200) | no | Unique for each person. |
| `filter` | jsonb | no | The choice, never a result. The rights are read again each time it is used. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.security_handover_incidents

The open incidents that went over. The receiver named each of them.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `handover_id` (key) | uuid | no |  |
| `incident_id` (key) | uuid | no |  |
| `facility_id` | uuid | no |  |

`tenant_id, facility_id, handover_id` refers to `org.security_handovers`.

`tenant_id, facility_id, incident_id` refers to `org.security_incidents`.

`tenant_id` refers to `platform.tenants`.

## org.security_handovers

A shift that is given to the next person. One row of each site waits at a time.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `shift` | character varying(200) | no |  |
| `from_user_id` | uuid | no |  |
| `to_user_id` | uuid | no |  |
| `note` | character varying(2000) | yes | Cleared together with the personal data of one of the two people. |
| `created_at` | timestamp with time zone | no |  |
| `accepted_at` | timestamp with time zone | yes |  |
| `withdrawn_at` | timestamp with time zone | yes |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

## org.security_incident_entries

What was done about an incident. Rows are only added.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `incident_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `text` | character varying(2000) | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, incident_id` refers to `org.security_incidents`.

`tenant_id` refers to `platform.tenants`.

## org.security_incident_files

The evidence of an incident. The file needs the same right as the incident.

API: read, add. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `incident_id` | uuid | no |  |
| `file_id` | uuid | yes | Empty after the file was deleted. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, file_id` refers to `org.files`.

`tenant_id, incident_id` refers to `org.security_incidents`.

`tenant_id` refers to `platform.tenants`.

## org.security_incident_notices

Which level was told, and how many people it had. The key lets each level be told once.

API: read, add. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `incident_id` (key) | uuid | no |  |
| `level` (key) | integer | no | 1 guards, 2 supervisors, 3 administrators. |
| `recipients` | integer | no |  |
| `sent_at` | timestamp with time zone | no |  |

`tenant_id, incident_id` refers to `org.security_incidents`.

`tenant_id` refers to `platform.tenants`.

## org.security_incidents

What happened at a site. Only people with the right to handle incidents read it. No other table repeats its words.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `location_id` | uuid | yes |  |
| `severity` | character varying(50) | no |  |
| `state` | character varying(50) | no |  |
| `title` | character varying(200) | no |  |
| `description` | character varying(4000) | no |  |
| `occurred_at` | timestamp with time zone | no |  |
| `reported_by` | uuid | no |  |
| `reported_at` | timestamp with time zone | no |  |
| `holder_id` | uuid | no | Who has the incident on this shift. It changes when a handover is accepted. |
| `first_response_at` | timestamp with time zone | yes | The first answer. It ends the chain of notices. |
| `resolved_at` | timestamp with time zone | yes |  |
| `closed_at` | timestamp with time zone | yes |  |
| `next_notice_at` | timestamp with time zone | yes | When the worker tells the next level that nobody answered. Empty after an answer. |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, location_id` refers to `org.locations`.

`tenant_id` refers to `platform.tenants`.

## org.security_visitors

Who came and left. The worker deletes the row after its time.

API: read, add, change, delete. Worker: read, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `host_user_id` | uuid | yes | Who is visited. Empty after the personal data of that person was cleared. |
| `arrived_at` | timestamp with time zone | no |  |
| `left_at` | timestamp with time zone | yes |  |
| `recorded_by` | uuid | no |  |
| `clear_at` | timestamp with time zone | no | When the worker deletes the row. |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

## org.serial_uses

One piece with a serial number that work took. A number is in use once in the organization until the piece comes back.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `part_id` | uuid | no |  |
| `serial` | character varying(200) | no | In capitals and without spaces around it. |
| `issue_id` | uuid | no | The movement that took it out. It names the work and the time. |
| `return_id` | uuid | yes | The movement that brought it back. Empty while the piece is in use. |

`tenant_id, facility_id, part_id, issue_id` refers to `org.stock_movements`.

`tenant_id, facility_id, part_id, return_id` refers to `org.stock_movements`.

`tenant_id` refers to `platform.tenants`.

## org.service_calls

Who reported a piece of work, and how. Each call leads to one work order.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `channel` | character varying(50) | no | How the call came in. `Department` means that another department asked, and then the department is named. |
| `document_number` | character varying(50) | yes | The number that the caller gave, for example of an order or a letter. |
| `caller_name` | character varying(200) | no |  |
| `caller_phone` | character varying(16) | yes | Personal data. Only the opened call shows it. It stands in no list, report, export, event or history. |
| `department_id` | uuid | yes |  |
| `place_note` | character varying(1000) | yes |  |
| `latitude` | double precision | yes | The place of the fault as the call centre entered it. It never comes from a device. |
| `longitude` | double precision | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, department_id` refers to `org.departments`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.service_zone_members

The people who serve a zone.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `service_zone_id` (key) | uuid | no |  |
| `membership_id` (key) | uuid | no |  |

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id, service_zone_id` refers to `org.service_zones`.

## org.service_zone_places

The sites and locations that belong to a zone.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `service_zone_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `location_id` | uuid | yes | A location, which brings everything below it along. Empty for the whole site. |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, facility_id, location_id` refers to `org.locations`.

`tenant_id, service_zone_id` refers to `org.service_zones`.

## org.service_zones

A named area. Work inside an active zone goes only to the people of the zone.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `is_active` | boolean | no | A zone out of use limits nobody. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.sharing_looks

Who saw the position of a person. The person reads this list. Looks of one viewer within five minutes are one row.

API: read, add, change, delete. Worker: read, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `session_id` (key) | uuid | no |  |
| `viewer_id` (key) | uuid | no |  |
| `slot_start` (key) | timestamp with time zone | no |  |
| `first_at` | timestamp with time zone | no |  |
| `last_at` | timestamp with time zone | no |  |
| `count` | integer | no |  |

`tenant_id, viewer_id` refers to `identity.memberships`.

`tenant_id, session_id` refers to `org.sharing_sessions`.

## org.sharing_points

The positions of a session. The worker deletes them without a right to read them.

API: read, add, change, delete. Worker: read, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `session_id` (key) | uuid | no |  |
| `measured_at` (key) | timestamp with time zone | no |  |
| `latitude` | double precision | no |  |
| `longitude` | double precision | no |  |
| `accuracy_meters` | double precision | no | What the device says. Above 100 meters the application marks the position as inaccurate. |
| `received_at` | timestamp with time zone | no |  |
| `keep_until` | timestamp with time zone | no | The measurement plus the retention. A shorter retention changes it at once, a longer one never does. |

`tenant_id, session_id` refers to `org.sharing_sessions`.

## org.sharing_policies

What the organization decided about live positions. A decision never changes; the newest one counts. Without one nothing is collected.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `number` (key) | integer | no |  |
| `purpose` | character varying(1000) | yes | Why the positions are collected. Each person reads it before they start. Empty when the decision ends the collection. |
| `audience` | character varying(50) | yes | `Site`: people with the permission at the site. `Organization`: only people who have it for the whole organization. |
| `sampling_seconds` | integer | yes | The least time between two positions of a person. |
| `retention_hours` | integer | yes | How long a position is kept after its measurement. |
| `decided_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

## org.sharing_sessions

One time in which a person shared their position. Only the person starts it, for one of their own shifts.

API: read, add, change, delete. Worker: read, change, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `membership_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `shift_id` | uuid | no |  |
| `shift_on` | date | no |  |
| `ends_at` | timestamp with time zone | no | The planned end of the shift at the start of the session. It never goes on after this moment. |
| `sign_in_id` | uuid | no | The sign-in that started it. Only this one sends positions, and its end ends the session. |
| `policy_number` | integer | no | The decision that the person agreed to last. After a newer one no position is taken until they agree again. |
| `consented_at` | timestamp with time zone | no |  |
| `started_at` | timestamp with time zone | no |  |
| `active_since` | timestamp with time zone | no | The start, or the end of the last break. A position from before is refused. |
| `paused_at` | timestamp with time zone | yes |  |
| `ended_at` | timestamp with time zone | yes | The rules decide the end from the present facts. The worker only writes it down, so an empty value does not mean that it goes on. |
| `end_reason` | character varying(50) | yes |  |
| `keep_until` | timestamp with time zone | yes | 90 days after the end. The row then goes, with the list of who looked. |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id, policy_number` refers to `org.sharing_policies`.

`tenant_id, facility_id, shift_id` refers to `org.shifts`.

`tenant_id` refers to `platform.tenants`.

## org.shift_handovers

Work that went from one shift to another, with the person before and after.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `from_booking_id` | uuid | no |  |
| `to_booking_id` | uuid | no |  |
| `from_membership_id` | uuid | no |  |
| `to_membership_id` | uuid | no |  |
| `reason` | character varying(1000) | no |  |
| `note` | character varying(2000) | yes | What the next person has to know. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, from_booking_id` refers to `org.bookings`.

`tenant_id, to_booking_id` refers to `org.bookings`.

`tenant_id, from_membership_id` refers to `identity.memberships`.

`tenant_id, to_membership_id` refers to `identity.memberships`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.shift_members

Who works in a shift.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `shift_id` (key) | uuid | no |  |
| `membership_id` (key) | uuid | no |  |

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id, shift_id` refers to `org.shifts`.

## org.shifts

The working time of a group of people in one site. Its times are times of day in the zone of the site.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `start_minute` | integer | no | The minute of the day of the start. |
| `end_minute` | integer | no | The minute of the day of the end. At or before the start, the shift ends on the next day. |
| `weekdays` | integer[] | no | The days on which the shift starts, 1 for Monday to 7 for Sunday. |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

## org.skills

What a person must be able to do for some types of work.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `work_type_ids` | uuid[] | no | The types of work that need the skill. |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `needs_qualification` | boolean | no | Set when a person needs a valid row in `org.qualifications` during the whole booking. |

`tenant_id` refers to `platform.tenants`.

## org.sku_reviews

Outside codes whose part or price is uncertain. A person maps or dismisses them.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `source_system` | character varying(50) | no |  |
| `vendor_id` | uuid | yes | The supplier whose code it is. Null when a report of stock brought it. |
| `outside_code` | character varying(200) | no |  |
| `sku` | character varying(50) | yes |  |
| `name` | character varying(200) | yes |  |
| `reason` | character varying(50) | no |  |
| `state` | character varying(50) | no |  |
| `part_id` | uuid | yes |  |
| `confirmed_sku` | character varying(50) | yes | The number that stood in the review when a person named the part. Only this one passes. |
| `seen_at` | timestamp with time zone | no |  |
| `decided_by` | uuid | yes |  |
| `decided_at` | timestamp with time zone | yes |  |
| `version` | integer | no |  |

`tenant_id, part_id` refers to `org.parts`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

## org.sla_periods

The clock of one piece of work, from its beginning or its reopening to its end. An ended period never changes.

API: read, add, change, delete. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `policy_id` | uuid | no | The version that was in force when the period began. A later version does not change it. A trigger refuses a policy of another facility. |
| `calendar_id` | uuid | no | The version of the hours that was in force when the period began. |
| `started_at` | timestamp with time zone | no |  |
| `is_reopened` | boolean | no | Such a period has no target for the first response. |
| `priority` | character varying(50) | no | The priority that the targets were computed with. |
| `response_due_at` | timestamp with time zone | yes | Empty when there is no such target. |
| `responded_at` | timestamp with time zone | yes |  |
| `resolution_due_at` | timestamp with time zone | yes | Empty when the policy has no target for the priority. |
| `paused_at` | timestamp with time zone | yes | Set exactly while the clock stands still. |
| `paused_time` | interval | no | The working time of all pauses that are over. |
| `ended_at` | timestamp with time zone | yes | Set exactly together with the outcome. |
| `outcome` | character varying(50) | yes |  |
| `escalated_level` | integer | no | The highest level that was reached. |
| `escalation_levels` | jsonb | no | The rules that were in force when the period began. A later change does not touch them. |
| `next_escalation_at` | timestamp with time zone | yes | When the next level comes. Empty when none is left, during a pause, and while nobody has to work on it. |

`tenant_id, policy_id` refers to `org.sla_policies`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, calendar_id` refers to `org.work_calendars`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.sla_policies

Versions of the times that an organization promises. A policy lets nobody change or delete a published version.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | yes | Empty for the policy of the whole organization. The policy of a site goes before it. |
| `number` | integer | no | Counts the versions for one scope from 1. |
| `calendar_series_id` | uuid | no | The calendar whose hours count. New work takes its newest published version. |
| `targets` | jsonb | no | Minutes of working time per priority. A priority that is missing has no target. |
| `pausing_reasons` | text[] | no | The reasons for holding work that stop the clock. Postponed work always stops it. |
| `created_at` | timestamp with time zone | no |  |
| `published_at` | timestamp with time zone | yes | Empty while the version is a draft. A scope has at most one draft. |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, calendar_series_id` refers to `org.work_calendars`.

## org.status_names

The names that an organization gave to states of work. They are only shown. Rules, clocks, exports and the API know the state.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `status` (key) | character varying(50) | no |  |
| `language` (key) | character varying(2) | no |  |
| `name` | character varying(40) | no |  |

`tenant_id` refers to `platform.tenants`.

## org.stock_balances

What there is of a part in a bin. It changes only together with a line of the ledger or with a reservation.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `part_id` | uuid | no |  |
| `bin_id` | uuid | no |  |
| `warehouse_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `on_hand` | numeric(14,3) | no |  |
| `reserved` | numeric(14,3) | no | What the open reservations hold. It is still in the bin, and never more than there is. |
| `check_due_at` | timestamp with time zone | yes | Since when the worker should compare the warehouse with the reorder point. Empty when it has done so. |

`tenant_id, facility_id, warehouse_id, bin_id` refers to `org.bins`.

`tenant_id, part_id` refers to `org.parts`.

`tenant_id` refers to `platform.tenants`.

## org.stock_movements

The ledger of stock. It is only added to; a correction is a new line.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `part_id` | uuid | no |  |
| `bin_id` | uuid | no |  |
| `warehouse_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `quantity` | numeric(14,3) | no | What the bin gained, negative when something left it. |
| `on_hand_after` | numeric(14,3) | no | What was in the bin afterwards. |
| `reason` | character varying(1000) | yes | Required for the difference of a count. |
| `transfer_id` | uuid | yes | The same for both lines of a transfer, which are written in one transaction. |
| `returns_id` | uuid | yes | The issue that a return brings back. All returns of an issue together never exceed it. |
| `work_order_id` | uuid | yes | The work that used the part. Set for an issue and its returns. |
| `unit_cost` | numeric(14,4) | yes | The cost of a unit as the catalogue had it at this moment. |
| `currency` | character varying(3) | yes |  |
| `moved_by` | uuid | no | The person. The name comes from the profile, so clearing personal data keeps the ledger. |
| `moved_at` | timestamp with time zone | no |  |

`tenant_id, facility_id, warehouse_id, bin_id, part_id` refers to `org.stock_balances`.

`tenant_id, facility_id, part_id, returns_id` refers to `org.stock_movements`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, facility_id, work_order_id` refers to `org.work_orders`.

## org.stock_proposals

Drafts of orders that the worker made for low stock. Nothing is sent. There is one open draft per part and warehouse.

API: read, change. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `part_id` | uuid | no |  |
| `warehouse_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `state` | character varying(50) | no |  |
| `quantity` | numeric(14,3) | no |  |
| `on_hand` | numeric(14,3) | no |  |
| `reserved` | numeric(14,3) | no |  |
| `open_orders` | numeric(14,3) | no | What was already on its way. Always zero until there are orders. |
| `target` | numeric(14,3) | no | The largest stock of the part at that moment. |
| `created_at` | timestamp with time zone | no |  |
| `decided_by` | uuid | yes |  |
| `decided_at` | timestamp with time zone | yes |  |
| `reason` | character varying(1000) | yes |  |
| `version` | integer | no |  |

`tenant_id, part_id` refers to `org.parts`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, facility_id, warehouse_id` refers to `org.warehouses`.

## org.stock_reservations

Keeps a quantity in one bin for one work order, until it is issued or released.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `part_id` | uuid | no |  |
| `bin_id` | uuid | no |  |
| `warehouse_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `quantity` | numeric(14,3) | no |  |
| `remaining` | numeric(14,3) | no | What it still holds. The balance has the sum of all of them. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `closed_at` | timestamp with time zone | yes | When nothing was left of it. Finished work releases its reservations in the same transaction. |

`tenant_id, facility_id, warehouse_id, bin_id, part_id` refers to `org.stock_balances`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, facility_id, work_order_id` refers to `org.work_orders`.

## org.stock_sources

The one system outside that keeps the quantities of a store or a part. Without a row ProteoFM keeps them.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | yes |  |
| `warehouse_id` | uuid | yes | The store. Exactly one of store and part is set, and the source of a part goes before the one of a store. |
| `part_id` | uuid | yes |  |
| `name` | character varying(200) | no |  |
| `last_reconciled_at` | timestamp with time zone | yes | When the last list of that system was taken over. Null before the first one. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, part_id` refers to `org.parts`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, facility_id, warehouse_id` refers to `org.warehouses`.

## org.suggestion_decisions

The decision of a person, one for each suggestion. The app has no right to change or delete a row.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `suggestion_id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `is_approved` | boolean | no |  |
| `work_order_id` | uuid | yes |  |
| `is_existing_work` | boolean | no | Whether the work was there already for the same recording, finding or measurement. |
| `reason` | character varying(1000) | yes |  |
| `changes` | jsonb | no | The names of the fields that a person changed. |
| `decided_by` | uuid | no |  |
| `decided_at` | timestamp with time zone | no |  |

`tenant_id, suggestion_id` refers to `org.suggestions`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.suggestions

A draft of work. It makes nothing until a person approves it.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `transcript_id` | uuid | yes | The recording, exactly for this kind. It has no foreign key, because the recording may go earlier. |
| `file_id` | uuid | yes |  |
| `finding_id` | uuid | yes |  |
| `alarm_id` | uuid | yes |  |
| `source_text` | character varying(4000) | no | The words of the source at the version that the suggestion was made from. |
| `source_version` | integer | no | Compared again with the approval. A source that changed needs a new suggestion. |
| `category_id` | uuid | yes | The same as in the fields. It hides the suggestion from people who may not see the category. |
| `work_type_id` | uuid | yes | The same as in the fields. It hides the suggestion from people who may not see the kind of work. |
| `language` | character varying(10) | no |  |
| `state` | character varying(50) | no |  |
| `draft` | character varying(50) | no | What became of the server that drafts. A suggestion is complete without it. |
| `fields` | jsonb | no | Each field with its value, where it came from, how sure it is and what a person changed. There is no field for a root cause. |
| `is_asset_decided` | boolean | no | Whether a person chose the asset, or said that none fits. A picture that a server read takes the choice back, until the picture is known to show that asset or a person confirms it. |
| `offered_grounds` | uuid[] | no | The work and procedures of the chosen asset that the person saw when they asked. Only these may go to the server. |
| `cited_grounds` | uuid[] | no | Those of them that the server named. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, file_id` refers to `org.files`.

`tenant_id, facility_id, finding_id` refers to `org.findings`.

`tenant_id, alarm_id` refers to `org.measurement_alarms`.

`tenant_id, category_id` refers to `org.request_categories`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_type_id` refers to `org.work_types`.

## org.supplier_catalog_versions

The imports of the catalogue of a vendor. The next one ends the offers of the one before.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `vendor_id` | uuid | no |  |
| `number` | integer | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

## org.supplier_offers

What a vendor offers in one currency for a time.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `vendor_id` | uuid | no |  |
| `catalog_version_id` | uuid | yes | Null for an offer that somebody typed in. |
| `reference` | character varying(200) | yes |  |
| `currency` | character varying(3) | no |  |
| `valid_from` | date | no |  |
| `valid_until` | date | no | The last day that counts. |
| `withdrawn_at` | timestamp with time zone | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, vendor_id, catalog_version_id` refers to `org.supplier_catalog_versions`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

## org.team_members

Which members belong to a team. A person can belong to several.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `team_id` (key) | uuid | no |  |
| `membership_id` (key) | uuid | no |  |

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id, team_id` refers to `org.teams`.

## org.teams

The teams of a site.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no | Never changes. |
| `leader_membership_id` | uuid | yes | A member of the team. A title only, it gives no right. |
| `name` | character varying(200) | no | Unique in the site. |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, leader_membership_id` refers to `identity.memberships`.

## org.threshold_follow_ups

A final measurement outside its limits. There is one for each condition of a work order.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `condition_id` | uuid | no |  |
| `proof_id` | uuid | no | The first measurement outside the limits. |
| `created_at` | timestamp with time zone | no |  |
| `facility_id` | uuid | yes | The facility of the work and of the finding. Set together with the finding. |
| `finding_id` | uuid | yes | The finding that came of it, made in the same transaction. Empty only in rows from before there were such findings. |

`tenant_id, work_order_id, condition_id, proof_id` refers to `org.field_proofs`.

`tenant_id, facility_id, finding_id` refers to `org.findings`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, facility_id, work_order_id` refers to `org.work_orders`.

## org.time_entries

Time that somebody worked on a work order. The database allows one running timer for each person of an organization.

API: read, add, change, delete. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `user_id` | uuid | no |  |
| `kind` | character varying(50) | no | Timer was measured, Manual was entered by hand. |
| `started_at` | timestamp with time zone | no |  |
| `ended_at` | timestamp with time zone | yes | Empty while the timer runs. |
| `minutes` | integer | yes | Whole minutes, set together with the end. |
| `note` | character varying(1000) | yes |  |
| `activity` | character varying(50) | no | What the time was spent on. Time from before this choice counts as work. |

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.transcripts

The words of a recording. They stand apart from every suggestion. One without a request goes after seven days.

API: read, add, change, delete. Worker: read, change, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `file_id` | uuid | yes | The recording. Null after the scanner refused it and its quarantine ended. |
| `language` | character varying(10) | no |  |
| `state` | character varying(50) | no | What became of the server. It says nothing about the words of the person. |
| `machine_text` | character varying(4000) | yes | What the server wrote. Set exactly when it answered, and never changed by a person. |
| `text` | character varying(4000) | yes | The words that count. Set before the request is made. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `work_order_id` | uuid | yes | The one request or work that came of it. |
| `version` | integer | no |  |

`tenant_id, file_id` refers to `org.files`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.translation_glossaries

The published versions of the glossary. The app has no right to change or delete a row.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `number` (key) | integer | no |  |
| `terms` | jsonb | no | Each term with the word that stands for it in each language. |
| `published_by` | uuid | no |  |
| `published_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

## org.translation_settings

How an organization translates. Without a row nothing is translated.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `is_on` | boolean | no |  |
| `source_language` | character varying(10) | no | The language that people of the organization write in. |
| `target_languages` | text[] | no |  |
| `provider` | character varying(50) | no |  |
| `address` | character varying(500) | yes | The base address of a server that the organization runs. The operator has to approve the host. |
| `protected_key` | bytea | yes | The access key, encrypted for this organization and this address. |
| `needs_review` | boolean | no | Whether a person approves every translation. Instructions always need it. |
| `sends_sensitive` | boolean | no | Whether the server may see sensitive categories, incidents and hidden kinds of work. |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.translations

The cache of the translations. The key is the source, its version, the language and the version of the glossary. Every reading asks for the right to the source first.

API: read, add, change, delete. Worker: read, change, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `source_id` | uuid | no | The record that the text belongs to. The kind says in which table. It has no foreign key for that reason. |
| `part_id` | uuid | no | The section or field of a procedure, and the source itself for everything else. |
| `source_hash` | bytea | no | The SHA-256 of the texts. A changed text has another one. |
| `language` | character varying(10) | no |  |
| `glossary_number` | integer | no | The version of the glossary, or 0 before the first. |
| `state` | character varying(50) | no |  |
| `texts` | jsonb | yes | The translated fields by their name. Set exactly for a machine or reviewed translation. |
| `code` | character varying(50) | yes | Why it failed. Set exactly then. |
| `reviewed_by` | uuid | yes | The user who approved this translation of this source version. |
| `reviewed_at` | timestamp with time zone | yes |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.user_preferences

How a person wants to see dates in one organization. Without a row the language decides. A person reads only their own row.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `user_id` (key) | uuid | no |  |
| `date_format` | character varying(50) | no | Changes what is shown and never a stored time. |
| `week_start` | character varying(50) | no |  |

`tenant_id` refers to `platform.tenants`.

## org.vendor_access_jobs

The jobs that an access opens. All other jobs of the vendor stay closed for the person.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `access_id` (key) | uuid | no |  |
| `job_id` (key) | uuid | no |  |
| `vendor_id` | uuid | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id, access_id` refers to `org.vendor_accesses`.

`tenant_id, vendor_id, job_id` refers to `org.vendor_jobs`.

## org.vendor_accesses

Until when a person of a vendor may use the portal.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `vendor_id` | uuid | no |  |
| `invitation_id` | uuid | no |  |
| `membership_id` | uuid | yes | Empty until the person has accepted the invitation. |
| `valid_until` | timestamp with time zone | no |  |
| `ended_at` | timestamp with time zone | yes |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `opens_orders` | boolean | no | Whether the person also sees and answers the orders that were sent to the vendor. |

`tenant_id, invitation_id` refers to `identity.invitations`.

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

## org.vendor_assets

The assets that a vendor looks after. A trigger keeps them at the sites of the vendor.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `vendor_id` (key) | uuid | no |  |
| `asset_id` (key) | uuid | no |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

## org.vendor_categories

The services of a vendor. A vendor without a line here takes any work.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `vendor_id` (key) | uuid | no |  |
| `category_id` (key) | uuid | no |  |

`tenant_id, category_id` refers to `org.request_categories`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

## org.vendor_contracts

The time in which a vendor may work, and the targets for its answer and its service.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `vendor_id` | uuid | no |  |
| `name` | character varying(200) | no |  |
| `number` | character varying(50) | yes |  |
| `starts_on` | date | no |  |
| `ends_on` | date | no | The last day that counts, in the time zone of the organization. |
| `response_minutes` | integer | yes |  |
| `service_minutes` | integer | yes |  |
| `notice_days` | integer | no |  |
| `next_notice_at` | timestamp with time zone | yes | When the worker reminds of the renewal. Empty when it has done so. |
| `ended_at` | timestamp with time zone | yes |  |
| `end_reason` | character varying(1000) | yes |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

## org.vendor_documents

Papers of a vendor, for example an insurance. Each has an end of its own, apart from any contract.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `vendor_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `name` | character varying(200) | no |  |
| `valid_until` | date | yes |  |
| `notice_days` | integer | no |  |
| `next_notice_at` | timestamp with time zone | yes | When the worker reminds of the end. Empty when it has done so. |
| `file_id` | uuid | yes |  |
| `withdrawn_at` | timestamp with time zone | yes | When somebody took the paper away. It stays readable and reminds of nothing. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, file_id` refers to `org.files`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

## org.vendor_files

The files of the work that the vendor sees: those shared on purpose and its own evidence.

API: read, add, delete. Worker: read, delete.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `job_id` (key) | uuid | no |  |
| `file_id` (key) | uuid | no |  |
| `vendor_id` | uuid | no |  |
| `source` | character varying(50) | no | Whether the organization shared the file or the vendor added it. |
| `added_at` | timestamp with time zone | no |  |

`tenant_id, file_id` refers to `org.files`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id, job_id` refers to `org.vendor_jobs`.

## org.vendor_jobs

Work that was given to a vendor. A work order has at most one open job.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `vendor_id` | uuid | no |  |
| `contract_id` | uuid | no |  |
| `status` | character varying(50) | no |  |
| `instructions` | character varying(4000) | no |  |
| `internal_note` | character varying(2000) | yes | A note of the organization about the outside service. The vendor portal never shows it. |
| `dispatched_at` | timestamp with time zone | no |  |
| `response_due_at` | timestamp with time zone | yes | Until when the vendor should answer. It comes from the contract and stays when the contract changes. |
| `service_due_at` | timestamp with time zone | yes |  |
| `responded_at` | timestamp with time zone | yes |  |
| `planned_arrival_at` | timestamp with time zone | yes |  |
| `submitted_at` | timestamp with time zone | yes |  |
| `return_reason` | character varying(1000) | yes |  |
| `closed_at` | timestamp with time zone | yes |  |
| `close_reason` | character varying(1000) | yes |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id, contract_id` refers to `org.vendor_contracts`.

`tenant_id, vendor_id` refers to `org.vendors`.

`tenant_id, facility_id, work_order_id` refers to `org.work_orders`.

## org.vendor_parts

The parts that a vendor delivers.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `vendor_id` (key) | uuid | no |  |
| `part_id` (key) | uuid | no |  |

`tenant_id, part_id` refers to `org.parts`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

## org.vendor_ratings

What the organization thinks of a finished job. One line per job, which nobody can change.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `vendor_id` | uuid | no |  |
| `job_id` | uuid | no |  |
| `score` | integer | no |  |
| `comment` | character varying(2000) | yes |  |
| `rated_by` | uuid | no |  |
| `rated_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id, job_id` refers to `org.vendor_jobs`.

## org.vendor_sites

The sites that a vendor covers. They decide who sees the vendor.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `vendor_id` (key) | uuid | no |  |
| `facility_id` (key) | uuid | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

## org.vendor_updates

What happened with a job. Lines are only added.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `vendor_id` | uuid | no |  |
| `job_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `source` | character varying(50) | no | Whether the vendor wrote it in the portal, or the organization recorded it itself. |
| `text` | character varying(2000) | yes |  |
| `planned_arrival_at` | timestamp with time zone | yes |  |
| `recorded_by` | uuid | no |  |
| `recorded_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id, job_id` refers to `org.vendor_jobs`.

## org.vendors

The companies that do work or deliver parts. One record serves all its sites.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `name` | character varying(200) | no |  |
| `external_code` | character varying(50) | yes | The number of the vendor in another system. Unique in the organization. |
| `service_area` | character varying(1000) | yes |  |
| `website` | character varying(1000) | yes |  |
| `address` | character varying(1000) | yes |  |
| `contact_name` | character varying(200) | yes |  |
| `contact_email` | character varying(254) | yes | Can name a person. It is cleared with the data of that person, or by hand. |
| `contact_phone` | character varying(16) | yes |  |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.visit_positions

Where a person was when they arrived or finished, if they allowed it. One row for each action, and no row without consent.

API: read, add, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `visit_id` (key) | uuid | no |  |
| `step` (key) | character varying(50) | no |  |
| `latitude` | double precision | no |  |
| `longitude` | double precision | no |  |
| `accuracy_meters` | double precision | yes |  |
| `measured_at` | timestamp with time zone | no | When the device measured the position. The age that people see is counted from here. |

`tenant_id, visit_id` refers to `org.visits`.

## org.visits

The visit of a person for a piece of work. The booking holds the person, the work and the planned time.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `booking_id` | uuid | no |  |
| `arrived_at` | timestamp with time zone | yes |  |
| `finished_at` | timestamp with time zone | yes | The end of the visit. It says nothing about the work, which keeps its own state and review. |
| `note` | character varying(2000) | yes |  |
| `closed_at` | timestamp with time zone | yes | When somebody else ended the visit. The time when the person left is not known, and finished_at stays empty. |
| `closed_by` | uuid | yes |  |
| `closing` | character varying(50) | yes |  |
| `close_reason` | character varying(1000) | yes | The words of the planner. Empty when the person lost access to the work. |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, booking_id` refers to `org.bookings`.

## org.warehouses

The stores of the facilities. A store stays at its facility.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `code` | character varying(50) | no |  |
| `name` | character varying(200) | no |  |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id` refers to `platform.tenants`.

## org.work_calendars

Versions of the hours in which an organization works. A policy lets nobody change or delete a published version.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `series_id` | uuid | no | Shared by all versions of one calendar. It is the id of the first version. |
| `number` | integer | no | Counts the versions of one calendar from 1. |
| `name` | character varying(200) | no |  |
| `time_zone` | character varying(200) | no |  |
| `hours` | jsonb | no | Weekday and minutes since local midnight, 0 to 1440, without overlaps. |
| `holidays` | date[] | no | Local days without working time. |
| `published_at` | timestamp with time zone | yes | Empty while the version is a draft. A calendar has at most one draft. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.work_materials

What work took over from its template besides the parts. A later change of the template changes nothing here.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `work_order_id` (key) | uuid | no |  |
| `expected_cost` | numeric(16,2) | yes | What the work is expected to cost. It is never added to the cost of anything. |
| `currency` | character varying(3) | yes |  |
| `procedure_version_id` | uuid | yes |  |
| `document_id` | uuid | yes | A file of the version of the procedure that the work asked for at that moment. |
| `vendor_id` | uuid | yes |  |
| `requires_parts` | boolean | no | The work starts only when its parts are there. |

`tenant_id, procedure_version_id, document_id` refers to `org.procedure_version_files`.

`tenant_id, vendor_id` refers to `org.vendors`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.work_order_comments

What people wrote about a work order. A comment never changes and never reaches the portal.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `author_id` | uuid | no |  |
| `text` | character varying(2000) | no |  |
| `mentioned_ids` | uuid[] | no | The memberships of the people the comment names, at most 20. |
| `created_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.work_order_counters

The last number of an organization in a year. The row lock makes numbers wait for each other.

API: read, add, change. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `year` (key) | integer | no |  |
| `last` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.work_order_dependencies

Work for another team that belongs to a main work. The key is the dependent work, so it has one main work and its costs count once.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `work_order_id` (key) | uuid | no |  |
| `main_work_order_id` | uuid | no |  |
| `facility_id` | uuid | no |  |
| `is_required` | boolean | no | The main work cannot be delivered before this work is finished. |
| `is_opened` | boolean | no | The dependent work was made for the main work. False when it was there before and was only linked. |
| `diagnosis` | character varying(4000) | no |  |
| `reason` | character varying(1000) | no |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, facility_id, main_work_order_id` refers to `org.work_orders`.

`tenant_id, facility_id, work_order_id` refers to `org.work_orders`.

## org.work_order_recurrences

The rules by which work is made again. A changed rule is a new version, and a version that no longer counts never changes.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `source_id` | uuid | no | The work whose fields are copied. At most one version for it is in force. |
| `number` | integer | no | 1, 2, 3 and so on for one source. |
| `mode` | character varying(50) | no | Calendar, or Closing for a distance after the closing of the latest work. |
| `unit` | character varying(50) | no |  |
| `every` | integer | no | 1 to 365 days, weeks or months. |
| `local_minute` | integer | yes | The minute of the day at the site. Set exactly for a rule by calendar. |
| `ends_on` | date | yes | The last day on which work is made. |
| `anchor_on` | date | no | The day from which a rule by calendar counts. A 31st comes back after a short month. |
| `latest_id` | uuid | no | The source, or what the rule made last. |
| `last_on` | date | yes | The last day at the site for which this or an earlier version made work. No version makes it or an earlier day again. |
| `next_on` | date | yes | The day at the site that names the next period. |
| `next_at` | timestamp with time zone | yes | Empty while the rule waits for a closing, and after its end. |
| `ended_at` | timestamp with time zone | yes | Set exactly together with the outcome. |
| `outcome` | character varying(50) | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, latest_id` refers to `org.work_orders`.

`tenant_id, source_id` refers to `org.work_orders`.

## org.work_order_template_follow_ups

Which template opens when a field of the procedure fails. The application refuses circles.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `template_id` (key) | uuid | no |  |
| `field_id` (key) | uuid | no | A field in the definition of the procedure. A newer version can have left it out. |
| `opens_template_id` | uuid | no | Never the template itself. |

`tenant_id, opens_template_id` refers to `org.work_order_templates`.

`tenant_id, template_id` refers to `org.work_order_templates`.

## org.work_order_template_parts

What new work of the template needs. Work keeps its own copy.

API: read, add, change, delete. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `template_id` (key) | uuid | no |  |
| `part_id` (key) | uuid | no |  |
| `quantity` | numeric(14,3) | no |  |
| `spare_quantity` | numeric(14,3) | no | What the person takes along as well. |
| `needs_serial` | boolean | no | Each piece is named by its serial number. |

`tenant_id, part_id` refers to `org.parts`.

`tenant_id, template_id` refers to `org.work_order_templates`.

## org.work_order_templates

What the form of new work starts with. Work that was made with a template keeps its own values.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `name` | character varying(200) | no | Unique in the organization. |
| `title` | character varying(200) | no | The subject that new work starts with. |
| `description` | character varying(4000) | no |  |
| `work_type_id` | uuid | no |  |
| `priority` | character varying(50) | no |  |
| `estimate_minutes` | integer | yes |  |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `department_id` | uuid | yes | The queue that work of this template goes to. |
| `procedure_id` | uuid | yes | New work gets the newest version of it. Empty for a simple template. |
| `currency` | character varying(3) | yes |  |
| `document_id` | uuid | yes | A file of the newest published version of the procedure. |
| `expected_cost` | numeric(16,2) | yes | What the work is expected to cost. It is never added to the cost of anything. |
| `requires_parts` | boolean | no | New work starts only when its parts are there. |
| `vendor_id` | uuid | yes |  |

`tenant_id, department_id` refers to `org.departments`.

`tenant_id, procedure_id, document_id` refers to `org.procedure_files`.

`tenant_id, procedure_id` refers to `org.procedures`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, vendor_id` refers to `org.vendors`.

`tenant_id, work_type_id` refers to `org.work_types`.

## org.work_orders

Requests of the portal and work. An approved request stays the same row, with the same number.

API: read, add, change, delete. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `year` | integer | no | The year of the number, in the time zone of the organization. |
| `sequence` | integer | no | The count within the year. Shown as `2026-00042`. |
| `is_request` | boolean | no | True when somebody asked for it in the portal. It stays true after the approval. |
| `status` | character varying(50) | no |  |
| `facility_id` | uuid | no |  |
| `location_id` | uuid | yes |  |
| `asset_id` | uuid | yes | It stands in the facility of the work when it is written; a trigger refuses another one. The asset can move to another facility later. The work keeps its own. |
| `category_id` | uuid | yes | Set for every request. |
| `work_type_id` | uuid | no |  |
| `priority` | character varying(50) | no |  |
| `title` | character varying(200) | no |  |
| `description` | character varying(4000) | no |  |
| `due_at` | timestamp with time zone | yes |  |
| `estimate_minutes` | integer | yes |  |
| `assignee_id` | uuid | yes | The member who does the work. Set in `Assigned`, empty in `Open`. |
| `team_id` | uuid | yes | The queue. It is a team of the same facility or a department, never both. |
| `department_id` | uuid | yes |  |
| `created_by` | uuid | no | The user who asked for it or planned it. It has no foreign key, like in the audit log. |
| `created_at` | timestamp with time zone | no |  |
| `decided_at` | timestamp with time zone | yes |  |
| `requester_message` | character varying(2000) | yes | What the requester reads about the decision. |
| `internal_note` | character varying(2000) | yes | The portal never shows it. |
| `cancel_reason` | character varying(1000) | yes |  |
| `version` | integer | no |  |
| `hold_note` | character varying(1000) | yes |  |
| `hold_reason` | character varying(50) | yes | Why the work rests. Empty again when it goes on. |
| `closure_code_id` | uuid | yes |  |
| `round_started_at` | timestamp with time zone | yes | When the present round of work began. Older photos do not count as evidence. |
| `solution` | character varying(4000) | yes | What was done, in the words of the person who delivered the work. |
| `submitted_at` | timestamp with time zone | yes | When the work was delivered last. |
| `submitted_by` | uuid | yes | The user who delivered the work last. |
| `closed_at` | timestamp with time zone | yes | Set exactly while the work is closed. |
| `review_note` | character varying(1000) | yes | Why the work was returned or reopened. Empty again with the next delivery. |
| `postponed_until` | timestamp with time zone | yes | When postponed work comes back. Set exactly while the work is postponed. |
| `remind_at` | timestamp with time zone | yes | When the worker reminds the assigned person, or else the planners. |
| `reminded_at` | timestamp with time zone | yes | When the reminder was handled. A new time for the reminder empties it. |
| `recurs_from_id` | uuid | yes | The source, when a rule made this work. |
| `sample_set_id` | uuid | yes | Set when the record was made as a sample, and never changed. The API can delete such rows only. |
| `procedure_version_id` | uuid | yes | The version whose questions the work asks. It does not change when a newer one is published. |
| `template_id` | uuid | yes | The template that filled the work last. |
| `field_rule_version_id` | uuid | yes |  |

`tenant_id, asset_id` refers to `org.assets`.

`tenant_id, closure_code_id` refers to `org.closure_codes`.

`tenant_id, department_id` refers to `org.departments`.

`tenant_id, facility_id` refers to `org.facilities`.

`tenant_id, field_rule_version_id` refers to `org.field_rule_versions`.

`tenant_id, facility_id, location_id` refers to `org.locations`.

`tenant_id, assignee_id` refers to `identity.memberships`.

`tenant_id, procedure_version_id` refers to `org.procedure_versions`.

`tenant_id, category_id` refers to `org.request_categories`.

`tenant_id, sample_set_id` refers to `identity.sample_sets`.

`tenant_id, facility_id, team_id` refers to `org.teams`.

`tenant_id, template_id` refers to `org.work_order_templates`.

`tenant_id, facility_id, recurs_from_id` refers to `org.work_orders`.

`tenant_id, work_type_id` refers to `org.work_types`.

## org.work_permit_crew

Who may work under a permit.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `permit_id` (key) | uuid | no |  |
| `membership_id` (key) | uuid | no |  |

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, permit_id` refers to `org.work_permits`.

## org.work_permit_requirements

What needs a permit of a type: a kind of work, a category or one work order.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `permit_type_id` | uuid | no |  |
| `work_type_id` | uuid | yes |  |
| `category_id` | uuid | yes |  |
| `work_order_id` | uuid | yes |  |
| `created_by` | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |
| `lifted_at` | timestamp with time zone | yes | When the need of one work order was lifted. The row stays, and the API cannot delete it. |
| `lifted_by` | uuid | yes | Who lifted it. This person never starts the work. |
| `lift_reason` | character varying(1000) | yes | Why the work needs no permit. |

`tenant_id, category_id` refers to `org.request_categories`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

`tenant_id, permit_type_id` refers to `org.work_permit_types`.

`tenant_id, work_type_id` refers to `org.work_types`.

## org.work_permit_type_versions

The published terms of a type. A row never changes, so an old permit still says what was agreed.

API: read, add. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `permit_type_id` | uuid | no |  |
| `number` | integer | no |  |
| `terms` | jsonb | no | The risks, the preconditions, the measures, the needed skills and the longest period in hours. |
| `published_at` | timestamp with time zone | no |  |
| `published_by` | uuid | no |  |

`tenant_id` refers to `platform.tenants`.

`tenant_id, permit_type_id` refers to `org.work_permit_types`.

## org.work_permit_types

The types of work permits of an organization. The three types of the system have a `key`, and the client translates it.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `key` | character varying(50) | yes |  |
| `name` | character varying(200) | yes | The name of a type that the organization wrote. Empty exactly for a type of the system. |
| `is_active` | boolean | no |  |
| `draft` | jsonb | yes | The terms that are not published yet. |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.work_permits

The work permits. A permit is bound to a work order, its place and a period.

API: read, add, change. Worker: read, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `permit_type_id` | uuid | no |  |
| `type_version_id` | uuid | no | The version of the terms that was agreed. A newer one needs a new permit. |
| `state` | character varying(50) | no |  |
| `applicant_id` | uuid | no |  |
| `scope_location_id` | uuid | yes | The place of the work when the permit was written. The permit ends when the work moves. |
| `scope_asset_id` | uuid | yes | The asset of the work when the permit was written. |
| `scope_work_type_id` | uuid | no | The kind of the work when the permit was written. |
| `scope_category_id` | uuid | yes | The category of the work when the permit was written. |
| `valid_from` | timestamp with time zone | no |  |
| `valid_until` | timestamp with time zone | no |  |
| `extra_measures` | character varying(4000) | yes |  |
| `renewed_from_id` | uuid | yes | The permit that this one continues. |
| `created_at` | timestamp with time zone | no |  |
| `submitted_at` | timestamp with time zone | yes |  |
| `reviewed_at` | timestamp with time zone | yes |  |
| `reviewed_by` | uuid | yes |  |
| `decided_at` | timestamp with time zone | yes |  |
| `decided_by` | uuid | yes | Who approved or refused it. Never the applicant. |
| `decision_note` | character varying(1000) | yes |  |
| `approval_file_id` | uuid | yes | The picture with the signature of the approver. |
| `started_at` | timestamp with time zone | yes |  |
| `started_by` | uuid | yes |  |
| `stopped_at` | timestamp with time zone | yes |  |
| `stopped_by` | uuid | yes |  |
| `stop_reason` | character varying(50) | yes | Why a permit was suspended: by a person, or because the work has changed. Empty when only its period ended. |
| `stop_note` | character varying(1000) | yes |  |
| `handed_back_at` | timestamp with time zone | yes |  |
| `handed_back_by` | uuid | yes |  |
| `hand_back_note` | character varying(1000) | yes |  |
| `hand_back_file_id` | uuid | yes | The picture with the signature at the hand-back of the place. |
| `closed_at` | timestamp with time zone | yes |  |
| `closed_by` | uuid | yes | Who closed it. Never the applicant and never the person who handed the place back. |
| `version` | integer | no |  |

`tenant_id, scope_asset_id` refers to `org.assets`.

`tenant_id, approval_file_id` refers to `org.files`.

`tenant_id, hand_back_file_id` refers to `org.files`.

`tenant_id, scope_location_id` refers to `org.locations`.

`tenant_id, scope_category_id` refers to `org.request_categories`.

`tenant_id` refers to `platform.tenants`.

`tenant_id, work_order_id` refers to `org.work_orders`.

`tenant_id, permit_type_id, type_version_id` refers to `org.work_permit_type_versions`.

`tenant_id, renewed_from_id` refers to `org.work_permits`.

`tenant_id, scope_work_type_id` refers to `org.work_types`.

## org.work_support_requests

What a technician asked the planners for. It changes nothing about the work.

API: read, add, change. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `work_order_id` | uuid | no |  |
| `kind` | character varying(50) | no |  |
| `membership_id` | uuid | no | Who had the work and asked. The request no longer counts once somebody else has the work. |
| `attempted` | character varying(2000) | no |  |
| `need` | character varying(1000) | no |  |
| `state` | character varying(50) | no | At most one row of each work order is `Waiting`. |
| `created_at` | timestamp with time zone | no |  |
| `decided_at` | timestamp with time zone | yes |  |
| `decided_by` | uuid | yes |  |
| `decision_note` | character varying(1000) | yes |  |
| `to_membership_id` | uuid | yes | Who got the work. Set exactly for an approved handover. |

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id, to_membership_id` refers to `identity.memberships`.

`tenant_id, work_order_id` refers to `org.work_orders`.

## org.work_type_grants

The kinds of work that a member is limited to. A member without a row sees every kind that the role allows.

API: read, add, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `membership_id` (key) | uuid | no |  |
| `work_type_id` (key) | uuid | no |  |
| `created_at` | timestamp with time zone | no |  |

`tenant_id, membership_id` refers to `identity.memberships`.

`tenant_id, work_type_id` refers to `org.work_types`.

## org.work_types

The kinds of work: fifteen of the system and those that the organization added.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `key` | character varying(50) | yes | Names a type of the system, which the client translates. Empty for an added type. |
| `name` | character varying(200) | yes | The name of an added type, unique in the organization. Set exactly when there is no key. |
| `is_active` | boolean | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |

`tenant_id` refers to `platform.tenants`.

## org.workforce_profiles

What a member can do. A member without a row has no skill and does every type of work.

API: read, add, change, delete. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `membership_id` (key) | uuid | no |  |
| `skill_ids` | uuid[] | no |  |
| `work_type_ids` | uuid[] | no | The only types of work that the person does. Empty means all of them. |
| `version` | integer | no |  |

`tenant_id, membership_id` refers to `identity.memberships`.

## platform.audit_events

Who did what. The runtime roles can add rows but never change or delete them.

API: read, add. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `actor_user_id` | uuid | yes | Empty when the system or an operator did it. |
| `action` | character varying(200) | no | For example `provider.enabled`. |
| `subject_type` | character varying(200) | no |  |
| `subject_id` | uuid | no |  |
| `details` | jsonb | no | Facts without secrets or personal data. |
| `correlation_id` | character varying(200) | yes | The trace of the request, as in the logs. |
| `occurred_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

## platform.idempotency_records

Requests that were sent with an `Idempotency-Key`, so that a repeat does nothing.

API: read, add. Worker: nothing.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `user_id` (key) | uuid | no |  |
| `operation` (key) | character varying(200) | no |  |
| `key` (key) | character varying(200) | no |  |
| `request_hash` | bytea | no | Shows whether a repeat has the same content. |
| `location` | character varying(500) | no | The address of what the first request created or changed. |
| `created_at` | timestamp with time zone | no |  |

`tenant_id` refers to `platform.tenants`.

## platform.outbox

Events that were stored with a change and wait for the worker.

API: read, add. Worker: read, add, change.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `tenant_id` | uuid | no |  |
| `type` | character varying(200) | no |  |
| `payload` | jsonb | no |  |
| `deduplication_key` | character varying(200) | no | An event with the same key is stored once. |
| `correlation_id` | character varying(200) | yes |  |
| `occurred_at` | timestamp with time zone | no |  |
| `available_at` | timestamp with time zone | no | Not before this time. A failure moves it into the future. |
| `attempts` | integer | no | After eight attempts the event is set aside. |
| `lease_id` | uuid | yes | The worker run that has taken the event. |
| `leased_until` | timestamp with time zone | yes | After this time another worker may take it. |
| `processed_at` | timestamp with time zone | yes |  |
| `dead_lettered_at` | timestamp with time zone | yes | Set aside after the last attempt. See `dead-letters` of the migrator. |
| `last_error` | character varying(1000) | yes |  |

`tenant_id` refers to `platform.tenants`.

## platform.outbox_deliveries

Which consumer has finished which event, so that a repeat skips it.

API: read. Worker: read, add.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `tenant_id` (key) | uuid | no |  |
| `message_id` (key) | uuid | no |  |
| `consumer` (key) | character varying(200) | no |  |
| `delivered_at` | timestamp with time zone | no |  |

`tenant_id, message_id` refers to `platform.outbox`.

## platform.tenants

The organizations. Every other row belongs to one of them, directly or through a person.

API: read, add, change. Worker: read.

| Column | Type | Empty allowed | Note |
| --- | --- | --- | --- |
| `id` (key) | uuid | no |  |
| `slug` | character varying(50) | no | The name in addresses, for example at sign-in. |
| `name` | character varying(200) | no |  |
| `default_locale` | character varying(10) | no |  |
| `time_zone` | character varying(64) | no |  |
| `created_at` | timestamp with time zone | no |  |
| `version` | integer | no |  |
| `personal_data_note` | character varying(2000) | yes | What the organization tells people about keeping and deleting their data. |
| `is_tour_open` | boolean | no | Whether the start page shows the next steps to the administrators. |
| `sector` | character varying(50) | yes | The field of work that the founder chose. Empty for an organization of the operator. |
| `repeat_days` | integer | no | The days in which a second fault of the same kind at the same asset counts as a repeated one. |
