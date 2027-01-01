namespace ProteoFM.Migrator;

/// <summary>Grants and policies of the first schema. Later cards add their own in their own migration.</summary>
internal static class RowLevelSecurity
{
    public const string Initial =
        """
        REVOKE ALL ON SCHEMA public FROM PUBLIC;
        GRANT USAGE ON SCHEMA platform, identity, org TO proteofm_api, proteofm_worker;

        -- A missing, or reset and therefore empty, setting gives NULL. NULL matches no row.
        CREATE FUNCTION platform.current_tenant_id() RETURNS uuid LANGUAGE sql STABLE PARALLEL SAFE
            AS $$ SELECT nullif(current_setting('app.tenant_id', true), '')::uuid $$;
        CREATE FUNCTION platform.current_user_id() RETURNS uuid LANGUAGE sql STABLE PARALLEL SAFE
            AS $$ SELECT nullif(current_setting('app.user_id', true), '')::uuid $$;

        DO $$
        DECLARE target regclass;
        BEGIN
            FOR target IN SELECT c.oid::regclass FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname IN ('platform', 'identity', 'org') AND c.relkind = 'r'
            LOOP
                EXECUTE format('ALTER TABLE %s ENABLE ROW LEVEL SECURITY', target);
                EXECUTE format('ALTER TABLE %s FORCE ROW LEVEL SECURITY', target);
            END LOOP;
            FOREACH target IN ARRAY ARRAY['org.facilities', 'identity.role_assignments', 'identity.auth_providers',
                'identity.auth_provider_domains', 'identity.external_identities', 'platform.audit_events',
                'platform.idempotency_records', 'platform.outbox', 'platform.outbox_deliveries',
                'identity.memberships', 'identity.sessions']::regclass[]
            LOOP
                EXECUTE format('CREATE POLICY tenant_rows ON %s USING (tenant_id = platform.current_tenant_id()) '
                    'WITH CHECK (tenant_id = platform.current_tenant_id())', target);
            END LOOP;
        END $$;

        CREATE POLICY own_memberships ON identity.memberships FOR SELECT
            USING (user_id = platform.current_user_id());

        CREATE POLICY current_tenant ON platform.tenants
            USING (id = platform.current_tenant_id()) WITH CHECK (id = platform.current_tenant_id());
        CREATE POLICY own_tenants ON platform.tenants FOR SELECT
            USING (EXISTS (SELECT 1 FROM identity.memberships m
                WHERE m.tenant_id = tenants.id AND m.user_id = platform.current_user_id() AND m.is_active));
        -- Before sign-in the caller knows a slug and nothing else.
        CREATE POLICY tenant_by_slug ON platform.tenants FOR SELECT
            USING (slug = nullif(current_setting('app.tenant_slug', true), ''));
        CREATE POLICY owner_tenants ON platform.tenants FOR SELECT TO proteofm_owner USING (true);

        -- A person can belong to several organizations. Only the person reaches the account itself.
        CREATE POLICY own_user ON identity.users
            USING (id = platform.current_user_id()) WITH CHECK (id = platform.current_user_id());
        CREATE POLICY own_user_rows ON identity.user_tokens
            USING (user_id = platform.current_user_id()) WITH CHECK (user_id = platform.current_user_id());
        CREATE POLICY own_user_rows ON identity.user_claims
            USING (user_id = platform.current_user_id()) WITH CHECK (user_id = platform.current_user_id());
        CREATE POLICY own_user_rows ON identity.user_logins
            USING (user_id = platform.current_user_id()) WITH CHECK (user_id = platform.current_user_id());

        -- The bootstrap command checks one address, so that it never takes over an existing account.
        CREATE POLICY owner_user_by_name ON identity.users FOR SELECT TO proteofm_owner
            USING (normalized_user_name = nullif(current_setting('app.user_name', true), ''));
        -- The view below runs as the owner and shows members without credentials.
        CREATE POLICY owner_member_users ON identity.users FOR SELECT TO proteofm_owner
            USING (EXISTS (SELECT 1 FROM identity.memberships m
                WHERE m.user_id = users.id AND m.tenant_id = platform.current_tenant_id()));
        CREATE VIEW identity.member_profiles WITH (security_barrier) AS
            SELECT m.tenant_id, u.id AS user_id, u.display_name, u.email, u.normalized_user_name, u.locale, u.time_zone
            FROM identity.users u JOIN identity.memberships m ON m.user_id = u.id
            WHERE m.tenant_id = platform.current_tenant_id();

        -- A cookie names its session before the tenant is known. The caller must hold the full key hash.
        CREATE POLICY session_by_key ON identity.sessions FOR SELECT
            USING (key_hash = decode(nullif(current_setting('app.session_key_hash', true), ''), 'hex'));

        -- A changed password ends the sessions of the person in every organization.
        CREATE POLICY own_sessions ON identity.sessions FOR SELECT USING (user_id = platform.current_user_id());
        CREATE POLICY end_own_sessions ON identity.sessions FOR DELETE USING (user_id = platform.current_user_id());

        -- The worker signs mailed links with the security stamp. It reads no other column of an account.
        CREATE POLICY worker_member_users ON identity.users FOR SELECT TO proteofm_worker
            USING (EXISTS (SELECT 1 FROM identity.memberships m
                WHERE m.user_id = users.id AND m.tenant_id = platform.current_tenant_id()));

        -- The worker leases events of every tenant, then handles each one inside its own tenant.
        CREATE POLICY worker_lease ON platform.outbox FOR SELECT TO proteofm_worker USING (true);
        CREATE POLICY worker_lease_update ON platform.outbox FOR UPDATE TO proteofm_worker
            USING (true) WITH CHECK (true);

        -- Creating accounts and memberships needs an invitation. The card that adds invitations grants it.
        GRANT SELECT, UPDATE ON platform.tenants, identity.users TO proteofm_api;
        GRANT SELECT, INSERT, UPDATE ON org.facilities TO proteofm_api;
        GRANT SELECT, UPDATE (is_active, is_emergency_admin, version) ON identity.memberships TO proteofm_api;
        GRANT SELECT, INSERT, UPDATE, DELETE ON identity.role_assignments, identity.auth_providers,
            identity.auth_provider_domains, identity.external_identities, identity.sessions,
            identity.user_tokens, identity.user_claims, identity.user_logins TO proteofm_api;
        GRANT SELECT, INSERT ON platform.audit_events, platform.idempotency_records, platform.outbox TO proteofm_api;
        GRANT SELECT ON platform.outbox_deliveries, identity.member_profiles TO proteofm_api;

        GRANT SELECT ON platform.tenants, org.facilities, identity.memberships, identity.role_assignments,
            identity.member_profiles TO proteofm_worker;
        GRANT SELECT (id, security_stamp) ON identity.users TO proteofm_worker;
        GRANT SELECT, INSERT ON platform.audit_events, platform.outbox_deliveries TO proteofm_worker;
        GRANT SELECT, UPDATE (available_at, attempts, lease_id, leased_until, processed_at, dead_lettered_at, last_error)
            ON platform.outbox TO proteofm_worker;

        CREATE FUNCTION identity.keep_emergency_admin() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            -- Two administrators removing each other at once must not both succeed.
            PERFORM pg_advisory_xact_lock(hashtextextended(OLD.tenant_id::text, 0));
            IF NOT EXISTS (SELECT 1 FROM identity.memberships m WHERE m.tenant_id = OLD.tenant_id
                AND m.id <> OLD.id AND m.is_active AND m.is_emergency_admin) THEN
                RAISE EXCEPTION 'The last emergency administrator cannot be removed.'
                    USING ERRCODE = 'check_violation', CONSTRAINT = 'ck_memberships_last_emergency_admin';
            END IF;
            RETURN CASE TG_OP WHEN 'DELETE' THEN OLD ELSE NEW END;
        END $$;
        CREATE TRIGGER keep_emergency_admin_on_update BEFORE UPDATE ON identity.memberships FOR EACH ROW
            WHEN (OLD.is_active AND OLD.is_emergency_admin AND NOT (NEW.is_active AND NEW.is_emergency_admin))
            EXECUTE FUNCTION identity.keep_emergency_admin();
        CREATE TRIGGER keep_emergency_admin_on_delete BEFORE DELETE ON identity.memberships FOR EACH ROW
            WHEN (OLD.is_active AND OLD.is_emergency_admin) EXECUTE FUNCTION identity.keep_emergency_admin();
        """;

    public const string Federation =
        """
        ALTER TABLE identity.identity_link_requests ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.identity_link_requests FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.identity_link_requests
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE, DELETE ON identity.identity_link_requests TO proteofm_api;

        -- A callback names its provider before the tenant is known. Provider identifiers are globally unique.
        CREATE POLICY provider_by_id ON identity.auth_providers FOR SELECT TO proteofm_api
            USING (id = nullif(current_setting('app.provider_id', true), '')::uuid);
        """;

    public const string Locations =
        """
        ALTER TABLE org.locations ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.locations FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.locations
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE ON org.locations TO proteofm_api;

        -- The view reads with the rights of the caller, so the policies of both tables hold.
        CREATE VIEW org.location_nodes WITH (security_invoker) AS
            SELECT tenant_id, id, id AS facility_id, NULL::uuid AS parent_id, 'Facility' AS kind, code, name,
                time_zone, is_active, version
            FROM org.facilities
            UNION ALL
            SELECT tenant_id, id, facility_id, coalesce(parent_id, facility_id), kind, code, name,
                NULL, is_active, version
            FROM org.locations;
        GRANT SELECT ON org.location_nodes TO proteofm_api;
        """;

    public const string DepartmentsAndTeams =
        """
        ALTER TABLE org.departments ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.departments FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.departments
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE ON org.departments TO proteofm_api;

        ALTER TABLE org.department_members ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.department_members FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.department_members
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON org.department_members TO proteofm_api;

        ALTER TABLE org.teams ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.teams FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.teams
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE ON org.teams TO proteofm_api;

        ALTER TABLE org.team_members ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.team_members FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.team_members
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON org.team_members TO proteofm_api;
        """;

    public const string Invitations =
        """
        ALTER TABLE identity.invitations ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.invitations FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.invitations
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        -- The link carries a code before the tenant is known. The caller must hold the full hash of the code.
        CREATE POLICY invitation_by_code ON identity.invitations FOR SELECT TO proteofm_api
            USING (code_hash = decode(nullif(current_setting('app.invitation_code_hash', true), ''), 'hex'));
        GRANT SELECT, INSERT, UPDATE ON identity.invitations TO proteofm_api;
        GRANT SELECT, UPDATE (code_hash) ON identity.invitations TO proteofm_worker;

        ALTER TABLE identity.invitation_grants ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.invitation_grants FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.invitation_grants
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON identity.invitation_grants TO proteofm_api;

        -- Only who holds the code learns whether the invited address has an account.
        CREATE POLICY invited_user ON identity.users FOR SELECT TO proteofm_api
            USING (EXISTS (SELECT 1 FROM identity.invitations i
                WHERE i.normalized_email = users.normalized_user_name AND i.status = 'Pending'
                AND i.code_hash = decode(nullif(current_setting('app.invitation_code_hash', true), ''), 'hex')));

        -- An account and a membership come into being only through the person they belong to.
        CREATE POLICY own_new_membership ON identity.memberships AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (user_id = platform.current_user_id() AND NOT is_emergency_admin);
        GRANT INSERT ON identity.users, identity.memberships TO proteofm_api;
        """;

    public const string Joining =
        """
        ALTER TABLE identity.join_links ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.join_links FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.join_links
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        -- The link carries a code before the tenant is known. The caller must hold the full hash of the code.
        CREATE POLICY join_link_by_code ON identity.join_links FOR SELECT TO proteofm_api
            USING (code_hash = decode(nullif(current_setting('app.join_code_hash', true), ''), 'hex'));
        GRANT SELECT, INSERT, UPDATE (uses, revoked_at, version) ON identity.join_links TO proteofm_api;

        ALTER TABLE identity.join_proofs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.join_proofs FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.join_proofs
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY join_proof_by_code ON identity.join_proofs FOR SELECT TO proteofm_api
            USING (code_hash = decode(nullif(current_setting('app.join_code_hash', true), ''), 'hex'));
        GRANT SELECT, INSERT, DELETE ON identity.join_proofs TO proteofm_api;
        GRANT SELECT, UPDATE (code_hash) ON identity.join_proofs TO proteofm_worker;

        ALTER TABLE identity.join_requests ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.join_requests FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.join_requests
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        -- Nobody files a request in the name of another person.
        CREATE POLICY own_new_request ON identity.join_requests AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (user_id = platform.current_user_id() AND status = 'Pending');
        GRANT SELECT, INSERT, UPDATE (status, version) ON identity.join_requests TO proteofm_api;
        GRANT SELECT ON identity.join_requests TO proteofm_worker;

        -- Only who holds the code from the message learns whether the address has an account.
        CREATE POLICY proven_user ON identity.users FOR SELECT TO proteofm_api
            USING (EXISTS (SELECT 1 FROM identity.join_proofs p
                WHERE p.normalized_email = users.normalized_user_name
                AND p.code_hash = decode(nullif(current_setting('app.join_code_hash', true), ''), 'hex')));

        -- A membership comes into being through its person, or while that person's own request is open.
        DROP POLICY own_new_membership ON identity.memberships;
        CREATE POLICY own_new_membership ON identity.memberships AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (NOT is_emergency_admin AND (user_id = platform.current_user_id()
                OR EXISTS (SELECT 1 FROM identity.join_requests r
                    WHERE r.tenant_id = memberships.tenant_id AND r.user_id = memberships.user_id
                    AND r.status = 'Pending')));
        """;

    public const string AssetCategories =
        """
        ALTER TABLE org.asset_categories ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.asset_categories FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.asset_categories
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (code, name, is_active, version) ON org.asset_categories TO proteofm_api;

        ALTER TABLE org.asset_attribute_definitions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.asset_attribute_definitions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.asset_attribute_definitions
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE,
            UPDATE ("group", label, type, unit, options, is_required, position, is_active) ON org.asset_attribute_definitions TO proteofm_api;

        ALTER TABLE org.asset_attribute_values ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.asset_attribute_values FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.asset_attribute_values
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT ON org.asset_attribute_values TO proteofm_api;
        """;

    public const string AssetLabels =
        """
        ALTER TABLE org.asset_labels ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.asset_labels FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.asset_labels
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (revoked_at) ON org.asset_labels TO proteofm_api;
        """;

    public const string LocationLabels =
        """
        ALTER TABLE org.location_labels ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.location_labels FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.location_labels
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (revoked_at) ON org.location_labels TO proteofm_api;
        """;

    /// <summary>
    /// The version before does not know files of locations, so the way back stops while there is one. The owner sees the
    /// rows only while the rules do not bind it.
    /// </summary>
    public const string NoLocationFiles =
        """
        ALTER TABLE org.files NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.files WHERE purpose = 'Location') THEN
                RAISE EXCEPTION 'There are files of locations. Delete them before you go back to the version before.';
            END IF;
        END $$;
        ALTER TABLE org.files FORCE ROW LEVEL SECURITY;
        """;

    public const string Files =
        """
        ALTER TABLE org.files ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.files FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.files
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON org.files TO proteofm_api;
        """;

    public const string Assets =
        """
        ALTER TABLE org.assets ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.assets FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.assets
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT,
            UPDATE (location_id, parent_id, category_id, code, name, brand, model, serial_number, criticality,
                operating_status, installed_on, warranty_starts_on, warranty_ends_on, department_id, responsible_id,
                maintainer_id, inspector_id, is_active, version) ON org.assets TO proteofm_api;
        GRANT INSERT, DELETE, UPDATE (value) ON org.asset_attribute_values TO proteofm_api;
        """;

    // The rows of the present organizations go in first: once the policies are forced, they bind the owner as well.
    public const string WorkCatalog =
        """
        INSERT INTO org.work_types (tenant_id, id, key, is_active, created_at, version)
            SELECT tenants.id, gen_random_uuid(), keys.key, true, now(), 1
            FROM platform.tenants, unnest(ARRAY['preventive', 'corrective', 'predictive', 'calibration', 'inspection',
                'compliance', 'emergency', 'service_request']) AS keys(key);

        ALTER TABLE org.request_categories ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.request_categories FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.request_categories
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (name, priority, is_active, version) ON org.request_categories TO proteofm_api;

        ALTER TABLE org.work_types ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_types FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_types
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (name, is_active, version) ON org.work_types TO proteofm_api;
        """;

    public const string WorkOrders =
        """
        ALTER TABLE org.work_orders ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_orders FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_orders
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT,
            UPDATE (status, location_id, asset_id, category_id, work_type_id, priority, title, description, due_at,
                estimate_minutes, assignee_id, team_id, department_id, decided_at, requester_message, internal_note,
                cancel_reason, version) ON org.work_orders TO proteofm_api;

        ALTER TABLE org.work_order_counters ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_order_counters FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_order_counters
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (last) ON org.work_order_counters TO proteofm_api;
        """;

    /// <summary>Rights and policy of the templates for new work.</summary>
    public const string WorkOrderTemplates =
        """
        ALTER TABLE org.work_order_templates ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_order_templates FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_order_templates
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT,
            UPDATE (name, title, description, work_type_id, priority, estimate_minutes, is_active, version)
            ON org.work_order_templates TO proteofm_api;
        """;

    /// <summary>Rights and policies of the procedures. Nobody gets the right to change or delete a published version.</summary>
    public const string Procedures =
        """
        ALTER TABLE org.procedures ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.procedures FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.procedures
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT,
            UPDATE (code, title, description, sector, sub_sector, asset_category_id, work_type_id, draft, is_active,
                version) ON org.procedures TO proteofm_api;

        ALTER TABLE org.procedure_versions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.procedure_versions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.procedure_versions
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.procedure_versions TO proteofm_api;
        """;

    /// <summary>
    /// Rights and policies of the files of the procedures. A link of a published version stays for ever. The worker takes a
    /// refused file away from the drafts when its quarantine ends.
    /// </summary>
    public const string ProcedureFiles =
        """
        ALTER TABLE org.procedure_files ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.procedure_files FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.procedure_files
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON org.procedure_files TO proteofm_api;
        GRANT SELECT, DELETE ON org.procedure_files TO proteofm_worker;

        ALTER TABLE org.procedure_version_files ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.procedure_version_files FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.procedure_version_files
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.procedure_version_files TO proteofm_api;
        """;

    /// <summary>Takes back <see cref="ProcedureFiles"/>. The tables go with their own rules.</summary>
    public const string ProcedureFilesDown =
        """
        -- The version before does not know this purpose. The owner sees rows only while the rules do not bind it.
        ALTER TABLE org.files NO FORCE ROW LEVEL SECURITY;
        DELETE FROM org.files WHERE purpose = 'Procedure';
        ALTER TABLE org.files FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>
    /// Rights and policy of the links between templates, and rights on what templates and work name. The worker finds the
    /// newest version for repeated work and cannot read what stands in it.
    /// </summary>
    public const string ProcedureBinding =
        """
        ALTER TABLE org.work_order_template_follow_ups ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_order_template_follow_ups FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_order_template_follow_ups
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE, UPDATE (opens_template_id)
            ON org.work_order_template_follow_ups TO proteofm_api;
        GRANT UPDATE (department_id, procedure_id) ON org.work_order_templates TO proteofm_api;
        GRANT UPDATE (template_id, procedure_version_id) ON org.work_orders TO proteofm_api;
        GRANT SELECT (tenant_id, id, procedure_id, number) ON org.procedure_versions TO proteofm_worker;
        """;

    public const string ProcedureBindingDown =
        """
        REVOKE SELECT (tenant_id, id, procedure_id, number) ON org.procedure_versions FROM proteofm_worker;
        """;

    /// <summary>
    /// The right to name a procedure in the draft of a plan. The policy of the revisions keeps the published ones, and the
    /// right goes with its column.
    /// </summary>
    public const string MaintenanceProcedures =
        """
        GRANT UPDATE (procedure_id) ON org.maintenance_plan_revisions TO proteofm_api;
        """;

    /// <summary>Rights and policy of the worked time, and rights on the reason of a pause.</summary>
    public const string TimeEntries =
        """
        ALTER TABLE org.time_entries ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.time_entries FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.time_entries
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (ended_at, minutes) ON org.time_entries TO proteofm_api;
        GRANT UPDATE (hold_reason, hold_note) ON org.work_orders TO proteofm_api;
        """;

    public const string Evidence =
        """
        ALTER TABLE org.closure_codes ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.closure_codes FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.closure_codes
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (name, is_active, version) ON org.closure_codes TO proteofm_api;
        GRANT UPDATE (requires_photo, requires_closure_code, least_minutes) ON org.request_categories TO proteofm_api;
        GRANT UPDATE (round_started_at, solution, closure_code_id, submitted_by, submitted_at)
            ON org.work_orders TO proteofm_api;
        """;

    public const string Closing =
        "GRANT UPDATE (review_note, closed_at) ON org.work_orders TO proteofm_api;";

    /// <summary>The worker finds postponed work of every tenant, then handles each one inside its own tenant.</summary>
    public const string Postponement =
        """
        CREATE POLICY worker_postponed ON org.work_orders FOR SELECT TO proteofm_worker USING (status = 'Postponed');
        GRANT UPDATE (postponed_until) ON org.work_orders TO proteofm_api;
        GRANT SELECT, UPDATE (status, assignee_id, postponed_until, version) ON org.work_orders TO proteofm_worker;
        """;

    /// <summary>A published calendar can be read, but nobody changes or deletes it.</summary>
    public const string Calendars =
        """
        ALTER TABLE org.work_calendars ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_calendars FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_calendars
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_drafts_change ON org.work_calendars AS RESTRICTIVE FOR UPDATE
            USING (published_at IS NULL) WITH CHECK (true);
        CREATE POLICY only_drafts_go ON org.work_calendars AS RESTRICTIVE FOR DELETE USING (published_at IS NULL);
        GRANT SELECT, INSERT, DELETE, UPDATE (name, time_zone, hours, holidays, published_at, version)
            ON org.work_calendars TO proteofm_api;
        """;

    /// <summary>
    /// A published policy and an ended period stay as they are, whoever asks. The worker keeps the clock of work that
    /// it brings back.
    /// </summary>
    public const string Sla =
        """
        ALTER TABLE org.sla_policies ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.sla_policies FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.sla_policies
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_drafts_change ON org.sla_policies AS RESTRICTIVE FOR UPDATE
            USING (published_at IS NULL) WITH CHECK (true);
        CREATE POLICY only_drafts_go ON org.sla_policies AS RESTRICTIVE FOR DELETE USING (published_at IS NULL);
        GRANT SELECT, INSERT, DELETE, UPDATE (calendar_series_id, targets, pausing_reasons, published_at, version)
            ON org.sla_policies TO proteofm_api;

        ALTER TABLE org.sla_periods ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.sla_periods FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.sla_periods
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_open_periods_change ON org.sla_periods AS RESTRICTIVE FOR UPDATE
            USING (ended_at IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (priority, response_due_at, responded_at, resolution_due_at, paused_at, paused_time,
            ended_at, outcome) ON org.sla_periods TO proteofm_api;

        GRANT SELECT ON org.sla_policies, org.work_calendars TO proteofm_worker;
        GRANT SELECT, UPDATE (priority, response_due_at, responded_at, resolution_due_at, paused_at, paused_time,
            ended_at, outcome) ON org.sla_periods TO proteofm_worker;
        """;

    /// <summary>
    /// An escalation is only added, never changed. The worker finds due periods of every organization, and nothing else
    /// of them.
    /// </summary>
    public const string Escalations =
        """
        ALTER TABLE org.escalation_rule_sets ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.escalation_rule_sets FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.escalation_rule_sets
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE, UPDATE (levels, version) ON org.escalation_rule_sets TO proteofm_api;

        ALTER TABLE org.escalations ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.escalations FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.escalations
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.escalations TO proteofm_api;
        GRANT INSERT ON org.escalations TO proteofm_worker;

        CREATE POLICY worker_escalations ON org.sla_periods FOR SELECT TO proteofm_worker
            USING (next_escalation_at IS NOT NULL);
        GRANT UPDATE (escalated_level, next_escalation_at) ON org.sla_periods TO proteofm_api, proteofm_worker;
        """;

    /// <summary>
    /// A comment never changes. A person reads and marks only their own notifications and keeps only their own
    /// preferences. The worker writes the notifications, finds the reminders of every tenant and handles each one
    /// inside its own tenant.
    /// </summary>
    public const string Notifications =
        """
        ALTER TABLE org.work_order_comments ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_order_comments FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_order_comments
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.work_order_comments TO proteofm_api;

        ALTER TABLE org.notifications ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.notifications FORCE ROW LEVEL SECURITY;
        CREATE POLICY own_rows ON org.notifications TO proteofm_api
            USING (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id())
            WITH CHECK (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id());
        CREATE POLICY tenant_rows ON org.notifications TO proteofm_worker
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, UPDATE (read_at) ON org.notifications TO proteofm_api;
        GRANT SELECT, INSERT ON org.notifications TO proteofm_worker;

        ALTER TABLE org.notification_preferences ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.notification_preferences FORCE ROW LEVEL SECURITY;
        CREATE POLICY own_rows ON org.notification_preferences TO proteofm_api
            USING (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id())
            WITH CHECK (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id());
        CREATE POLICY tenant_rows ON org.notification_preferences FOR SELECT TO proteofm_worker
            USING (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (comments, mentions, overdue, status, email)
            ON org.notification_preferences TO proteofm_api;
        GRANT SELECT ON org.notification_preferences TO proteofm_worker;

        CREATE POLICY worker_reminders ON org.work_orders FOR SELECT TO proteofm_worker
            USING (remind_at IS NOT NULL AND reminded_at IS NULL);
        GRANT UPDATE (remind_at, reminded_at) ON org.work_orders TO proteofm_api;
        GRANT UPDATE (reminded_at) ON org.work_orders TO proteofm_worker;
        GRANT SELECT ON org.team_members, org.department_members TO proteofm_worker;
        GRANT INSERT ON platform.outbox TO proteofm_worker;
        """;

    /// <summary>
    /// A version that no longer counts stays as it is. The worker reads the due rules of every organization, and makes
    /// the work inside the organization of the rule. The clock of that work copies the escalation levels.
    /// </summary>
    public const string Recurrence =
        """
        ALTER TABLE org.work_order_recurrences ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_order_recurrences FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_order_recurrences
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_rules_in_force_change ON org.work_order_recurrences AS RESTRICTIVE FOR UPDATE
            USING (ended_at IS NULL) WITH CHECK (true);
        CREATE POLICY worker_due ON org.work_order_recurrences FOR SELECT TO proteofm_worker
            USING (next_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (latest_id, next_on, next_at, ended_at, outcome)
            ON org.work_order_recurrences TO proteofm_api;
        GRANT SELECT, UPDATE (latest_id, next_on, next_at, ended_at, outcome)
            ON org.work_order_recurrences TO proteofm_worker;

        GRANT INSERT ON org.work_orders, org.sla_periods TO proteofm_worker;
        GRANT SELECT, INSERT, UPDATE (last) ON org.work_order_counters TO proteofm_worker;
        GRANT SELECT (tenant_id, id, is_active) ON org.locations, org.assets, org.teams, org.departments
            TO proteofm_worker;
        GRANT SELECT ON org.escalation_rule_sets TO proteofm_worker;
        """;

    /// <summary>
    /// The worker notes the last day that was made. It leaves out a category out of use, and takes the present place of
    /// an asset.
    /// </summary>
    public const string RecurrenceDays =
        """
        GRANT UPDATE (last_on) ON org.work_order_recurrences TO proteofm_worker;
        GRANT SELECT (facility_id, location_id) ON org.assets TO proteofm_worker;
        GRANT SELECT (tenant_id, id, is_active) ON org.request_categories TO proteofm_worker;
        """;

    /// <summary>
    /// The worker checks again who sees a work order and writes its PDF. It reads the names that stand on the page,
    /// and no more of those records.
    /// </summary>
    public const string PdfMail =
        """
        GRANT SELECT ON org.locations, org.location_nodes, org.team_members, org.department_members TO proteofm_worker;
        GRANT SELECT (id, tenant_id, name) ON org.teams, org.departments, org.closure_codes, org.request_categories
            TO proteofm_worker;
        GRANT SELECT (id, tenant_id, key, name) ON org.work_types TO proteofm_worker;
        GRANT SELECT (id, tenant_id, code, name) ON org.assets TO proteofm_worker;
        """;

    /// <summary>
    /// The worker looks over every organization only while it has chosen none. A later policy of this kind needs the same
    /// condition. The triggers guard relations between facilities that a foreign key cannot express.
    /// </summary>
    public const string Integrity =
        """
        ALTER POLICY worker_lease ON platform.outbox USING (platform.current_tenant_id() IS NULL);
        ALTER POLICY worker_lease_update ON platform.outbox
            USING (platform.current_tenant_id() IS NULL) WITH CHECK (platform.current_tenant_id() IS NULL);
        ALTER POLICY worker_postponed ON org.work_orders
            USING (platform.current_tenant_id() IS NULL AND status = 'Postponed');
        ALTER POLICY worker_escalations ON org.sla_periods
            USING (platform.current_tenant_id() IS NULL AND next_escalation_at IS NOT NULL);
        ALTER POLICY worker_reminders ON org.work_orders
            USING (platform.current_tenant_id() IS NULL AND remind_at IS NOT NULL AND reminded_at IS NULL);
        ALTER POLICY worker_due ON org.work_order_recurrences
            USING (platform.current_tenant_id() IS NULL AND next_at IS NOT NULL);

        -- An asset can move later, and the work keeps its facility. So only writing the relation is checked.
        CREATE FUNCTION org.check_work_order_asset() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.assets a WHERE a.tenant_id = NEW.tenant_id AND a.id = NEW.asset_id
                AND a.facility_id <> NEW.facility_id) THEN
                RAISE EXCEPTION 'The asset stands in another facility.'
                    USING ERRCODE = 'foreign_key_violation', CONSTRAINT = 'tr_work_orders_asset_facility';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER check_asset_on_insert BEFORE INSERT ON org.work_orders FOR EACH ROW
            WHEN (NEW.asset_id IS NOT NULL) EXECUTE FUNCTION org.check_work_order_asset();
        CREATE TRIGGER check_asset_on_update BEFORE UPDATE ON org.work_orders FOR EACH ROW
            WHEN (NEW.asset_id IS NOT NULL AND (NEW.asset_id, NEW.facility_id) IS DISTINCT FROM
                (OLD.asset_id, OLD.facility_id))
            EXECUTE FUNCTION org.check_work_order_asset();

        -- A policy without a facility counts everywhere.
        CREATE FUNCTION org.check_sla_period_policy() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.sla_policies p JOIN org.work_orders w ON w.tenant_id = p.tenant_id
                WHERE p.tenant_id = NEW.tenant_id AND p.id = NEW.policy_id AND w.id = NEW.work_order_id
                AND p.facility_id <> w.facility_id) THEN
                RAISE EXCEPTION 'The policy belongs to another facility.'
                    USING ERRCODE = 'foreign_key_violation', CONSTRAINT = 'tr_sla_periods_policy_facility';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER check_policy_on_insert BEFORE INSERT ON org.sla_periods FOR EACH ROW
            EXECUTE FUNCTION org.check_sla_period_policy();
        """;

    /// <summary>
    /// The API adds a file only as one that nobody has scanned, and changes no state. The worker finds the files and the
    /// left-over content of every organization while it has chosen none, and handles each one inside its organization.
    /// </summary>
    public const string FileScanning =
        """
        CREATE POLICY new_files_wait ON org.files AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (scan_state = 'Waiting');
        CREATE POLICY worker_files ON org.files FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND action_due_at IS NOT NULL);
        GRANT SELECT, DELETE, UPDATE (scan_state, scan_attempts, action_due_at, scanned_at)
            ON org.files TO proteofm_worker;

        ALTER TABLE org.file_deletions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.file_deletions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.file_deletions
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_deletions ON org.file_deletions FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL);
        GRANT SELECT, INSERT, DELETE, UPDATE (due_at, attempts) ON org.file_deletions TO proteofm_worker;
        """;

    /// <summary>Takes back <see cref="FileScanning"/>. The table of the deletions goes with its own rules.</summary>
    public const string FileScanningDown =
        """
        REVOKE ALL ON org.files FROM proteofm_worker;
        DROP POLICY worker_files ON org.files;
        DROP POLICY new_files_wait ON org.files;

        -- The version before does not know these kinds. The owner sees rows only while the rules do not bind it.
        ALTER TABLE org.notifications NO FORCE ROW LEVEL SECURITY;
        DELETE FROM org.notifications WHERE kind IN ('FileRefused', 'FileUncheckable');
        ALTER TABLE org.notifications FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>Takes back <see cref="Integrity"/> and restores the policies as they were before.</summary>
    public const string IntegrityDown =
        """
        DROP TRIGGER check_policy_on_insert ON org.sla_periods;
        DROP FUNCTION org.check_sla_period_policy();
        DROP TRIGGER check_asset_on_update ON org.work_orders;
        DROP TRIGGER check_asset_on_insert ON org.work_orders;
        DROP FUNCTION org.check_work_order_asset();

        ALTER POLICY worker_due ON org.work_order_recurrences USING (next_at IS NOT NULL);
        ALTER POLICY worker_reminders ON org.work_orders USING (remind_at IS NOT NULL AND reminded_at IS NULL);
        ALTER POLICY worker_escalations ON org.sla_periods USING (next_escalation_at IS NOT NULL);
        ALTER POLICY worker_postponed ON org.work_orders USING (status = 'Postponed');
        ALTER POLICY worker_lease_update ON platform.outbox USING (true) WITH CHECK (true);
        ALTER POLICY worker_lease ON platform.outbox USING (true);
        """;

    public const string PersonalData =
        """
        ALTER TABLE identity.personal_data_requests ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.personal_data_requests FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.personal_data_requests
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        -- The person still sees the result after leaving the organization.
        CREATE POLICY own_requests ON identity.personal_data_requests FOR SELECT TO proteofm_api
            USING (user_id = platform.current_user_id());
        -- Nobody can ask in the name of somebody else, or store a request that is already decided.
        CREATE POLICY own_new_request ON identity.personal_data_requests AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (user_id = platform.current_user_id() AND status = 'Open');
        GRANT SELECT, INSERT, UPDATE (details, status, decided_at, decided_by, reason, cleared_at, version)
            ON identity.personal_data_requests TO proteofm_api;
        GRANT SELECT (tenant_id, id, user_id, kind, status) ON identity.personal_data_requests TO proteofm_worker;

        GRANT UPDATE (personal_data_cleared_at) ON identity.memberships TO proteofm_api;
        -- The copies of a person whose personal data is cleared.
        GRANT UPDATE (email, display_name) ON identity.join_requests TO proteofm_api;
        -- Who closes the account withdraws the own requests in every organization. This shows where they are. A
        -- change still needs the organization to be the current one.
        CREATE POLICY own_requests ON identity.join_requests FOR SELECT TO proteofm_api
            USING (user_id = platform.current_user_id());

        -- A closed account gets no new access. The lock makes this wait for a person who is closing the account at the
        -- same moment. Runs as the owner, because an administrator cannot see the account of a new member.
        CREATE FUNCTION identity.require_open_account() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
            SET search_path = pg_catalog, pg_temp AS $$
        DECLARE
            caller text := current_setting('app.user_id', true);
            closed timestamptz;
        BEGIN
            PERFORM set_config('app.user_id', NEW.user_id::text, true);
            SELECT u.closed_at INTO closed FROM identity.users u WHERE u.id = NEW.user_id FOR KEY SHARE;
            PERFORM set_config('app.user_id', coalesce(caller, ''), true);
            IF closed IS NOT NULL THEN
                RAISE EXCEPTION 'The account is closed.'
                    USING ERRCODE = 'check_violation', CONSTRAINT = 'ck_users_account_open';
            END IF;
            RETURN NEW;
        END $$;
        REVOKE ALL ON FUNCTION identity.require_open_account() FROM PUBLIC;
        CREATE TRIGGER require_open_account_on_insert BEFORE INSERT ON identity.memberships FOR EACH ROW
            EXECUTE FUNCTION identity.require_open_account();
        CREATE TRIGGER require_open_account_on_update BEFORE UPDATE ON identity.memberships FOR EACH ROW
            WHEN (NEW.is_active AND NOT OLD.is_active) EXECUTE FUNCTION identity.require_open_account();
        CREATE TRIGGER require_open_account_on_insert BEFORE INSERT ON identity.join_requests FOR EACH ROW
            EXECUTE FUNCTION identity.require_open_account();

        -- Everything that shows a name reads it here. After the clearing it is a neutral one.
        CREATE OR REPLACE VIEW identity.member_profiles WITH (security_barrier) AS
            SELECT m.tenant_id, u.id AS user_id,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.display_name
                    ELSE '#' || right(m.id::text, 8) END::character varying(200) AS display_name,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.email END::character varying(200) AS email,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.normalized_user_name
                    END::character varying(200) AS normalized_user_name,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.locale END::character varying(10) AS locale,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.time_zone END::character varying(64) AS time_zone,
                u.closed_at IS NOT NULL AS is_closed, m.personal_data_cleared_at IS NOT NULL AS is_cleared,
                u.cleared_at IS NOT NULL AS is_account_cleared
            FROM identity.users u JOIN identity.memberships m ON m.user_id = u.id
            WHERE m.tenant_id = platform.current_tenant_id();

        -- Runs as the owner, because no role of the application may see the account or the other memberships of
        -- somebody else. For that reason it decides alone, tells the caller nothing, and only for a person whom the
        -- current organization has cleared. A closed account cannot be opened again, so nothing is lost by a call.
        CREATE FUNCTION identity.clear_closed_account(target uuid) RETURNS void LANGUAGE plpgsql SECURITY DEFINER
            SET search_path = pg_catalog, pg_temp AS $$
        DECLARE caller text := current_setting('app.user_id', true);
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM identity.memberships m WHERE m.tenant_id = platform.current_tenant_id()
                AND m.user_id = target AND m.personal_data_cleared_at IS NOT NULL) THEN
                RETURN;
            END IF;

            PERFORM set_config('app.user_id', target::text, true);
            -- Two organizations can clear at the same time. The second one waits here, and then sees the first one.
            PERFORM 1 FROM identity.users u WHERE u.id = target FOR UPDATE;
            UPDATE identity.users u SET display_name = '#' || right(u.id::text, 8), email = NULL,
                normalized_email = NULL, email_confirmed = false, phone_number = NULL, phone_number_confirmed = false,
                locale = NULL, time_zone = NULL, cleared_at = now(), version = u.version + 1
            WHERE u.id = target AND u.closed_at IS NOT NULL AND u.cleared_at IS NULL
                AND NOT EXISTS (SELECT 1 FROM identity.memberships m
                    WHERE m.user_id = target AND m.personal_data_cleared_at IS NULL);
            PERFORM set_config('app.user_id', coalesce(caller, ''), true);
        END $$;
        REVOKE ALL ON FUNCTION identity.clear_closed_account(uuid) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.clear_closed_account(uuid) TO proteofm_api;
        """;

    /// <summary>
    /// Takes back <see cref="PersonalData"/>, before its table and columns go. Cleared names do not come back: the
    /// organization would see the account again.
    /// </summary>
    public const string PersonalDataDown =
        """
        DROP FUNCTION identity.clear_closed_account(uuid);
        DROP TRIGGER require_open_account_on_insert ON identity.join_requests;
        DROP TRIGGER require_open_account_on_update ON identity.memberships;
        DROP TRIGGER require_open_account_on_insert ON identity.memberships;
        DROP FUNCTION identity.require_open_account();
        DROP POLICY own_requests ON identity.join_requests;
        -- The earlier version does not know this status. The owner sees the rows only without the forced policies.
        ALTER TABLE identity.join_requests NO FORCE ROW LEVEL SECURITY;
        UPDATE identity.join_requests SET status = 'Rejected' WHERE status = 'Withdrawn';
        ALTER TABLE identity.join_requests FORCE ROW LEVEL SECURITY;
        DROP VIEW identity.member_profiles;
        CREATE VIEW identity.member_profiles WITH (security_barrier) AS
            SELECT m.tenant_id, u.id AS user_id, u.display_name, u.email, u.normalized_user_name, u.locale, u.time_zone
            FROM identity.users u JOIN identity.memberships m ON m.user_id = u.id
            WHERE m.tenant_id = platform.current_tenant_id();
        GRANT SELECT ON identity.member_profiles TO proteofm_api, proteofm_worker;
        REVOKE UPDATE (email, display_name) ON identity.join_requests FROM proteofm_api;
        """;

    /// <summary>
    /// The version before opened an image without a look at its preview, so every open image is scanned once more. The
    /// owner sees the rows only while the rules do not bind it.
    /// </summary>
    public const string FilePreviews =
        """
        ALTER TABLE org.files NO FORCE ROW LEVEL SECURITY;
        UPDATE org.files
            SET scan_state = 'Waiting', scan_attempts = 0, scanned_at = NULL, action_due_at = now()
            WHERE scan_state = 'Clean' AND content_type <> 'application/pdf';
        ALTER TABLE org.files FORCE ROW LEVEL SECURITY;
        """;

    public const string PhoneNumbers =
        """
        -- The number is personal data. The API counts the tries, uses a code up and clears the number, the worker creates
        -- the code.
        ALTER TABLE identity.phone_codes ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.phone_codes FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.phone_codes
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (tries, used_at, code_hash, code_key, phone), DELETE ON identity.phone_codes
            TO proteofm_api;
        GRANT SELECT, UPDATE (code_hash, code_key) ON identity.phone_codes TO proteofm_worker;

        -- The code of a text message finds its invitation only. It does not open the account of an address.
        CREATE POLICY invitation_by_phone_code ON identity.invitations FOR SELECT TO proteofm_api
            USING (phone_code_hash = decode(nullif(current_setting('app.invitation_phone_code_hash', true), ''), 'hex'));
        GRANT UPDATE (phone_code_hash) ON identity.invitations TO proteofm_worker;
        GRANT UPDATE (phone) ON identity.join_requests TO proteofm_api;

        -- Only a confirmed number counts, because anybody can type the number of somebody else.
        CREATE OR REPLACE VIEW identity.member_profiles WITH (security_barrier) AS
            SELECT m.tenant_id, u.id AS user_id,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.display_name
                    ELSE '#' || right(m.id::text, 8) END::character varying(200) AS display_name,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.email END::character varying(200) AS email,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.normalized_user_name
                    END::character varying(200) AS normalized_user_name,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.locale END::character varying(10) AS locale,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.time_zone END::character varying(64) AS time_zone,
                u.closed_at IS NOT NULL AS is_closed, m.personal_data_cleared_at IS NOT NULL AS is_cleared,
                u.cleared_at IS NOT NULL AS is_account_cleared,
                CASE WHEN m.personal_data_cleared_at IS NULL AND u.phone_number_confirmed THEN u.phone_number
                    END::character varying(16) AS phone_number
            FROM identity.users u JOIN identity.memberships m ON m.user_id = u.id
            WHERE m.tenant_id = platform.current_tenant_id();
        """;

    public const string PhoneNumbersDown =
        """
        DROP VIEW identity.member_profiles;
        CREATE VIEW identity.member_profiles WITH (security_barrier) AS
            SELECT m.tenant_id, u.id AS user_id,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.display_name
                    ELSE '#' || right(m.id::text, 8) END::character varying(200) AS display_name,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.email END::character varying(200) AS email,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.normalized_user_name
                    END::character varying(200) AS normalized_user_name,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.locale END::character varying(10) AS locale,
                CASE WHEN m.personal_data_cleared_at IS NULL THEN u.time_zone END::character varying(64) AS time_zone,
                u.closed_at IS NOT NULL AS is_closed, m.personal_data_cleared_at IS NOT NULL AS is_cleared,
                u.cleared_at IS NOT NULL AS is_account_cleared
            FROM identity.users u JOIN identity.memberships m ON m.user_id = u.id
            WHERE m.tenant_id = platform.current_tenant_id();
        GRANT SELECT ON identity.member_profiles TO proteofm_api, proteofm_worker;
        DROP POLICY invitation_by_phone_code ON identity.invitations;
        -- The earlier version needs an address for each invitation. The owner sees the rows only without the forced policies.
        ALTER TABLE identity.invitations NO FORCE ROW LEVEL SECURITY;
        UPDATE identity.invitations
            SET email = id || '@phone.invalid', normalized_email = upper(id || '@phone.invalid'), code_hash = NULL,
                phone_code_hash = NULL, status = CASE status WHEN 'Pending' THEN 'Revoked' ELSE status END
            WHERE email IS NULL;
        ALTER TABLE identity.invitations FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>
    /// The counts and the content hashes of a file never change. The worker finds open batches of every organization by
    /// their age, marks them as expired and removes their rows. It cannot read the values of a row.
    /// </summary>
    public const string Imports =
        """
        ALTER TABLE org.import_batches ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.import_batches FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.import_batches
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_open_imports ON org.import_batches FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND status IN ('Ready', 'Blocked'));
        GRANT SELECT, INSERT, UPDATE (status, applied_at, version) ON org.import_batches TO proteofm_api;
        GRANT SELECT (id, tenant_id, status, created_at, version), UPDATE (status, version)
            ON org.import_batches TO proteofm_worker;

        ALTER TABLE org.import_rows ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.import_rows FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.import_rows
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (data, created_id) ON org.import_rows TO proteofm_api;
        GRANT SELECT (tenant_id, batch_id), DELETE ON org.import_rows TO proteofm_worker;
        """;

    public const string Onboarding =
        """
        -- Before the address is confirmed there is no person and no organization. The caller knows the address or the code.
        ALTER TABLE identity.registrations ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.registrations FORCE ROW LEVEL SECURITY;
        CREATE POLICY registration_by_address ON identity.registrations TO proteofm_api
            USING (normalized_email = nullif(current_setting('app.registration_address', true), ''))
            WITH CHECK (normalized_email = nullif(current_setting('app.registration_address', true), ''));
        CREATE POLICY registration_by_code ON identity.registrations FOR SELECT TO proteofm_api
            USING (code_hash = decode(nullif(current_setting('app.registration_code_hash', true), ''), 'hex'));
        CREATE POLICY worker_mail ON identity.registrations TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL) WITH CHECK (platform.current_tenant_id() IS NULL);
        GRANT SELECT, INSERT, DELETE ON identity.registrations TO proteofm_api;
        GRANT SELECT, UPDATE (code_hash, next_mail_at, mail_attempts), DELETE ON identity.registrations TO proteofm_worker;

        -- Only who holds the code from the message learns whether the address has an account.
        CREATE POLICY registered_user ON identity.users FOR SELECT TO proteofm_api
            USING (EXISTS (SELECT 1 FROM identity.registrations r
                WHERE r.normalized_email = users.normalized_user_name
                AND r.code_hash = decode(nullif(current_setting('app.registration_code_hash', true), ''), 'hex')));

        ALTER TABLE identity.onboarding_sessions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.onboarding_sessions FORCE ROW LEVEL SECURITY;
        CREATE POLICY own_onboarding ON identity.onboarding_sessions TO proteofm_api
            USING (user_id = platform.current_user_id()) WITH CHECK (user_id = platform.current_user_id());
        CREATE POLICY onboarding_by_key ON identity.onboarding_sessions FOR SELECT TO proteofm_api
            USING (key_hash = decode(nullif(current_setting('app.onboarding_key_hash', true), ''), 'hex'));
        GRANT SELECT, INSERT, DELETE ON identity.onboarding_sessions TO proteofm_api;

        ALTER TABLE identity.onboarding_attempts ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.onboarding_attempts FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.onboarding_attempts
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY own_attempts ON identity.onboarding_attempts FOR SELECT TO proteofm_api
            USING (user_id = platform.current_user_id());
        -- An organization that has members was opened before. Nobody becomes its administrator with an attempt.
        CREATE POLICY own_new_attempt ON identity.onboarding_attempts AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (user_id = platform.current_user_id() AND NOT EXISTS (
                SELECT 1 FROM identity.memberships m WHERE m.tenant_id = onboarding_attempts.tenant_id));
        GRANT SELECT, INSERT ON identity.onboarding_attempts TO proteofm_api;
        GRANT INSERT ON platform.tenants TO proteofm_api;

        -- The first administrator of an organization is the person who opened it.
        DROP POLICY own_new_membership ON identity.memberships;
        CREATE POLICY own_new_membership ON identity.memberships AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK ((user_id = platform.current_user_id()
                OR EXISTS (SELECT 1 FROM identity.join_requests r
                    WHERE r.tenant_id = memberships.tenant_id AND r.user_id = memberships.user_id
                    AND r.status = 'Pending'))
                AND (NOT is_emergency_admin OR EXISTS (SELECT 1 FROM identity.onboarding_attempts a
                    WHERE a.tenant_id = memberships.tenant_id AND a.user_id = memberships.user_id
                    AND a.user_id = platform.current_user_id())));

        -- A person whose address is confirmed finds the own invitations without the link.
        CREATE POLICY invitation_by_address ON identity.invitations FOR SELECT TO proteofm_api
            USING (status = 'Pending'
                AND normalized_email = nullif(current_setting('app.invited_address', true), ''));
        """;

    public const string OnboardingDown =
        """
        DROP POLICY invitation_by_address ON identity.invitations;
        DROP POLICY own_new_membership ON identity.memberships;
        CREATE POLICY own_new_membership ON identity.memberships AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (NOT is_emergency_admin AND (user_id = platform.current_user_id()
                OR EXISTS (SELECT 1 FROM identity.join_requests r
                    WHERE r.tenant_id = memberships.tenant_id AND r.user_id = memberships.user_id
                    AND r.status = 'Pending')));
        REVOKE INSERT ON platform.tenants FROM proteofm_api;
        DROP POLICY registered_user ON identity.users;
        """;

    /// <summary>
    /// A trial and the mark of its samples. The API deletes marked records only, and no right lets it change the mark,
    /// so real work can neither be removed as a sample nor become one.
    /// </summary>
    public const string Trial =
        """
        ALTER TABLE identity.trial_periods ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.trial_periods FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.trial_periods
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON identity.trial_periods TO proteofm_api;

        ALTER TABLE identity.sample_sets ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.sample_sets FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.sample_sets
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON identity.sample_sets TO proteofm_api;

        -- These two had the right to change every column. The others already name their columns.
        REVOKE UPDATE ON org.facilities, org.locations FROM proteofm_api;
        GRANT UPDATE (code, name, time_zone, is_active, version) ON org.facilities TO proteofm_api;
        GRANT UPDATE (parent_id, code, name, is_active, version) ON org.locations TO proteofm_api;

        CREATE POLICY only_samples_go ON org.work_orders AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (sample_set_id IS NOT NULL);
        CREATE POLICY only_samples_go ON org.assets AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (sample_set_id IS NOT NULL);
        CREATE POLICY only_samples_go ON org.locations AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (sample_set_id IS NOT NULL);
        CREATE POLICY only_samples_go ON org.asset_categories AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (sample_set_id IS NOT NULL);
        CREATE POLICY only_samples_go ON org.facilities AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (sample_set_id IS NOT NULL);
        CREATE POLICY only_samples_go ON org.sla_periods AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (EXISTS (SELECT 1 FROM org.work_orders w WHERE w.tenant_id = sla_periods.tenant_id
                AND w.id = sla_periods.work_order_id AND w.sample_set_id IS NOT NULL));
        CREATE POLICY only_samples_go ON org.escalations AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (EXISTS (SELECT 1 FROM org.work_orders w WHERE w.tenant_id = escalations.tenant_id
                AND w.id = escalations.work_order_id AND w.sample_set_id IS NOT NULL));
        CREATE POLICY only_samples_go ON org.time_entries AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (EXISTS (SELECT 1 FROM org.work_orders w WHERE w.tenant_id = time_entries.tenant_id
                AND w.id = time_entries.work_order_id AND w.sample_set_id IS NOT NULL));
        GRANT DELETE ON org.work_orders, org.assets, org.locations, org.asset_categories, org.facilities,
            org.sla_periods, org.escalations, org.time_entries TO proteofm_api;

        -- The worker sends nothing about a sample.
        GRANT SELECT (sample_set_id) ON org.assets TO proteofm_worker;
        -- After a trial that leaves only reading, the worker makes no new work.
        GRANT SELECT (tenant_id, ends_at, continued_at) ON identity.trial_periods TO proteofm_worker;
        """;

    public const string TrialDown =
        """
        REVOKE SELECT (sample_set_id) ON org.assets FROM proteofm_worker;
        REVOKE DELETE ON org.work_orders, org.assets, org.locations, org.asset_categories, org.facilities,
            org.sla_periods, org.escalations, org.time_entries FROM proteofm_api;
        DROP POLICY only_samples_go ON org.work_orders;
        DROP POLICY only_samples_go ON org.assets;
        DROP POLICY only_samples_go ON org.locations;
        DROP POLICY only_samples_go ON org.asset_categories;
        DROP POLICY only_samples_go ON org.facilities;
        DROP POLICY only_samples_go ON org.sla_periods;
        DROP POLICY only_samples_go ON org.escalations;
        DROP POLICY only_samples_go ON org.time_entries;
        REVOKE UPDATE (code, name, time_zone, is_active, version) ON org.facilities FROM proteofm_api;
        REVOKE UPDATE (parent_id, code, name, is_active, version) ON org.locations FROM proteofm_api;
        GRANT UPDATE ON org.facilities, org.locations TO proteofm_api;
        """;

    /// <summary>
    /// A published revision and the first target of a period stay as they are, and a move is only added. The worker
    /// makes the work of a plan. It also leaves out a team that belongs to another site.
    /// </summary>
    public const string MaintenancePlans =
        """
        ALTER TABLE org.maintenance_plans ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.maintenance_plans FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.maintenance_plans USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.maintenance_plans FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (last_on, next_at, suspended_at, suspended_by, suspension_reason, version)
            ON org.maintenance_plans TO proteofm_api;
        GRANT SELECT, UPDATE (last_on, next_at, suspended_at, suspended_by, suspension_reason)
            ON org.maintenance_plans TO proteofm_worker;

        ALTER TABLE org.maintenance_plan_revisions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.maintenance_plan_revisions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.maintenance_plan_revisions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_drafts_change ON org.maintenance_plan_revisions AS RESTRICTIVE FOR UPDATE
            USING (published_at IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (title, description, work_type_id, category_id, priority, estimate_minutes,
            assignee_id, team_id, department_id, unit, every, starts_on, ends_on, local_minute, time_zone, months,
            skipped_days, warning_days, reason, published_at, published_by)
            ON org.maintenance_plan_revisions TO proteofm_api;
        GRANT SELECT ON org.maintenance_plan_revisions TO proteofm_worker;

        ALTER TABLE org.maintenance_occurrences ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.maintenance_occurrences FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.maintenance_occurrences USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (revision_id, due_at, state, work_order_id)
            ON org.maintenance_occurrences TO proteofm_api;
        GRANT SELECT, INSERT, UPDATE (revision_id, state, work_order_id)
            ON org.maintenance_occurrences TO proteofm_worker;

        ALTER TABLE org.maintenance_moves ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.maintenance_moves FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.maintenance_moves USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.maintenance_moves TO proteofm_api;

        GRANT SELECT (facility_id) ON org.teams TO proteofm_worker;
        """;

    /// <summary>
    /// A published form and the answers to it are only added. A file that waits for its request can only become a file of
    /// that request. The worker checks who may see sensitive work, and reads a request with its answers for the mail. It holds
    /// a category while it makes work with it, which needs the right to change a column, but no change passes. To find the
    /// photos of requests that were not sent, it sees those of all organizations once they are a day old.
    /// </summary>
    public const string RequestCatalog =
        """
        GRANT UPDATE (parent_id, position, description, icon, is_sensitive) ON org.request_categories TO proteofm_api;
        GRANT SELECT (is_sensitive, version), UPDATE (version) ON org.request_categories TO proteofm_worker;
        CREATE POLICY worker_only_locks ON org.request_categories AS RESTRICTIVE FOR UPDATE TO proteofm_worker
            USING (true) WITH CHECK (false);

        ALTER TABLE org.request_category_teams ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.request_category_teams FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.request_category_teams USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON org.request_category_teams TO proteofm_api;
        GRANT SELECT ON org.request_category_teams TO proteofm_worker;

        ALTER TABLE org.request_definitions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.request_definitions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.request_definitions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (category_id, title, description, icon, position, facility_ids, department_ids, draft,
            is_active, version) ON org.request_definitions TO proteofm_api;

        ALTER TABLE org.request_definition_versions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.request_definition_versions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.request_definition_versions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.request_definition_versions TO proteofm_api;
        GRANT SELECT ON org.request_definition_versions TO proteofm_worker;

        ALTER TABLE org.request_answer_sets ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.request_answer_sets FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.request_answer_sets USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.request_answer_sets TO proteofm_api;
        GRANT SELECT ON org.request_answer_sets TO proteofm_worker;

        CREATE POLICY only_answer_files_change ON org.files AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (purpose = 'Answer') WITH CHECK (purpose = 'Request');
        GRANT UPDATE (purpose, work_order_id) ON org.files TO proteofm_api;
        CREATE POLICY worker_unused_answers ON org.files FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND purpose = 'Answer' AND created_at < now() - interval '1 day');
        """;

    /// <summary>The older version knows no files that wait for a request.</summary>
    public const string RequestCatalogDown =
        """
        REVOKE SELECT (version), UPDATE (version) ON org.request_categories FROM proteofm_worker;
        DROP POLICY worker_only_locks ON org.request_categories;
        DROP POLICY worker_unused_answers ON org.files;
        REVOKE UPDATE (purpose, work_order_id) ON org.files FROM proteofm_api;
        DROP POLICY only_answer_files_change ON org.files;
        ALTER TABLE org.files NO FORCE ROW LEVEL SECURITY;
        DELETE FROM org.files WHERE purpose = 'Answer';
        ALTER TABLE org.files FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>
    /// The history of a meter is only added. The worker asks for readings, so it reads the meters and writes nothing but
    /// when it asked. The rules and their crossings belong to the API alone.
    /// </summary>
    public const string Meters =
        """
        ALTER TABLE org.meters ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.meters FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.meters USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.meters FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND ask_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (name, interval_days, reading_title, reading_work_type_id, reading_team_id,
            next_reading_at, ask_at, epoch, is_active, version, changed_by) ON org.meters TO proteofm_api;
        GRANT SELECT, UPDATE (ask_at) ON org.meters TO proteofm_worker;

        ALTER TABLE org.meter_readings ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.meter_readings FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.meter_readings USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.meter_readings TO proteofm_api;

        ALTER TABLE org.meter_rules ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.meter_rules FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.meter_rules USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (threshold, start_value, start_epoch, start_set_at, title, description, work_type_id,
            category_id, priority, team_id, is_active, version, changed_by) ON org.meter_rules TO proteofm_api;

        ALTER TABLE org.meter_crossings ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.meter_crossings FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.meter_crossings USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (ended_at) ON org.meter_crossings TO proteofm_api;

        ALTER TABLE org.meter_reading_tasks ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.meter_reading_tasks FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.meter_reading_tasks USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, UPDATE (answered_at) ON org.meter_reading_tasks TO proteofm_api;
        GRANT SELECT, INSERT, UPDATE (answered_at) ON org.meter_reading_tasks TO proteofm_worker;
        """;

    /// <summary>
    /// An inspection begins open and changes only while it is, and so do its answers and its evidence. An answer is only added. The worker
    /// takes the name of a refused file out of the evidence.
    /// </summary>
    public const string Inspections =
        """
        ALTER TABLE org.inspections ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.inspections FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.inspections USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY new_ones_are_open ON org.inspections AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (status = 'Open');
        CREATE POLICY only_open_ones_change ON org.inspections AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (status = 'Open') WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (status, started_at, handed_in_at, handed_in_by, score, is_nonconforming, location_id,
            asset_id, cancelled_at, cancel_reason, answers_version, version) ON org.inspections TO proteofm_api;

        ALTER TABLE org.inspection_answers ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.inspection_answers FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.inspection_answers USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_while_open ON org.inspection_answers AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (EXISTS (SELECT 1 FROM org.inspections i
                WHERE i.tenant_id = inspection_answers.tenant_id AND i.id = inspection_answers.inspection_id AND i.status = 'Open'));
        GRANT SELECT, INSERT ON org.inspection_answers TO proteofm_api;

        ALTER TABLE org.inspection_evidence ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.inspection_evidence FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.inspection_evidence USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_while_open ON org.inspection_evidence AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (EXISTS (SELECT 1 FROM org.inspections i
                WHERE i.tenant_id = inspection_evidence.tenant_id AND i.id = inspection_evidence.inspection_id AND i.status = 'Open'));
        CREATE POLICY only_open_ones_change ON org.inspection_evidence AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (EXISTS (SELECT 1 FROM org.inspections i
                WHERE i.tenant_id = inspection_evidence.tenant_id AND i.id = inspection_evidence.inspection_id AND i.status = 'Open'))
            WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (note, marks, signer_role, declaration, signed_answers_version, signed_at, removed_at,
            removed_by, version) ON org.inspection_evidence TO proteofm_api;
        GRANT SELECT (tenant_id, id, file_id), UPDATE (file_id) ON org.inspection_evidence TO proteofm_worker;

        -- An asset can move later, so only writing the relation is checked. An inspection of work takes the asset of the
        -- work, which has its own check and may have moved since.
        CREATE FUNCTION org.check_inspection_asset() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.assets a WHERE a.tenant_id = NEW.tenant_id AND a.id = NEW.asset_id
                AND a.facility_id <> NEW.facility_id) THEN
                RAISE EXCEPTION 'The asset stands in another facility.'
                    USING ERRCODE = 'foreign_key_violation', CONSTRAINT = 'tr_' || TG_TABLE_NAME || '_asset_facility';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER check_asset_on_insert BEFORE INSERT ON org.inspections FOR EACH ROW
            WHEN (NEW.asset_id IS NOT NULL AND NEW.work_order_id IS NULL)
            EXECUTE FUNCTION org.check_inspection_asset();
        CREATE TRIGGER check_asset_on_update BEFORE UPDATE ON org.inspections FOR EACH ROW
            WHEN (NEW.asset_id IS NOT NULL AND NEW.work_order_id IS NULL AND (NEW.asset_id, NEW.facility_id)
                IS DISTINCT FROM (OLD.asset_id, OLD.facility_id))
            EXECUTE FUNCTION org.check_inspection_asset();
        """;

    /// <summary>
    /// The version before knows neither inspections nor their files, and cannot read a procedure with marks for them. So the way
    /// back stops while there is one, before it takes anything away. The tables go with their own rules. The owner sees the
    /// rows only while the rules do not bind it.
    /// </summary>
    public const string InspectionsDown =
        """
        ALTER TABLE org.files NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.inspections NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.procedures NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.procedure_versions NO FORCE ROW LEVEL SECURITY;
        DO $$
        DECLARE
            marked CONSTANT jsonpath := '$.sections[*].fields[*] ? (exists(@.weight) || exists(@.isCritical)
                || exists(@.needsPhotoOnFailure) || exists(@.mayBeNotApplicable))';
        BEGIN
            IF EXISTS (SELECT 1 FROM org.inspections) OR EXISTS (SELECT 1 FROM org.files WHERE purpose = 'Inspection') THEN
                RAISE EXCEPTION 'There are inspections or their files. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.procedures WHERE draft @? marked)
                OR EXISTS (SELECT 1 FROM org.procedure_versions WHERE definition @? marked) THEN
                RAISE EXCEPTION 'There are procedures with marks for inspections. The version before cannot read them.';
            END IF;
        END $$;
        ALTER TABLE org.files FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.procedures FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.procedure_versions FORCE ROW LEVEL SECURITY;
        DROP TRIGGER check_asset_on_insert ON org.inspections;
        DROP TRIGGER check_asset_on_update ON org.inspections;
        DROP FUNCTION org.check_inspection_asset();
        """;

    /// <summary>
    /// The worker finds the programs that are due before it knows their organization, and works on each one inside it. A round
    /// that is finished and a checkpoint that is settled stay as they are.
    /// </summary>
    public const string InspectionRounds =
        """
        ALTER TABLE org.inspection_programs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.inspection_programs FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.inspection_programs USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.inspection_programs FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (name, team_id, unit, every, starts_on, ends_on, local_minute, time_zone, months,
            skipped_days, window_minutes, is_active, last_on, next_at, version) ON org.inspection_programs TO proteofm_api;
        GRANT SELECT, UPDATE (is_active, last_on, next_at, version) ON org.inspection_programs TO proteofm_worker;

        ALTER TABLE org.inspection_program_checkpoints ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.inspection_program_checkpoints FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.inspection_program_checkpoints USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON org.inspection_program_checkpoints TO proteofm_api;
        GRANT SELECT ON org.inspection_program_checkpoints TO proteofm_worker;

        ALTER TABLE org.inspection_rounds ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.inspection_rounds FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.inspection_rounds USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY new_ones_are_open ON org.inspection_rounds AS RESTRICTIVE FOR INSERT TO proteofm_api, proteofm_worker
            WITH CHECK (finished_at IS NULL);
        CREATE POLICY only_open_ones_change ON org.inspection_rounds AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (finished_at IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (started_at, finished_at, score, is_nonconforming) ON org.inspection_rounds
            TO proteofm_api;
        GRANT SELECT, INSERT ON org.inspection_rounds TO proteofm_worker;

        ALTER TABLE org.inspection_round_checkpoints ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.inspection_round_checkpoints FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.inspection_round_checkpoints USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY new_ones_are_open ON org.inspection_round_checkpoints AS RESTRICTIVE FOR INSERT
            TO proteofm_api, proteofm_worker WITH CHECK (outcome IS NULL);
        CREATE POLICY only_open_ones_change ON org.inspection_round_checkpoints AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (outcome IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (outcome, outcome_reason, outcome_by, outcome_at) ON org.inspection_round_checkpoints
            TO proteofm_api;
        GRANT SELECT, INSERT ON org.inspection_round_checkpoints TO proteofm_worker;

        GRANT UPDATE (heading) ON org.inspections TO proteofm_api;

        CREATE TRIGGER check_asset_on_insert BEFORE INSERT ON org.inspection_program_checkpoints FOR EACH ROW
            WHEN (NEW.asset_id IS NOT NULL) EXECUTE FUNCTION org.check_inspection_asset();

        -- A round copies its program. An asset that has moved since must not stop the rounds, so the copy is checked
        -- against the program and not against the asset.
        CREATE FUNCTION org.check_round_checkpoint_asset() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM org.inspection_rounds r JOIN org.inspection_program_checkpoints p
                ON p.tenant_id = r.tenant_id AND p.program_id = r.program_id
                WHERE r.tenant_id = NEW.tenant_id AND r.id = NEW.round_id AND p.asset_id = NEW.asset_id) THEN
                RAISE EXCEPTION 'The program of the round does not name the asset.'
                    USING ERRCODE = 'foreign_key_violation', CONSTRAINT = 'tr_inspection_round_checkpoints_asset_program';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER check_asset_on_insert BEFORE INSERT ON org.inspection_round_checkpoints FOR EACH ROW
            WHEN (NEW.asset_id IS NOT NULL) EXECUTE FUNCTION org.check_round_checkpoint_asset();
        """;

    /// <summary>
    /// The version before does not know rounds, so the way back stops while there is a program or a round, before it takes
    /// anything away.
    /// </summary>
    public const string InspectionRoundsDown =
        """
        ALTER TABLE org.inspection_programs NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.inspection_rounds NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.inspection_programs) OR EXISTS (SELECT 1 FROM org.inspection_rounds) THEN
                RAISE EXCEPTION 'There are rounds of inspections or their programs. The version before cannot keep them.';
            END IF;
        END $$;
        DROP TRIGGER check_asset_on_insert ON org.inspection_program_checkpoints;
        DROP TRIGGER check_asset_on_insert ON org.inspection_round_checkpoints;
        DROP FUNCTION org.check_round_checkpoint_asset();
        """;

    /// <summary>
    /// Published rules and what they said about a request are only added. A decided step never changes. The worker finds
    /// the steps whose time ends, and notes only that it has told somebody.
    /// </summary>
    public const string RequestRouting =
        """
        ALTER TABLE org.request_routings ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.request_routings FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.request_routings USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (draft, updated_at, version) ON org.request_routings TO proteofm_api;

        ALTER TABLE org.request_routing_rule_versions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.request_routing_rule_versions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.request_routing_rule_versions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.request_routing_rule_versions TO proteofm_api;

        ALTER TABLE org.request_routes ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.request_routes FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.request_routes USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.request_routes TO proteofm_api;

        ALTER TABLE org.request_approval_steps ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.request_approval_steps FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.request_approval_steps USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_open_steps_change ON org.request_approval_steps AS RESTRICTIVE FOR UPDATE
            USING (decided_at IS NULL) WITH CHECK (true);
        CREATE POLICY worker_late_steps ON org.request_approval_steps FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND due_at IS NOT NULL AND decided_at IS NULL
                AND escalated_at IS NULL);
        GRANT SELECT, INSERT, UPDATE (approver_id, opened_at, due_at, escalated_at, decided_at, decision, reason)
            ON org.request_approval_steps TO proteofm_api;
        GRANT SELECT, UPDATE (escalated_at) ON org.request_approval_steps TO proteofm_worker;
        """;

    /// <summary>The older version does not know this kind. The tables go with their own rules.</summary>
    public const string RequestRoutingDown =
        """
        ALTER TABLE org.notifications NO FORCE ROW LEVEL SECURITY;
        DELETE FROM org.notifications WHERE kind = 'ApprovalRequested';
        ALTER TABLE org.notifications FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>
    /// A person without an account reads one link with its code and one request with its key, before the organization is
    /// known. A link can only be closed, and what a guest sent never changes.
    /// </summary>
    public const string GuestRequests =
        """
        ALTER TABLE org.guest_links ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.guest_links FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.guest_links USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY guest_link_by_code ON org.guest_links FOR SELECT TO proteofm_api
            USING (code_hash = decode(nullif(current_setting('app.guest_code_hash', true), ''), 'hex'));
        GRANT SELECT, INSERT, UPDATE (revoked_at, version) ON org.guest_links TO proteofm_api;
        ALTER TABLE org.guest_requests ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.guest_requests FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.guest_requests USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY guest_request_by_key ON org.guest_requests FOR SELECT TO proteofm_api
            USING (key_hash = decode(nullif(current_setting('app.guest_key_hash', true), ''), 'hex'));
        GRANT SELECT, INSERT ON org.guest_requests TO proteofm_api;
        """;

    /// <summary>
    /// Published rules, proofs, exceptions and follow-ups are only added. The worker takes the name of a refused file out of a
    /// proof and empties a measured place when its days are over.
    /// </summary>
    public const string FieldRules =
        """
        GRANT UPDATE (field_rule_version_id) ON org.work_orders TO proteofm_api;

        ALTER TABLE org.field_rule_sets ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.field_rule_sets FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.field_rule_sets USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (draft, version) ON org.field_rule_sets TO proteofm_api;

        ALTER TABLE org.field_rule_versions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.field_rule_versions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.field_rule_versions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.field_rule_versions TO proteofm_api;
        GRANT SELECT (tenant_id, id, work_type_id, number) ON org.field_rule_versions TO proteofm_worker;

        ALTER TABLE org.field_proofs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.field_proofs FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.field_proofs USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.field_proofs TO proteofm_api;
        GRANT SELECT (tenant_id, id, file_id), UPDATE (file_id) ON org.field_proofs TO proteofm_worker;

        ALTER TABLE org.place_centers ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.place_centers FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.place_centers USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (latitude, longitude, version) ON org.place_centers TO proteofm_api;

        ALTER TABLE org.place_checks ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.place_checks FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.place_checks USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_measured ON org.place_checks FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND measured_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (measured_at, accuracy_meters, distance_meters, reviewed_by, reviewed_at, is_accepted,
            review_reason) ON org.place_checks TO proteofm_api;
        GRANT SELECT (tenant_id, id, keep_until, measured_at), UPDATE (measured_at, accuracy_meters, distance_meters)
            ON org.place_checks TO proteofm_worker;

        ALTER TABLE org.field_rule_releases ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.field_rule_releases FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.field_rule_releases USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.field_rule_releases TO proteofm_api;

        ALTER TABLE org.threshold_follow_ups ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.threshold_follow_ups FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.threshold_follow_ups USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.threshold_follow_ups TO proteofm_api;
        """;

    /// <summary>
    /// The version before does not check the conditions, and the proofs and exceptions would go. So the way back stops while
    /// there are published rules, before it takes anything away. The tables go with their own rules. The owner sees the rows
    /// only while the rules do not bind it.
    /// </summary>
    public const string FieldRulesDown =
        """
        ALTER TABLE org.field_rule_versions NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.field_rule_versions) THEN
                RAISE EXCEPTION 'There are published field rules. The version before does not check them.';
            END IF;
        END $$;
        ALTER TABLE org.field_rule_versions FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>
    /// A finding begins open. Corrections, verifications, the ties between work and the records of approvals are only added.
    /// The worker reads the due findings of every organization, and counts what it has told inside the organization of the
    /// finding. It also makes the files of the records.
    /// </summary>
    public const string Findings =
        """
        ALTER TABLE org.findings ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.findings FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.findings USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY new_ones_are_open ON org.findings AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (state = 'Open');
        CREATE POLICY worker_due ON org.findings FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_notice_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (severity, state, corrective_work_order_id, responsible_id, due_at, due_set_at,
            escalation_levels, notices_sent, next_notice_at, corrected_at, closed_at, version) ON org.findings TO proteofm_api;
        GRANT SELECT, UPDATE (notices_sent, next_notice_at) ON org.findings TO proteofm_worker;

        -- A finding of work or of an inspection takes the asset from there. It may have moved since.
        CREATE TRIGGER check_asset_on_insert BEFORE INSERT ON org.findings FOR EACH ROW
            WHEN (NEW.asset_id IS NOT NULL AND NEW.work_order_id IS NULL AND NEW.inspection_id IS NULL)
            EXECUTE FUNCTION org.check_inspection_asset();

        ALTER TABLE org.finding_corrections ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.finding_corrections FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.finding_corrections USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.finding_corrections TO proteofm_api;

        ALTER TABLE org.finding_verifications ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.finding_verifications FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.finding_verifications USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.finding_verifications TO proteofm_api;

        ALTER TABLE org.finding_rules ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.finding_rules FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.finding_rules USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (automatic_work, changed_by, changed_at, version) ON org.finding_rules TO proteofm_api;

        ALTER TABLE org.work_order_dependencies ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_order_dependencies FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_order_dependencies USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.work_order_dependencies TO proteofm_api;

        ALTER TABLE org.compliance_documents ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.compliance_documents FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.compliance_documents USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY new_ones_have_no_file ON org.compliance_documents AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (stored_at IS NULL);
        GRANT SELECT, INSERT, UPDATE (requested_at) ON org.compliance_documents TO proteofm_api;
        GRANT SELECT, UPDATE (size, stored_at) ON org.compliance_documents TO proteofm_worker;
        """;

    /// <summary>
    /// The version before knows neither findings, nor ties between work, nor records of approvals. So the way back stops while there is one, before it
    /// takes anything away. A notification about a finding cannot be there without the finding.
    /// </summary>
    public const string FindingsDown =
        """
        ALTER TABLE org.findings NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.finding_rules NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.work_order_dependencies NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.compliance_documents NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.findings) OR EXISTS (SELECT 1 FROM org.finding_rules) THEN
                RAISE EXCEPTION 'There are findings or a rule for them. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.work_order_dependencies) THEN
                RAISE EXCEPTION 'There is work that belongs to other work. The version before cannot keep the tie.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.compliance_documents) THEN
                RAISE EXCEPTION 'There are records of approvals. The version before cannot keep them.';
            END IF;
        END $$;
        """;

    /// <summary>
    /// Downtimes of assets. A record is ended and corrected but never deleted, and a correction is only added. The worker
    /// writes none of them: it only reads when an asset failed, to watch the risks (see <see cref="Reliability"/>).
    /// </summary>
    public const string Downtimes =
        """
        ALTER TABLE org.failure_modes ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.failure_modes FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.failure_modes USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (name, is_active, version) ON org.failure_modes TO proteofm_api;

        ALTER TABLE org.downtimes ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.downtimes FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.downtimes USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (is_planned, started_at, ended_at, failure_mode_id, reason, effect, root_cause,
            work_order_id, ended_by, version) ON org.downtimes TO proteofm_api;

        ALTER TABLE org.downtime_corrections ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.downtime_corrections FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.downtime_corrections USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.downtime_corrections TO proteofm_api;

        GRANT UPDATE (operating_status_since, operating_status_source, operating_status_reason) ON org.assets
            TO proteofm_api;
        """;

    /// <summary>
    /// Two bookings of one person that count never overlap. The rule needs an operator class for identifiers, which comes
    /// with PostgreSQL in the trusted extension btree_gist. A handover is only added. The worker gives out the open work of
    /// the sites in the automatic mode. It sees these sites of all organizations, and all other rows only inside one.
    /// </summary>
    public const string Workforce =
        """
        CREATE EXTENSION IF NOT EXISTS btree_gist WITH SCHEMA platform;
        ALTER TABLE org.bookings ADD CONSTRAINT ex_bookings_one_place_at_a_time
            EXCLUDE USING gist (tenant_id WITH =, membership_id WITH =, tstzrange(starts_at, ends_at) WITH &&)
            WHERE (released_at IS NULL);

        ALTER TABLE org.shifts ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.shifts FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.shifts USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.shift_members ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.shift_members FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.shift_members USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.absences ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.absences FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.absences USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.skills ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.skills FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.skills USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.workforce_profiles ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.workforce_profiles FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.workforce_profiles USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.bookings ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.bookings FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.bookings USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.shift_handovers ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.shift_handovers FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.shift_handovers USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.assignment_policies ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.assignment_policies FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.assignment_policies USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.assignment_checks ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.assignment_checks FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.assignment_checks USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        CREATE POLICY worker_due ON org.assignment_policies FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND mode = 'Automatic');

        GRANT SELECT, INSERT, UPDATE (name, start_minute, end_minute, weekdays, is_active, version)
            ON org.shifts TO proteofm_api;
        GRANT SELECT, INSERT, DELETE ON org.shift_members, org.absences TO proteofm_api;
        GRANT SELECT, INSERT, UPDATE (name, work_type_ids, is_active, version) ON org.skills TO proteofm_api;
        GRANT SELECT, INSERT, DELETE, UPDATE (skill_ids, work_type_ids, version)
            ON org.workforce_profiles TO proteofm_api;
        GRANT SELECT, INSERT, UPDATE (membership_id, starts_at, ends_at, shift_id, shift_on, is_automatic, released_at,
            version) ON org.bookings TO proteofm_api;
        GRANT SELECT, INSERT ON org.shift_handovers TO proteofm_api;
        GRANT SELECT, INSERT, UPDATE (mode, next_run_at, version) ON org.assignment_policies TO proteofm_api;
        GRANT SELECT, INSERT, DELETE, UPDATE (code, checked_at)
            ON org.assignment_checks TO proteofm_api, proteofm_worker;

        GRANT SELECT ON org.shifts, org.shift_members, org.absences, org.skills, org.workforce_profiles
            TO proteofm_worker;
        GRANT SELECT, INSERT ON org.bookings TO proteofm_worker;
        GRANT SELECT, UPDATE (next_run_at) ON org.assignment_policies TO proteofm_worker;
        """;

    public const string WorkforceDown = "DROP EXTENSION btree_gist;";

    /// <summary>
    /// Who was at a place and what the supervisor said is only added. A follow-up that ended stays as it is. The worker finds the
    /// late rounds of every organization, and looks inside the organization at which places are still open.
    /// </summary>
    public const string Cleaning =
        """
        ALTER TABLE org.cleaning_programs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.cleaning_programs FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.cleaning_programs USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (zone_id, shift, products, equipment) ON org.cleaning_programs TO proteofm_api;
        GRANT SELECT ON org.cleaning_programs TO proteofm_worker;

        ALTER TABLE org.cleaning_rounds ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.cleaning_rounds FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.cleaning_rounds USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.cleaning_rounds FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND notice_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (notice_at) ON org.cleaning_rounds TO proteofm_api, proteofm_worker;

        ALTER TABLE org.cleaning_confirmations ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.cleaning_confirmations FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.cleaning_confirmations USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.cleaning_confirmations TO proteofm_api;

        ALTER TABLE org.cleaning_checks ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.cleaning_checks FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.cleaning_checks USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.cleaning_checks TO proteofm_api;

        ALTER TABLE org.cleaning_follow_ups ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.cleaning_follow_ups FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.cleaning_follow_ups USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY new_ones_are_open ON org.cleaning_follow_ups AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (closed_at IS NULL);
        CREATE POLICY only_open_ones_change ON org.cleaning_follow_ups AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (closed_at IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (reports, reported_at, closed_at) ON org.cleaning_follow_ups TO proteofm_api;

        -- The two foreign keys do not name the facility. Nobody may change the relations later, so a new row is all to check.
        CREATE FUNCTION org.check_cleaning_follow_up() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.cleaning_programs p WHERE p.tenant_id = NEW.tenant_id
                AND p.program_id = NEW.program_id AND p.facility_id <> NEW.facility_id) THEN
                RAISE EXCEPTION 'The program belongs to another facility.'
                    USING ERRCODE = 'foreign_key_violation', CONSTRAINT = 'tr_cleaning_follow_ups_program_facility';
            END IF;
            IF EXISTS (SELECT 1 FROM org.work_orders w WHERE w.tenant_id = NEW.tenant_id
                AND w.id = NEW.work_order_id AND w.facility_id <> NEW.facility_id) THEN
                RAISE EXCEPTION 'The work belongs to another facility.'
                    USING ERRCODE = 'foreign_key_violation', CONSTRAINT = 'tr_cleaning_follow_ups_work_order_facility';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER check_facility_on_insert BEFORE INSERT ON org.cleaning_follow_ups FOR EACH ROW
            EXECUTE FUNCTION org.check_cleaning_follow_up();

        GRANT UPDATE (origin_work_order_id) ON org.findings TO proteofm_api;
        GRANT SELECT (tenant_id, round_checkpoint_id, status) ON org.inspections TO proteofm_worker;
        """;

    /// <summary>
    /// The version before would show the programs of cleaning as programs of inspections, without the label and the check. So the
    /// way back stops while there is one. Everything else about cleaning hangs on a program.
    /// </summary>
    public const string CleaningDown =
        """
        ALTER TABLE org.cleaning_programs NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.cleaning_programs) THEN
                RAISE EXCEPTION 'There are programs of cleaning. The version before cannot keep them.';
            END IF;
        END $$;
        DROP TRIGGER check_facility_on_insert ON org.cleaning_follow_ups;
        DROP FUNCTION org.check_cleaning_follow_up();
        REVOKE UPDATE (origin_work_order_id) ON org.findings FROM proteofm_api;
        REVOKE SELECT (tenant_id, round_checkpoint_id, status) ON org.inspections FROM proteofm_worker;
        """;

    /// <summary>
    /// A new row about an exceeded limit always names its finding. Rows from before have none, and nobody can add one.
    /// </summary>
    public const string ThresholdFindings =
        """
        CREATE POLICY new_ones_have_a_finding ON org.threshold_follow_ups AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (finding_id IS NOT NULL);
        """;

    /// <summary>
    /// The version before cannot say which finding came from which measurement. So the way back stops while a row names one,
    /// before it takes anything away. The owner sees the rows only while the rules do not bind it.
    /// </summary>
    public const string ThresholdFindingsDown =
        """
        ALTER TABLE org.threshold_follow_ups NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.threshold_follow_ups WHERE finding_id IS NOT NULL) THEN
                RAISE EXCEPTION 'There are findings from measurements. The version before cannot keep the tie.';
            END IF;
        END $$;
        ALTER TABLE org.threshold_follow_ups FORCE ROW LEVEL SECURITY;
        DROP POLICY new_ones_have_a_finding ON org.threshold_follow_ups;
        """;

    /// <summary>
    /// Calls and visits. A stored call changes only when a person is cleared, and a position is deleted with that person.
    /// The worker has no right here, because no job reads who called or where somebody was.
    /// </summary>
    public const string FieldService =
        """
        ALTER TABLE org.service_calls ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.service_calls FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.service_calls USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.visits ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.visits FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.visits USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.visit_positions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.visit_positions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.visit_positions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        GRANT SELECT, INSERT, UPDATE (caller_name, caller_phone) ON org.service_calls TO proteofm_api;
        GRANT SELECT, INSERT, UPDATE (
            booking_id, arrived_at, finished_at, note, closed_at, closed_by, closing, close_reason, version)
            ON org.visits TO proteofm_api;
        GRANT SELECT, INSERT, DELETE ON org.visit_positions TO proteofm_api;
        -- Only the clearing of personal data changes a handover.
        GRANT UPDATE (reason, note) ON org.shift_handovers TO proteofm_api;
        """;

    /// <summary>
    /// The worker finds the control plans and certificates that are due for a reminder before it knows their organization, and
    /// works on each one inside it. What a control found is only added.
    /// </summary>
    public const string Controls =
        """
        ALTER TABLE org.control_plans ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.control_plans FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.control_plans USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.control_plans FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_notice_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (title, type, inspector_id, outside_body, standard, unit, every, next_due_on,
            reminder_days, is_active, next_notice_at, version) ON org.control_plans TO proteofm_api;
        GRANT SELECT, UPDATE (next_notice_at) ON org.control_plans TO proteofm_worker;

        ALTER TABLE org.control_records ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.control_records FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.control_records USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.control_records TO proteofm_api;

        ALTER TABLE org.certificates ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.certificates FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.certificates USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.certificates FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_notice_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (next_notice_at, version) ON org.certificates TO proteofm_api;
        GRANT SELECT, UPDATE (next_notice_at) ON org.certificates TO proteofm_worker;

        ALTER TABLE org.certificate_versions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.certificate_versions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.certificate_versions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_without_a_file ON org.certificate_versions AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (file_id IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (file_id) ON org.certificate_versions TO proteofm_api;
        GRANT SELECT (tenant_id, id, certificate_id, valid_until, file_id), UPDATE (file_id)
            ON org.certificate_versions TO proteofm_worker;

        ALTER TABLE org.calibrations ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.calibrations FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.calibrations USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.calibrations TO proteofm_api;

        ALTER TABLE org.last_controls ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.last_controls FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.last_controls USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_open_ones_change ON org.last_controls AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (cancelled_at IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (cancelled_at, cancel_reason, version) ON org.last_controls TO proteofm_api;
        GRANT SELECT, INSERT ON org.last_controls TO proteofm_worker;
        """;

    /// <summary>
    /// The version before knows no controls, certificates and calibrations, and would lose from a procedure that it asks for a
    /// last control. So the way back stops while there is one, before it takes anything away. A notification about a control cannot be there without its plan, and a file of a certificate not
    /// without the certificate.
    /// </summary>
    public const string ControlsDown =
        """
        ALTER TABLE org.control_plans NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.certificates NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.calibrations NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.last_controls NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.procedures NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.procedure_versions NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.control_plans) THEN
                RAISE EXCEPTION 'There are control plans. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.certificates) THEN
                RAISE EXCEPTION 'There are certificates. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.calibrations) THEN
                RAISE EXCEPTION 'There are calibrations. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.last_controls) THEN
                RAISE EXCEPTION 'There are last controls. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.procedures WHERE draft @? '$.lastControlProcedureId')
                OR EXISTS (SELECT 1 FROM org.procedure_versions WHERE definition @? '$.lastControlProcedureId') THEN
                RAISE EXCEPTION 'There are procedures that ask for a last control. The version before cannot keep that.';
            END IF;
        END $$;
        ALTER TABLE org.procedures FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.procedure_versions FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>
    /// The limits, the alarms and the decisions about readings are history: rows are added, and an alarm only gets its end. The worker
    /// asks for a reading like for every other meter, so it needs none of these tables.
    /// </summary>
    public const string Measurements =
        """
        ALTER TABLE org.measurement_definitions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.measurement_definitions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.measurement_definitions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (decimals, device_id, reviews_invalid_device) ON org.measurement_definitions TO proteofm_api;

        ALTER TABLE org.measurement_limits ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.measurement_limits FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.measurement_limits USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.measurement_limits TO proteofm_api;

        ALTER TABLE org.measurement_alarms ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.measurement_alarms FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.measurement_alarms USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (ending_reading_id, ended_at) ON org.measurement_alarms TO proteofm_api;

        ALTER TABLE org.measurement_reviews ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.measurement_reviews FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.measurement_reviews USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.measurement_reviews TO proteofm_api;
        """;

    /// <summary>
    /// The version before knows only meters of an asset, and takes every reading as a good one of its meter. So the way back stops while
    /// there is a measurement or a reading that another system sent, before it takes anything away.
    /// </summary>
    public const string MeasurementsDown =
        """
        ALTER TABLE org.measurement_definitions NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.meter_readings NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.measurement_definitions) THEN
                RAISE EXCEPTION 'There are measurements. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.meter_readings WHERE origin IS NOT NULL) THEN
                RAISE EXCEPTION 'There are readings of another system. The version before cannot keep their names.';
            END IF;
        END $$;
        ALTER TABLE org.meter_readings FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>
    /// A recipient without an account finds a link by the hash of its code, before the organization is known. A link can only be
    /// withdrawn. What was opened, held, isolated and decided is only added, so a decision about a batch stays as it was.
    /// </summary>
    public const string Results =
        """
        ALTER TABLE org.result_links ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.result_links FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.result_links USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY result_link_by_code ON org.result_links FOR SELECT TO proteofm_api
            USING (code_hash = decode(nullif(current_setting('app.result_code_hash', true), ''), 'hex'));
        CREATE POLICY only_open_ones_change ON org.result_links AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (revoked_at IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (revoked_at, version) ON org.result_links TO proteofm_api;

        ALTER TABLE org.result_link_openings ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.result_link_openings FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.result_link_openings USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.result_link_openings TO proteofm_api;

        ALTER TABLE org.hold_rules ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.hold_rules FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.hold_rules USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT,
            UPDATE (trigger, batch_field_id, product_field_id, isolation_title, changed_by, changed_at, version)
            ON org.hold_rules TO proteofm_api;

        ALTER TABLE org.quality_holds ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.quality_holds FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.quality_holds USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.quality_holds TO proteofm_api;

        ALTER TABLE org.quality_hold_isolations ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.quality_hold_isolations FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.quality_hold_isolations USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.quality_hold_isolations TO proteofm_api;

        ALTER TABLE org.quality_hold_decisions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.quality_hold_decisions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.quality_hold_decisions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.quality_hold_decisions TO proteofm_api;
        """;

    /// <summary>The version before would forget that a batch is held, so the way back stops while it could lose something.</summary>
    public const string ResultsDown =
        """
        ALTER TABLE org.result_links NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.hold_rules NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.quality_holds NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.result_links) THEN
                RAISE EXCEPTION 'There are links to results. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.quality_holds) THEN
                RAISE EXCEPTION 'There are held batches. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.hold_rules) THEN
                RAISE EXCEPTION 'There are rules that hold batches. The version before cannot keep them.';
            END IF;
        END $$;
        """;

    /// <summary>
    /// The saved filters and the way to see dates belong to one person, so the API reaches only the rows of that person.
    /// The worker reads the limits by work type and moves late work, so it changes nothing but what such a move changes.
    /// Organizations that are there already get the new kinds of work.
    /// </summary>
    public const string Operations =
        """
        ALTER TABLE org.work_type_grants ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_type_grants FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_type_grants USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON org.work_type_grants TO proteofm_api;
        GRANT SELECT ON org.work_type_grants TO proteofm_worker;

        ALTER TABLE org.user_preferences ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.user_preferences FORCE ROW LEVEL SECURITY;
        CREATE POLICY own_rows ON org.user_preferences TO proteofm_api
            USING (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id())
            WITH CHECK (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id());
        GRANT SELECT, INSERT, UPDATE (date_format, week_start) ON org.user_preferences TO proteofm_api;

        ALTER TABLE org.saved_filters ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.saved_filters FORCE ROW LEVEL SECURITY;
        CREATE POLICY own_rows ON org.saved_filters TO proteofm_api
            USING (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id())
            WITH CHECK (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id());
        GRANT SELECT, INSERT, UPDATE (name, filter, version), DELETE ON org.saved_filters TO proteofm_api;

        GRANT UPDATE (team_id, department_id) ON org.work_orders TO proteofm_worker;
        GRANT SELECT, UPDATE (ended_at, minutes) ON org.time_entries TO proteofm_worker;

        ALTER TABLE org.work_types NO FORCE ROW LEVEL SECURITY;
        INSERT INTO org.work_types (tenant_id, id, key, is_active, created_at, version)
        SELECT tenants.id, gen_random_uuid(), keys.key, true, now(), 1
        FROM platform.tenants, unnest(ARRAY['project_task', 'order_task', 'general', 'downtime',
            'condition_monitoring', 'safety_incident', 'periodic']) AS keys(key);
        ALTER TABLE org.work_types FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>
    /// Without the limits people would see more than they may, so the way back stops while there is one. Work of a new kind
    /// stops it too, because it keeps its kind.
    /// </summary>
    public const string OperationsDown =
        """
        ALTER TABLE org.work_type_grants NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.user_preferences NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.saved_filters NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.work_type_grants) THEN
                RAISE EXCEPTION 'There are limits by work type. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.saved_filters) OR EXISTS (SELECT 1 FROM org.user_preferences) THEN
                RAISE EXCEPTION 'There are filters or choices of people. The version before cannot keep them.';
            END IF;
        END $$;

        ALTER TABLE org.work_types NO FORCE ROW LEVEL SECURITY;
        DELETE FROM org.work_types WHERE key IN ('project_task', 'order_task', 'general', 'downtime',
            'condition_monitoring', 'safety_incident', 'periodic');
        ALTER TABLE org.work_types FORCE ROW LEVEL SECURITY;

        REVOKE UPDATE (team_id, department_id) ON org.work_orders FROM proteofm_worker;
        REVOKE SELECT, UPDATE (ended_at, minutes) ON org.time_entries FROM proteofm_worker;
        """;

    /// <summary>
    /// The ledger of stock is only added to. The worker reads the balances of every organization that changed, and proposes
    /// orders inside the organization of the balance. It holds the part and the store while it compares, which needs the
    /// right to change a column, but no change passes. A person decides about a proposal once.
    /// </summary>
    public const string Parts =
        """
        ALTER TABLE org.parts ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.parts FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.parts USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (sku, normalized_sku, name, category, barcode, unit, properties, supplier_code,
            supplier_name, lead_time_days, minimum_stock, maximum_stock, reorder_point, unit_cost, currency, is_active,
            version) ON org.parts TO proteofm_api;
        GRANT SELECT, UPDATE (version) ON org.parts TO proteofm_worker;
        CREATE POLICY worker_only_locks ON org.parts AS RESTRICTIVE FOR UPDATE TO proteofm_worker
            USING (true) WITH CHECK (false);

        ALTER TABLE org.part_equivalents ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.part_equivalents FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.part_equivalents USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON org.part_equivalents TO proteofm_api;

        ALTER TABLE org.part_assets ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.part_assets FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.part_assets USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON org.part_assets TO proteofm_api;

        ALTER TABLE org.warehouses ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.warehouses FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.warehouses USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (code, name, is_active, version) ON org.warehouses TO proteofm_api;
        GRANT SELECT, UPDATE (version) ON org.warehouses TO proteofm_worker;
        CREATE POLICY worker_only_locks ON org.warehouses AS RESTRICTIVE FOR UPDATE TO proteofm_worker
            USING (true) WITH CHECK (false);

        ALTER TABLE org.bins ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.bins FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.bins USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (code, is_active, version) ON org.bins TO proteofm_api;

        ALTER TABLE org.stock_balances ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.stock_balances FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.stock_balances USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.stock_balances FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND check_due_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (on_hand, reserved, check_due_at) ON org.stock_balances TO proteofm_api;
        GRANT SELECT, UPDATE (check_due_at) ON org.stock_balances TO proteofm_worker;

        -- The ledger. No role of the application can change a line or take one away.
        ALTER TABLE org.stock_movements ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.stock_movements FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.stock_movements USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.stock_movements TO proteofm_api;

        ALTER TABLE org.part_needs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.part_needs FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.part_needs USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (quantity, changed_by, changed_at, version) ON org.part_needs TO proteofm_api;

        ALTER TABLE org.stock_reservations ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.stock_reservations FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.stock_reservations USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (remaining, closed_at) ON org.stock_reservations TO proteofm_api;

        ALTER TABLE org.stock_proposals ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.stock_proposals FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.stock_proposals USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_open_ones_change ON org.stock_proposals AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (state = 'Open') WITH CHECK (true);
        GRANT SELECT, UPDATE (state, decided_by, decided_at, reason, version) ON org.stock_proposals TO proteofm_api;
        GRANT SELECT, INSERT ON org.stock_proposals TO proteofm_worker;

        GRANT UPDATE (stock) ON org.notification_preferences TO proteofm_api;
        """;

    /// <summary>
    /// The version before knows neither parts nor stores. So the way back stops while there is one, before it takes anything
    /// away. Nothing else of this version can be there without a part or a store.
    /// </summary>
    public const string PartsDown =
        """
        ALTER TABLE org.parts NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.warehouses NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.role_assignments NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.invitation_grants NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.parts) OR EXISTS (SELECT 1 FROM org.warehouses) THEN
                RAISE EXCEPTION 'There are parts or stores. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM identity.role_assignments WHERE role = 'StoreKeeper')
                OR EXISTS (SELECT 1 FROM identity.invitation_grants WHERE role = 'StoreKeeper') THEN
                RAISE EXCEPTION 'There are store keepers. The version before does not know this role.';
            END IF;
        END $$;
        ALTER TABLE identity.role_assignments FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.invitation_grants FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>
    /// Service zones, qualifications and leave. The days of a qualification never change, only its document does. The worker
    /// reads what decides who may do work. It knows no leave, because only the absence counts.
    /// </summary>
    public const string RegionalPlanning =
        """
        ALTER TABLE org.service_zones ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.service_zones FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.service_zones USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.service_zone_places ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.service_zone_places FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.service_zone_places USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.service_zone_members ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.service_zone_members FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.service_zone_members USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.qualifications ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.qualifications FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.qualifications USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        ALTER TABLE org.leave_requests ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.leave_requests FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.leave_requests USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());

        GRANT SELECT, INSERT, UPDATE (name, is_active, version) ON org.service_zones TO proteofm_api;
        GRANT SELECT, INSERT, DELETE ON org.service_zone_places, org.service_zone_members TO proteofm_api;
        GRANT SELECT, INSERT, DELETE, UPDATE (file_id) ON org.qualifications TO proteofm_api;
        GRANT SELECT, INSERT, DELETE, UPDATE (status, absence_id, decided_by, decided_at, version)
            ON org.leave_requests TO proteofm_api;
        GRANT UPDATE (needs_qualification) ON org.skills TO proteofm_api;

        GRANT SELECT ON org.service_zones, org.service_zone_places, org.service_zone_members, org.qualifications,
            org.leave_requests TO proteofm_worker;
        -- The worker takes the document away when the scan refuses it.
        GRANT UPDATE (file_id) ON org.qualifications TO proteofm_worker;
        """;

    public const string RegionalPlanningDown =
        """
        -- The version before does not know this purpose and these kinds. The owner sees rows only while the rules do not bind it.
        ALTER TABLE org.files NO FORCE ROW LEVEL SECURITY;
        DELETE FROM org.files WHERE purpose = 'Qualification';
        ALTER TABLE org.files FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.notifications NO FORCE ROW LEVEL SECURITY;
        DELETE FROM org.notifications WHERE kind LIKE 'Leave%';
        ALTER TABLE org.notifications FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>
    /// A message is only added. The worker finds out who takes part in a conversation and who has muted it, and has no right
    /// on the messages, so no text can reach a mail. A file waits for its message like the photo of a form for its request.
    /// </summary>
    public const string Messages =
        """
        ALTER TABLE org.conversations ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.conversations FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.conversations USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (last_sequence, last_message_at) ON org.conversations TO proteofm_api;
        GRANT SELECT ON org.conversations TO proteofm_worker;

        ALTER TABLE org.messages ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.messages FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.messages USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.messages TO proteofm_api;

        ALTER TABLE org.conversation_receipts ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.conversation_receipts FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.conversation_receipts USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE, UPDATE (read_sequence, is_muted) ON org.conversation_receipts TO proteofm_api;
        GRANT SELECT ON org.conversation_receipts TO proteofm_worker;

        ALTER TABLE org.presences ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.presences FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.presences USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE, UPDATE (last_seen_at) ON org.presences TO proteofm_api;

        GRANT UPDATE (messages, email_comments, email_mentions, email_overdue, email_status, email_messages)
            ON org.notification_preferences TO proteofm_api;

        DROP POLICY only_answer_files_change ON org.files;
        CREATE POLICY only_answer_files_change ON org.files AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (purpose IN ('Answer', 'MessageDraft')) WITH CHECK (purpose IN ('Request', 'Message'));
        GRANT UPDATE (message_id) ON org.files TO proteofm_api;
        DROP POLICY worker_unused_answers ON org.files;
        CREATE POLICY worker_unused_answers ON org.files FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND purpose IN ('Answer', 'MessageDraft')
                AND created_at < now() - interval '1 day');
        """;

    /// <summary>
    /// The version before knows no messages, so the way back stops while there is one, before it takes anything away. A file
    /// without its message goes, and so do the notifications about a conversation.
    /// </summary>
    public const string MessagesDown =
        """
        ALTER TABLE org.messages NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.messages) THEN
                RAISE EXCEPTION 'There are messages. The version before cannot keep them.';
            END IF;
        END $$;
        DROP POLICY worker_unused_answers ON org.files;
        CREATE POLICY worker_unused_answers ON org.files FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND purpose = 'Answer' AND created_at < now() - interval '1 day');
        REVOKE UPDATE (message_id) ON org.files FROM proteofm_api;
        DROP POLICY only_answer_files_change ON org.files;
        CREATE POLICY only_answer_files_change ON org.files AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (purpose = 'Answer') WITH CHECK (purpose = 'Request');
        ALTER TABLE org.files NO FORCE ROW LEVEL SECURITY;
        DELETE FROM org.files WHERE purpose = 'MessageDraft';
        ALTER TABLE org.files FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.notifications NO FORCE ROW LEVEL SECURITY;
        DELETE FROM org.notifications WHERE conversation_id IS NOT NULL;
        ALTER TABLE org.notifications FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>The words can change because the clearing of personal data takes them out. Nobody deletes a request.</summary>
    public const string SupportRequests =
        """
        ALTER TABLE org.work_support_requests ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_support_requests FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_support_requests USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (attempted, need, state, decided_at, decided_by, decision_note, to_membership_id)
            ON org.work_support_requests TO proteofm_api;
        """;

    /// <summary>A request holds what somebody wrote, so the way back stops while there is one.</summary>
    public const string SupportRequestsDown =
        """
        ALTER TABLE org.work_support_requests NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.work_support_requests) THEN
                RAISE EXCEPTION 'There are requests for support. The version before cannot keep them.';
            END IF;
        END $$;
        ALTER TABLE org.notifications NO FORCE ROW LEVEL SECURITY;
        DELETE FROM org.notifications WHERE kind IN ('SupportRequested', 'SupportDecided');
        ALTER TABLE org.notifications FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>
    /// Vendors with their documents, contracts, jobs and people. A person of a vendor carries the vendor in the session of the
    /// database, so two vendors of an organization stay apart even when a query forgets to ask (ADR-0063).
    /// </summary>
    public const string Vendors =
        """
        -- The vendor whose person is at work, or nothing for the people of the organization. A policy with it only takes away:
        -- the rows still have to belong to the organization.
        CREATE FUNCTION platform.current_vendor_id() RETURNS uuid LANGUAGE sql STABLE PARALLEL SAFE
            AS $$ SELECT nullif(current_setting('app.vendor_id', true), '')::uuid $$;

        ALTER TABLE org.vendors ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendors FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendors USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY vendor_reads_own ON org.vendors AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR id = (SELECT platform.current_vendor_id()))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (kind, name, external_code, service_area, website, address, contact_name, contact_email,
            contact_phone, is_active, version) ON org.vendors TO proteofm_api;
        GRANT SELECT ON org.vendors TO proteofm_worker;

        ALTER TABLE org.vendor_sites ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendor_sites FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendor_sites USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.vendor_sites AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, DELETE ON org.vendor_sites TO proteofm_api;
        GRANT SELECT ON org.vendor_sites TO proteofm_worker;

        ALTER TABLE org.vendor_categories ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendor_categories FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendor_categories USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.vendor_categories AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, DELETE ON org.vendor_categories TO proteofm_api;

        ALTER TABLE org.vendor_parts ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendor_parts FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendor_parts USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.vendor_parts AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, DELETE ON org.vendor_parts TO proteofm_api;

        ALTER TABLE org.vendor_assets ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendor_assets FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendor_assets USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.vendor_assets AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, DELETE ON org.vendor_assets TO proteofm_api;

        ALTER TABLE org.vendor_documents ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendor_documents FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendor_documents USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.vendor_documents AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.vendor_documents FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_notice_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (valid_until, notice_days, next_notice_at, file_id, withdrawn_at, version)
            ON org.vendor_documents TO proteofm_api;
        GRANT SELECT, UPDATE (next_notice_at, file_id) ON org.vendor_documents TO proteofm_worker;

        ALTER TABLE org.vendor_contracts ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendor_contracts FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendor_contracts USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY vendor_reads_own ON org.vendor_contracts AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id()))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.vendor_contracts FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_notice_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (name, number, starts_on, ends_on, response_minutes, service_minutes, notice_days,
            next_notice_at, ended_at, end_reason, version) ON org.vendor_contracts TO proteofm_api;
        GRANT SELECT, UPDATE (next_notice_at) ON org.vendor_contracts TO proteofm_worker;

        ALTER TABLE org.vendor_jobs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendor_jobs FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendor_jobs USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY vendor_own ON org.vendor_jobs AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id()))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id()));
        -- A vendor changes a job only while it is open, and never gives itself one.
        CREATE POLICY vendor_changes_open_ones ON org.vendor_jobs AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR closed_at IS NULL) WITH CHECK (true);
        CREATE POLICY vendor_adds_none ON org.vendor_jobs AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (status, internal_note, responded_at, planned_arrival_at, submitted_at, return_reason,
            closed_at, close_reason, version) ON org.vendor_jobs TO proteofm_api;

        ALTER TABLE org.vendor_updates ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendor_updates FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendor_updates USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        -- What the organization wrote down about an outside service stays inside.
        CREATE POLICY vendor_own ON org.vendor_updates AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL
                OR (vendor_id = (SELECT platform.current_vendor_id()) AND source = 'Portal'))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL
                OR (vendor_id = (SELECT platform.current_vendor_id()) AND source = 'Portal'));
        GRANT SELECT, INSERT ON org.vendor_updates TO proteofm_api;

        ALTER TABLE org.vendor_files ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendor_files FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendor_files USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY vendor_own ON org.vendor_files AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id()))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL
                OR (vendor_id = (SELECT platform.current_vendor_id()) AND source = 'Portal'));
        CREATE POLICY vendor_takes_none_away ON org.vendor_files AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, DELETE ON org.vendor_files TO proteofm_api;
        GRANT SELECT, DELETE ON org.vendor_files TO proteofm_worker;

        ALTER TABLE org.vendor_ratings ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendor_ratings FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendor_ratings USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.vendor_ratings AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        -- A rating stays as it was given. No role of the application can change one.
        GRANT SELECT, INSERT ON org.vendor_ratings TO proteofm_api;

        ALTER TABLE org.vendor_accesses ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendor_accesses FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendor_accesses USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY vendor_reads_own ON org.vendor_accesses AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id()))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (membership_id, valid_until, ended_at, version) ON org.vendor_accesses TO proteofm_api;

        ALTER TABLE org.vendor_access_jobs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.vendor_access_jobs FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.vendor_access_jobs USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY vendor_reads_own ON org.vendor_access_jobs AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id()))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, DELETE ON org.vendor_access_jobs TO proteofm_api;

        -- A person of a vendor reaches the work and the files behind the jobs of this vendor, whatever a query asks for.
        CREATE POLICY vendor_work ON org.work_orders AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR EXISTS (SELECT 1 FROM org.vendor_jobs j
                WHERE j.tenant_id = work_orders.tenant_id AND j.work_order_id = work_orders.id
                    AND j.vendor_id = (SELECT platform.current_vendor_id())))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        -- The insert of new evidence reads its own row back, before the link to the vendor can stand.
        CREATE POLICY vendor_reads_shared ON org.files AS RESTRICTIVE FOR SELECT TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR EXISTS (SELECT 1 FROM org.vendor_files f
                WHERE f.tenant_id = files.tenant_id AND f.file_id = files.id
                    AND f.vendor_id = (SELECT platform.current_vendor_id()))
                OR (purpose = 'Work' AND created_by = platform.current_user_id() AND EXISTS (
                    SELECT 1 FROM org.vendor_jobs j
                    WHERE j.tenant_id = files.tenant_id AND j.work_order_id = files.work_order_id AND j.closed_at IS NULL
                        AND j.vendor_id = (SELECT platform.current_vendor_id()))));
        CREATE POLICY vendor_adds_evidence ON org.files AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL OR (purpose = 'Work' AND EXISTS (
                SELECT 1 FROM org.vendor_jobs j
                WHERE j.tenant_id = files.tenant_id AND j.work_order_id = files.work_order_id AND j.closed_at IS NULL
                    AND j.vendor_id = (SELECT platform.current_vendor_id()))));
        CREATE POLICY vendor_changes_none ON org.files AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY vendor_takes_none_away ON org.files AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL);

        -- A linked asset stands at a site that the vendor covers.
        CREATE FUNCTION org.check_vendor_asset() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM org.assets a JOIN org.vendor_sites s ON s.tenant_id = a.tenant_id
                    AND s.facility_id = a.facility_id
                WHERE a.tenant_id = NEW.tenant_id AND a.id = NEW.asset_id AND s.vendor_id = NEW.vendor_id) THEN
                RAISE EXCEPTION 'The asset stands at a site that the vendor does not cover.'
                    USING ERRCODE = 'foreign_key_violation', CONSTRAINT = 'tr_vendor_assets_site';
            END IF;
            RETURN NEW;
        END $$;
        CREATE CONSTRAINT TRIGGER tr_vendor_assets_site AFTER INSERT ON org.vendor_assets DEFERRABLE INITIALLY DEFERRED
            FOR EACH ROW EXECUTE FUNCTION org.check_vendor_asset();

        -- A person of a vendor has no role, team or department, or the limits of the portal would have a way around them.
        CREATE FUNCTION identity.check_not_of_vendor() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (SELECT 1 FROM identity.memberships m WHERE m.tenant_id = NEW.tenant_id AND m.id = NEW.membership_id
                AND m.vendor_id IS NOT NULL) THEN
                RAISE EXCEPTION 'A person of a vendor cannot have this.'
                    USING ERRCODE = 'check_violation', CONSTRAINT = 'tr_' || TG_TABLE_NAME || '_not_of_vendor';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER tr_role_assignments_not_of_vendor BEFORE INSERT OR UPDATE ON identity.role_assignments
            FOR EACH ROW EXECUTE FUNCTION identity.check_not_of_vendor();
        CREATE TRIGGER tr_team_members_not_of_vendor BEFORE INSERT OR UPDATE ON org.team_members
            FOR EACH ROW EXECUTE FUNCTION identity.check_not_of_vendor();
        CREATE TRIGGER tr_department_members_not_of_vendor BEFORE INSERT OR UPDATE ON org.department_members
            FOR EACH ROW EXECUTE FUNCTION identity.check_not_of_vendor();
        """;

    /// <summary>
    /// The version before knows neither vendors nor people who are limited to one. So the way back stops while there is one,
    /// before it takes anything away.
    /// </summary>
    public const string VendorsDown =
        """
        ALTER TABLE org.vendors NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.memberships NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.role_assignments NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.invitation_grants NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.vendors) THEN
                RAISE EXCEPTION 'There are vendors. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM identity.memberships WHERE vendor_id IS NOT NULL) THEN
                RAISE EXCEPTION 'There are people of vendors. The version before would not limit them.';
            END IF;
            IF EXISTS (SELECT 1 FROM identity.role_assignments WHERE role = 'Purchaser')
                OR EXISTS (SELECT 1 FROM identity.invitation_grants WHERE role = 'Purchaser') THEN
                RAISE EXCEPTION 'There are purchasers. The version before does not know this role.';
            END IF;
        END $$;
        ALTER TABLE identity.memberships FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.role_assignments FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.invitation_grants FORCE ROW LEVEL SECURITY;

        DROP TRIGGER tr_role_assignments_not_of_vendor ON identity.role_assignments;
        DROP TRIGGER tr_team_members_not_of_vendor ON org.team_members;
        DROP TRIGGER tr_department_members_not_of_vendor ON org.department_members;
        DROP FUNCTION identity.check_not_of_vendor();
        DROP POLICY vendor_work ON org.work_orders;
        DROP POLICY vendor_reads_shared ON org.files;
        DROP POLICY vendor_adds_evidence ON org.files;
        DROP POLICY vendor_changes_none ON org.files;
        DROP POLICY vendor_takes_none_away ON org.files;
        """;

    /// <summary>Runs after the tables of the vendors are gone, because their triggers and policies need these.</summary>
    public const string VendorFunctionsDown =
        """
        DROP FUNCTION org.check_vendor_asset();
        DROP FUNCTION platform.current_vendor_id();
        """;

    /// <summary>
    /// The tables of the purchases (ADR-0067). Receipts and decisions only grow, the lines of a version stay once it was
    /// submitted, and a vendor reads nothing but its own sent orders.
    /// </summary>
    public const string Purchases =
        """
        ALTER TABLE org.purchase_queues ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.purchase_queues FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.purchase_queues USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.purchase_queues AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (kind, name, is_active, version) ON org.purchase_queues TO proteofm_api;

        ALTER TABLE org.purchase_queue_categories ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.purchase_queue_categories FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.purchase_queue_categories USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.purchase_queue_categories AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, DELETE ON org.purchase_queue_categories TO proteofm_api;

        ALTER TABLE org.purchase_queue_members ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.purchase_queue_members FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.purchase_queue_members USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.purchase_queue_members AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, DELETE ON org.purchase_queue_members TO proteofm_api;

        ALTER TABLE org.purchase_requests ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.purchase_requests FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.purchase_requests USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.purchase_requests AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (state, order_id, cancel_reason, version) ON org.purchase_requests TO proteofm_api;
        GRANT SELECT ON org.purchase_requests TO proteofm_worker;

        ALTER TABLE org.supplier_catalog_versions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.supplier_catalog_versions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.supplier_catalog_versions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.supplier_catalog_versions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.supplier_catalog_versions TO proteofm_api;

        ALTER TABLE org.supplier_offers ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.supplier_offers FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.supplier_offers USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.supplier_offers AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (withdrawn_at, version) ON org.supplier_offers TO proteofm_api;

        ALTER TABLE org.quote_lines ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.quote_lines FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.quote_lines USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.quote_lines AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.quote_lines TO proteofm_api;

        ALTER TABLE org.purchase_order_counters ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.purchase_order_counters FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.purchase_order_counters USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.purchase_order_counters AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (last) ON org.purchase_order_counters TO proteofm_api;

        -- A vendor sees its own orders, and only while the last version is the one that was sent.
        ALTER TABLE org.purchase_orders ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.purchase_orders FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.purchase_orders USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY vendor_own ON org.purchase_orders AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL
                OR (vendor_id = (SELECT platform.current_vendor_id()) AND sent_version = current_version))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL
                OR (vendor_id = (SELECT platform.current_vendor_id()) AND sent_version = current_version));
        CREATE POLICY vendor_adds_none ON org.purchase_orders AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT,
            UPDATE (state, current_version, sent_version, sent_at, closed_at, close_reason, version) ON org.purchase_orders TO proteofm_api;
        GRANT SELECT ON org.purchase_orders TO proteofm_worker;

        ALTER TABLE org.purchase_order_versions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.purchase_order_versions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.purchase_order_versions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY vendor_reads_sent ON org.purchase_order_versions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR EXISTS (
                SELECT 1 FROM org.purchase_orders AS sent
                WHERE sent.tenant_id = purchase_order_versions.tenant_id AND sent.id = purchase_order_versions.order_id
                    AND sent.sent_version = purchase_order_versions.number))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        -- A decision is final. What changes later is another version.
        CREATE POLICY only_undecided_change ON org.purchase_order_versions AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (decision IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT,
            UPDATE (currency, delivery_address, invoice_address, note, net_total, tax_total, gross_total, submitted_by,
                submitted_at, decision, decided_by, decided_at, decision_reason) ON org.purchase_order_versions TO proteofm_api;

        ALTER TABLE org.purchase_order_lines ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.purchase_order_lines FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.purchase_order_lines USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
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
        GRANT SELECT, INSERT, DELETE ON org.purchase_order_lines TO proteofm_api;
        GRANT SELECT ON org.purchase_order_lines TO proteofm_worker;

        ALTER TABLE org.purchase_order_updates ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.purchase_order_updates FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.purchase_order_updates USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY vendor_own ON org.purchase_order_updates AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR vendor_id = (SELECT platform.current_vendor_id()))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL
                OR (vendor_id = (SELECT platform.current_vendor_id()) AND source = 'Portal'));
        GRANT SELECT, INSERT ON org.purchase_order_updates TO proteofm_api;

        ALTER TABLE org.purchase_receipts ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.purchase_receipts FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.purchase_receipts USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.purchase_receipts AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.purchase_receipts TO proteofm_api;

        ALTER TABLE org.purchase_receipt_lines ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.purchase_receipt_lines FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.purchase_receipt_lines USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY vendor_reads_sent ON org.purchase_receipt_lines AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL OR EXISTS (
                SELECT 1 FROM org.purchase_orders AS sent
                WHERE sent.tenant_id = purchase_receipt_lines.tenant_id AND sent.id = purchase_receipt_lines.order_id
                    AND sent.sent_version = purchase_receipt_lines.version_number))
            WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.purchase_receipt_lines TO proteofm_api;
        GRANT SELECT ON org.purchase_receipt_lines TO proteofm_worker;

        GRANT UPDATE (opens_orders) ON org.vendor_accesses TO proteofm_api;
        """;

    /// <summary>Runs before the tables go. It keeps an organization with orders on this version.</summary>
    public const string PurchasesDown =
        """
        ALTER TABLE org.purchase_orders NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.purchase_requests NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.import_batches NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.purchase_orders) OR EXISTS (SELECT 1 FROM org.purchase_requests) THEN
                RAISE EXCEPTION 'There are purchases. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.import_batches WHERE kind = 'Offers') THEN
                RAISE EXCEPTION 'There are imported catalogues. The version before does not know them.';
            END IF;
        END $$;
        ALTER TABLE org.import_batches FORCE ROW LEVEL SECURITY;
        REVOKE UPDATE (opens_orders) ON org.vendor_accesses FROM proteofm_api;
        DROP POLICY vendor_reads_sent ON org.purchase_receipt_lines;
        DROP POLICY only_drafts_shrink ON org.purchase_order_lines;
        DROP POLICY only_drafts_grow ON org.purchase_order_lines;
        DROP POLICY vendor_reads_sent ON org.purchase_order_lines;
        DROP POLICY vendor_reads_sent ON org.purchase_order_versions;
        """;

    /// <summary>
    /// Costs, budgets and the life of assets (ADR-0068). Lines, rates, events and versions of a budget are only added to, so nobody
    /// has the right to change or delete one. A person of a vendor sees none of it.
    /// </summary>
    public const string Costs =
        """
        ALTER TABLE org.cost_rates ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.cost_rates FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.cost_rates USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.cost_rates AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.cost_rates TO proteofm_api;

        ALTER TABLE org.cost_entries ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.cost_entries FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.cost_entries USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.cost_entries AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.cost_entries TO proteofm_api;

        ALTER TABLE org.budgets ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.budgets FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.budgets USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.budgets AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.budgets TO proteofm_api;

        ALTER TABLE org.budget_versions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.budget_versions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.budget_versions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.budget_versions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.budget_versions TO proteofm_api;

        ALTER TABLE org.asset_events ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.asset_events FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.asset_events USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.asset_events AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.asset_events TO proteofm_api;

        ALTER TABLE org.asset_transfers ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.asset_transfers FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.asset_transfers USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.asset_transfers AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.asset_transfers TO proteofm_api;

        GRANT UPDATE (version) ON org.budgets TO proteofm_api;

        -- A closed transfer is history.
        CREATE POLICY only_open_change ON org.asset_transfers AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (closed_at IS NULL) WITH CHECK (true);
        GRANT UPDATE (status, from_accepted_by, from_accepted_at, to_accepted_by, to_accepted_at, to_location_id,
            serial_choice, new_serial_number, closed_by, closed_at, close_reason, version) ON org.asset_transfers TO proteofm_api;
        GRANT UPDATE (facility_id) ON org.assets TO proteofm_api;
        GRANT DELETE ON org.place_centers TO proteofm_api;

        -- A line names an asset of its site. Work that stayed at the old site, and a line that is taken back, keep their asset.
        CREATE FUNCTION org.check_cost_asset() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.assets a WHERE a.tenant_id = NEW.tenant_id AND a.id = NEW.asset_id
                    AND a.facility_id <> NEW.facility_id)
                AND NOT EXISTS (SELECT 1 FROM org.work_orders w WHERE w.tenant_id = NEW.tenant_id
                    AND w.id = NEW.work_order_id AND w.asset_id = NEW.asset_id)
                AND NOT EXISTS (SELECT 1 FROM org.cost_entries c WHERE c.tenant_id = NEW.tenant_id
                    AND c.id = NEW.reverses_id AND c.asset_id = NEW.asset_id) THEN
                RAISE EXCEPTION 'The asset stands in another facility.'
                    USING ERRCODE = 'foreign_key_violation', CONSTRAINT = 'tr_cost_entries_asset_facility';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER check_asset_on_insert BEFORE INSERT ON org.cost_entries FOR EACH ROW
            WHEN (NEW.asset_id IS NOT NULL) EXECUTE FUNCTION org.check_cost_asset();

        -- A rate of a site counts only there, and a job of a vendor is paid at its own work.
        CREATE FUNCTION org.check_cost_source() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.cost_rates r WHERE r.tenant_id = NEW.tenant_id AND r.id = NEW.rate_id
                AND r.facility_id <> NEW.facility_id) THEN
                RAISE EXCEPTION 'The rate is for another facility.'
                    USING ERRCODE = 'foreign_key_violation', CONSTRAINT = 'tr_cost_entries_rate_facility';
            END IF;
            IF EXISTS (SELECT 1 FROM org.vendor_jobs j WHERE j.tenant_id = NEW.tenant_id AND j.id = NEW.vendor_job_id
                AND (j.facility_id <> NEW.facility_id OR j.work_order_id <> NEW.work_order_id)) THEN
                RAISE EXCEPTION 'The job belongs to other work.'
                    USING ERRCODE = 'foreign_key_violation', CONSTRAINT = 'tr_cost_entries_job_facility';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER check_source_on_insert BEFORE INSERT ON org.cost_entries FOR EACH ROW
            WHEN (NEW.rate_id IS NOT NULL OR NEW.vendor_job_id IS NOT NULL) EXECUTE FUNCTION org.check_cost_source();
        CREATE TRIGGER check_asset_on_insert BEFORE INSERT ON org.asset_events FOR EACH ROW
            EXECUTE FUNCTION org.check_inspection_asset();

        -- A transfer starts where the asset stands.
        CREATE FUNCTION org.check_transfer_asset() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.assets a WHERE a.tenant_id = NEW.tenant_id AND a.id = NEW.asset_id
                AND a.facility_id <> NEW.from_facility_id) THEN
                RAISE EXCEPTION 'The asset stands in another facility.'
                    USING ERRCODE = 'foreign_key_violation', CONSTRAINT = 'tr_asset_transfers_asset_facility';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER check_asset_on_insert BEFORE INSERT ON org.asset_transfers FOR EACH ROW
            EXECUTE FUNCTION org.check_transfer_asset();

        -- The worker stops timers, and the time of a person is counted as a cost when its timer stops.
        GRANT SELECT ON org.cost_rates TO proteofm_worker;
        GRANT SELECT, INSERT ON org.cost_entries TO proteofm_worker;
        GRANT SELECT (department_id) ON org.assets TO proteofm_worker;
        GRANT SELECT (tenant_id, id, facility_id, work_order_id) ON org.vendor_jobs TO proteofm_worker;
        """;

    /// <summary>Runs before the tables go. It keeps an organization with costs or with history of assets on this version.</summary>
    public const string CostsDown =
        """
        ALTER TABLE org.cost_rates NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.cost_entries NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.budgets NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.asset_events NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.asset_transfers NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.cost_entries) OR EXISTS (SELECT 1 FROM org.cost_rates)
                OR EXISTS (SELECT 1 FROM org.budgets) THEN
                RAISE EXCEPTION 'There are costs. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.asset_events) OR EXISTS (SELECT 1 FROM org.asset_transfers) THEN
                RAISE EXCEPTION 'There is history of assets. The version before cannot keep it.';
            END IF;
        END $$;
        REVOKE DELETE ON org.place_centers FROM proteofm_api;
        REVOKE SELECT (tenant_id, id, facility_id, work_order_id) ON org.vendor_jobs FROM proteofm_worker;
        REVOKE SELECT (department_id) ON org.assets FROM proteofm_worker;
        REVOKE SELECT, INSERT ON org.cost_entries FROM proteofm_worker;
        REVOKE SELECT ON org.cost_rates FROM proteofm_worker;
        REVOKE UPDATE (facility_id) ON org.assets FROM proteofm_api;
        DROP TRIGGER check_asset_on_insert ON org.asset_transfers;
        DROP FUNCTION org.check_transfer_asset();
        DROP TRIGGER check_asset_on_insert ON org.asset_events;
        DROP TRIGGER check_source_on_insert ON org.cost_entries;
        DROP FUNCTION org.check_cost_source();
        DROP TRIGGER check_asset_on_insert ON org.cost_entries;
        DROP FUNCTION org.check_cost_asset();
        """;

    /// <summary>
    /// The own roles, the names of the states and the rules belong to one organization. A published version and a run are
    /// never changed. The worker runs the rules, so it reads the rights of their publisher.
    /// </summary>
    public const string Workflows =
        """
        ALTER TABLE identity.role_profiles ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.role_profiles FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.role_profiles USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (name, permissions, is_active, version) ON identity.role_profiles TO proteofm_api;

        ALTER TABLE identity.role_profile_grants ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.role_profile_grants FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON identity.role_profile_grants USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON identity.role_profile_grants TO proteofm_api;
        GRANT SELECT ON identity.role_profiles, identity.role_profile_grants TO proteofm_worker;

        ALTER TABLE org.status_names ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.status_names FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.status_names USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON org.status_names TO proteofm_api;

        ALTER TABLE org.automation_rules ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.automation_rules FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.automation_rules USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (name, definition, published_number, is_active, version) ON org.automation_rules
            TO proteofm_api;

        ALTER TABLE org.automation_versions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.automation_versions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.automation_versions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.automation_versions TO proteofm_api;
        GRANT SELECT ON org.automation_rules, org.automation_versions TO proteofm_worker;

        ALTER TABLE org.rule_runs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.rule_runs FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.rule_runs USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT ON org.rule_runs TO proteofm_api;
        GRANT SELECT, INSERT ON org.rule_runs TO proteofm_worker;

        GRANT SELECT (is_active) ON org.work_types TO proteofm_worker;

        -- A person of a vendor has the portal only: no own role, no own names and nothing of the rules. Their session
        -- still reads the own roles, because its steps tell the planners, and some of them have an own role.
        CREATE TRIGGER tr_role_profile_grants_not_of_vendor BEFORE INSERT OR UPDATE ON identity.role_profile_grants
            FOR EACH ROW EXECUTE FUNCTION identity.check_not_of_vendor();
        CREATE POLICY not_for_vendors ON org.status_names AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.automation_rules AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.automation_versions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.rule_runs AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        """;

    /// <summary>
    /// Whoever has only an own role would lose every right without a word, so the way back stops while there is one. Rules
    /// stop it too, because nobody would notice that their work stays undone.
    /// </summary>
    public const string WorkflowsDown =
        """
        ALTER TABLE identity.role_profile_grants NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.automation_rules NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM identity.role_profile_grants) THEN
                RAISE EXCEPTION 'There are people with an own role. The version before cannot keep it.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.automation_rules WHERE is_active) THEN
                RAISE EXCEPTION 'There are rules in force. The version before cannot run them.';
            END IF;
        END $$;

        REVOKE SELECT (is_active) ON org.work_types FROM proteofm_worker;
        """;

    /// <summary>
    /// The worker reads the texts that it sends to a translation server, and writes only the outcome. The columns that say
    /// which text a translation belongs to never change. It reads the uses of a procedure, because one sensitive use keeps its
    /// text inside. A person of a vendor has no translation at all, because the portal shows the original.
    /// </summary>
    public const string Translations =
        """
        ALTER TABLE org.translation_settings ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.translation_settings FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.translation_settings USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.translation_settings AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.translation_settings TO proteofm_api;
        GRANT UPDATE (is_on, source_language, target_languages, provider, address, protected_key, needs_review,
            sends_sensitive, version) ON org.translation_settings TO proteofm_api;
        GRANT SELECT ON org.translation_settings TO proteofm_worker;

        ALTER TABLE org.translation_glossaries ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.translation_glossaries FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.translation_glossaries USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.translation_glossaries AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.translation_glossaries TO proteofm_api;
        GRANT SELECT ON org.translation_glossaries TO proteofm_worker;

        ALTER TABLE org.translations ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.translations FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.translations USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.translations AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, DELETE ON org.translations TO proteofm_api;
        GRANT UPDATE (state, texts, code, reviewed_by, reviewed_at, version) ON org.translations TO proteofm_api;
        GRANT SELECT, DELETE ON org.translations TO proteofm_worker;
        GRANT UPDATE (state, texts, code, version) ON org.translations TO proteofm_worker;

        GRANT SELECT (tenant_id, id, work_order_id, text) ON org.work_order_comments TO proteofm_worker;
        GRANT SELECT (tenant_id, id, name, title, description, work_type_id, procedure_id)
            ON org.work_order_templates TO proteofm_worker;
        GRANT SELECT (title, description, definition) ON org.procedure_versions TO proteofm_worker;
        GRANT SELECT (tenant_id, id, work_type_id) ON org.procedures TO proteofm_worker;
        GRANT SELECT (procedure_version_id, work_order_id) ON org.inspections TO proteofm_worker;
        """;

    public const string TranslationsDown =
        """
        REVOKE SELECT (tenant_id, id, work_order_id, text) ON org.work_order_comments FROM proteofm_worker;
        REVOKE SELECT (tenant_id, id, name, title, description, work_type_id, procedure_id)
            ON org.work_order_templates FROM proteofm_worker;
        REVOKE SELECT (title, description, definition) ON org.procedure_versions FROM proteofm_worker;
        REVOKE SELECT (tenant_id, id, work_type_id) ON org.procedures FROM proteofm_worker;
        REVOKE SELECT (procedure_version_id, work_order_id) ON org.inspections FROM proteofm_worker;
        """;

    /// <summary>
    /// What makes a round a patrol, and the incidents, handovers and visitors of the guards. What somebody did or missed is only
    /// added. The worker raises missed points, sends the next notice of an incident, takes the name of a refused file out of its
    /// evidence, and deletes visitors whose time is over. It has no right on the handovers and on the history of an incident.
    /// </summary>
    public const string Security =
        """
        ALTER TABLE org.patrol_programs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.patrol_programs FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.patrol_programs USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.patrol_programs AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (shift) ON org.patrol_programs TO proteofm_api;
        GRANT SELECT ON org.patrol_programs TO proteofm_worker;

        ALTER TABLE org.patrol_rounds ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.patrol_rounds FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.patrol_rounds USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.patrol_rounds AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.patrol_rounds FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND notice_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (notice_at) ON org.patrol_rounds TO proteofm_api, proteofm_worker;

        ALTER TABLE org.patrol_visits ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.patrol_visits FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.patrol_visits USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.patrol_visits AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.patrol_visits TO proteofm_api;
        GRANT SELECT ON org.patrol_visits TO proteofm_worker;

        ALTER TABLE org.patrol_misses ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.patrol_misses FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.patrol_misses USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.patrol_misses AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.patrol_misses TO proteofm_api, proteofm_worker;

        ALTER TABLE org.security_incidents ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.security_incidents FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.security_incidents USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.security_incidents AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.security_incidents FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_notice_at IS NOT NULL);
        CREATE POLICY new_ones_are_open ON org.security_incidents AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (state = 'Open' AND first_response_at IS NULL);
        GRANT SELECT, INSERT, UPDATE (state, holder_id, first_response_at, resolved_at, closed_at, next_notice_at, version)
            ON org.security_incidents TO proteofm_api;
        GRANT SELECT, UPDATE (next_notice_at) ON org.security_incidents TO proteofm_worker;

        ALTER TABLE org.security_incident_entries ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.security_incident_entries FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.security_incident_entries USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.security_incident_entries AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.security_incident_entries TO proteofm_api;

        ALTER TABLE org.security_incident_files ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.security_incident_files FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.security_incident_files USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.security_incident_files AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.security_incident_files TO proteofm_api;
        GRANT SELECT (tenant_id, id, file_id), UPDATE (file_id) ON org.security_incident_files TO proteofm_worker;

        ALTER TABLE org.security_incident_notices ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.security_incident_notices FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.security_incident_notices USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.security_incident_notices AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.security_incident_notices TO proteofm_api, proteofm_worker;

        ALTER TABLE org.security_handovers ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.security_handovers FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.security_handovers USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.security_handovers AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY new_ones_wait ON org.security_handovers AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (accepted_at IS NULL AND withdrawn_at IS NULL);
        GRANT SELECT, INSERT, UPDATE (note, accepted_at, withdrawn_at) ON org.security_handovers TO proteofm_api;

        ALTER TABLE org.security_handover_incidents ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.security_handover_incidents FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.security_handover_incidents USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.security_handover_incidents AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.security_handover_incidents TO proteofm_api;

        ALTER TABLE org.security_visitors ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.security_visitors FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.security_visitors USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.security_visitors AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.security_visitors FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL);
        GRANT SELECT, INSERT, UPDATE (left_at, host_user_id), DELETE ON org.security_visitors TO proteofm_api;
        GRANT SELECT, DELETE ON org.security_visitors TO proteofm_worker;

        -- The route, the points and the times of a patrol stand in the tables of the inspections.
        CREATE POLICY not_for_vendors ON org.inspection_programs AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.inspection_program_checkpoints AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.inspection_rounds AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.inspection_round_checkpoints AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        """;

    /// <summary>
    /// The version before would show patrols as inspections, and would open the files of incidents to everybody who sees assets.
    /// So the way back stops while there is a route or an incident, and while somebody has the role of a guard, which that version
    /// cannot read. Handovers and visitors go with their tables.
    /// </summary>
    public const string SecurityDown =
        """
        DROP POLICY not_for_vendors ON org.inspection_programs;
        DROP POLICY not_for_vendors ON org.inspection_program_checkpoints;
        DROP POLICY not_for_vendors ON org.inspection_rounds;
        DROP POLICY not_for_vendors ON org.inspection_round_checkpoints;
        ALTER TABLE org.patrol_programs NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.security_incidents NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.role_assignments NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.invitation_grants NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.patrol_programs) OR EXISTS (SELECT 1 FROM org.security_incidents) THEN
                RAISE EXCEPTION 'There are patrol routes or security incidents. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM identity.role_assignments WHERE role = 'SecurityGuard')
                OR EXISTS (SELECT 1 FROM identity.invitation_grants WHERE role = 'SecurityGuard') THEN
                RAISE EXCEPTION 'Somebody has the role of a guard. The version before does not know it.';
            END IF;
        END $$;
        ALTER TABLE identity.role_assignments FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.invitation_grants FORCE ROW LEVEL SECURITY;
        """;

    /// <summary>
    /// The permits for dangerous work. The three types of the system go in before the policies are forced. A new permit is a
    /// draft, so nobody writes one that was never approved. The worker ends permits whose period is over, lets their work rest,
    /// and takes the name of a refused file out of them.
    /// </summary>
    public const string WorkPermits =
        """
        INSERT INTO org.work_permit_types (tenant_id, id, key, is_active, created_at, version)
            SELECT tenants.id, gen_random_uuid(), keys.key, true, now(), 1
            FROM platform.tenants, unnest(ARRAY['hot_work', 'work_at_height', 'confined_space']) AS keys(key);

        ALTER TABLE org.work_permit_types ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_permit_types FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_permit_types USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (name, is_active, draft, version) ON org.work_permit_types TO proteofm_api;

        ALTER TABLE org.work_permit_type_versions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_permit_type_versions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_permit_type_versions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.work_permit_type_versions TO proteofm_api;
        GRANT SELECT ON org.work_permit_type_versions TO proteofm_worker;

        ALTER TABLE org.work_permit_requirements ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_permit_requirements FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_permit_requirements USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY needs_of_work_stay ON org.work_permit_requirements AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (work_order_id IS NULL);
        GRANT SELECT, INSERT, DELETE, UPDATE (lifted_at, lifted_by, lift_reason) ON org.work_permit_requirements
            TO proteofm_api;
        GRANT SELECT ON org.work_permit_requirements TO proteofm_worker;

        ALTER TABLE org.work_permits ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_permits FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_permits USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.work_permits FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND state IN ('Approved', 'Active'));
        CREATE POLICY new_ones_are_drafts ON org.work_permits AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (state = 'Draft' AND reviewed_by IS NULL AND decided_by IS NULL AND started_at IS NULL);
        GRANT SELECT, INSERT, UPDATE (type_version_id, state, scope_location_id, scope_asset_id, scope_work_type_id,
            scope_category_id, valid_from, valid_until, extra_measures, submitted_at, reviewed_at, reviewed_by, decided_at,
            decided_by, decision_note, approval_file_id, started_at, started_by, stopped_at, stopped_by, stop_reason,
            stop_note, handed_back_at, handed_back_by, hand_back_note, hand_back_file_id, closed_at, closed_by, version)
            ON org.work_permits TO proteofm_api;
        GRANT SELECT, UPDATE (state, stopped_at, approval_file_id, hand_back_file_id, version)
            ON org.work_permits TO proteofm_worker;

        ALTER TABLE org.work_permit_crew ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_permit_crew FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_permit_crew USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, DELETE ON org.work_permit_crew TO proteofm_api;
        GRANT SELECT ON org.work_permit_crew TO proteofm_worker;

        GRANT UPDATE (hold_reason, hold_note) ON org.work_orders TO proteofm_worker;

        -- A vendor learns nothing about permits, only whether its job may begin.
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
        CREATE FUNCTION org.needs_work_permit(target uuid) RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER
            SET search_path = pg_catalog, pg_temp AS $$
            SELECT EXISTS (SELECT 1 FROM org.work_orders w
                JOIN org.work_permit_requirements r ON r.tenant_id = w.tenant_id AND r.lifted_at IS NULL
                    AND (r.work_type_id = w.work_type_id OR r.category_id = w.category_id OR r.work_order_id = w.id)
                WHERE w.tenant_id = platform.current_tenant_id() AND w.id = target AND w.sample_set_id IS NULL);
        $$;
        REVOKE ALL ON FUNCTION org.needs_work_permit(uuid) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION org.needs_work_permit(uuid) TO proteofm_api;
        """;

    /// <summary>
    /// The version before would let work begin that needs a permit, so the way back stops while there is a need or a permit.
    /// </summary>
    public const string WorkPermitsDown =
        """
        ALTER TABLE org.work_permit_requirements NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.work_permits NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.work_permit_requirements) OR EXISTS (SELECT 1 FROM org.work_permits) THEN
                RAISE EXCEPTION 'There is work that needs a permit. The version before would let it begin without one.';
            END IF;
        END $$;
        DROP FUNCTION org.needs_work_permit(uuid);
        REVOKE UPDATE (hold_reason, hold_note) ON org.work_orders FROM proteofm_worker;
        """;

    /// <summary>
    /// What was measured, approved or found is only added to. The limits change once, from a draft to a decision, and a period
    /// gets its result once. The worker finds the obligations that are due before it knows their organization. Then it opens
    /// the cases inside that organization, also with the work that the rule for findings asks for.
    /// </summary>
    public const string EnvironmentDuties =
        """
        ALTER TABLE org.environment_obligations ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.environment_obligations FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.environment_obligations USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.environment_obligations FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_look_at IS NOT NULL);
        GRANT SELECT, INSERT, UPDATE (name, source, responsible_id, team_id, ends_on, next_look_at, version)
            ON org.environment_obligations TO proteofm_api;
        GRANT SELECT, UPDATE (next_look_at) ON org.environment_obligations TO proteofm_worker;

        ALTER TABLE org.environment_thresholds ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.environment_thresholds FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.environment_thresholds USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY new_ones_are_drafts ON org.environment_thresholds AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (state = 'Draft');
        CREATE POLICY only_drafts_change ON org.environment_thresholds AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (state = 'Draft') WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (state, decided_by, decided_at, refusal_reason) ON org.environment_thresholds
            TO proteofm_api;

        ALTER TABLE org.environment_periods ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.environment_periods FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.environment_periods USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_without_a_result ON org.environment_periods AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (recorded_at IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (value, threshold_id, outcome, recorded_at, recorded_by) ON org.environment_periods
            TO proteofm_api;
        GRANT SELECT, INSERT ON org.environment_periods TO proteofm_worker;

        ALTER TABLE org.environment_breaches ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.environment_breaches FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.environment_breaches USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.environment_breaches TO proteofm_api, proteofm_worker;

        ALTER TABLE org.environment_documents ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.environment_documents FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.environment_documents USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY only_without_a_file ON org.environment_documents AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (file_id IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (file_id) ON org.environment_documents TO proteofm_api;
        GRANT SELECT, UPDATE (file_id, reminded_at) ON org.environment_documents TO proteofm_worker;

        GRANT INSERT, UPDATE (corrective_work_order_id, origin_work_order_id) ON org.findings TO proteofm_worker;
        GRANT SELECT (tenant_id, automatic_work, changed_by) ON org.finding_rules TO proteofm_worker;
        GRANT SELECT (created_at) ON org.work_types TO proteofm_worker;

        -- What an organization measures and owes the authorities is not for its vendors.
        CREATE POLICY not_for_vendors ON org.environment_obligations AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.environment_thresholds AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.environment_periods AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.environment_breaches AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.environment_documents AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        """;

    /// <summary>
    /// The version before knows no obligations, and would lose what was measured. So the way back stops while there is one.
    /// </summary>
    public const string EnvironmentDutiesDown =
        """
        ALTER TABLE org.environment_obligations NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.environment_obligations) THEN
                RAISE EXCEPTION 'There are environment obligations. The version before cannot keep them.';
            END IF;
        END $$;
        REVOKE INSERT, UPDATE (corrective_work_order_id, origin_work_order_id) ON org.findings FROM proteofm_worker;
        REVOKE SELECT (tenant_id, automatic_work, changed_by) ON org.finding_rules FROM proteofm_worker;
        REVOKE SELECT (created_at) ON org.work_types FROM proteofm_worker;
        """;

    /// <summary>
    /// A decision about live positions never changes, a session that is over never opens again, and a position is never
    /// rewritten. The worker finds what is due before it knows the organization. It cannot read where somebody was.
    /// </summary>
    public const string LiveLocation =
        """
        ALTER TABLE org.sharing_policies ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.sharing_policies FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.sharing_policies USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT ON org.sharing_policies TO proteofm_api;
        GRANT SELECT ON org.sharing_policies TO proteofm_worker;

        ALTER TABLE org.sharing_sessions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.sharing_sessions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.sharing_sessions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.sharing_sessions FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL);
        CREATE POLICY only_open_ones_change ON org.sharing_sessions AS RESTRICTIVE FOR UPDATE
            USING (ended_at IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (policy_number, consented_at, active_since, paused_at, ended_at, end_reason, keep_until),
            DELETE ON org.sharing_sessions TO proteofm_api;
        GRANT SELECT, UPDATE (ended_at, end_reason, keep_until), DELETE ON org.sharing_sessions TO proteofm_worker;

        ALTER TABLE org.sharing_points ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.sharing_points FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.sharing_points USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.sharing_points FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL);
        GRANT SELECT, INSERT, UPDATE (keep_until), DELETE ON org.sharing_points TO proteofm_api;
        GRANT SELECT (tenant_id, session_id, measured_at, keep_until), DELETE ON org.sharing_points TO proteofm_worker;

        ALTER TABLE org.sharing_looks ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.sharing_looks FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.sharing_looks USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        GRANT SELECT, INSERT, UPDATE (last_at, count), DELETE ON org.sharing_looks TO proteofm_api;
        GRANT SELECT (tenant_id, session_id), DELETE ON org.sharing_looks TO proteofm_worker;

        -- Sharing ends with the sign-in that started it. The key and the person of a sign-in stay closed to the worker.
        GRANT SELECT (tenant_id, id, last_seen_at, expires_at) ON identity.sessions TO proteofm_worker;

        -- Where the people of an organization are is not for its vendors.
        CREATE POLICY not_for_vendors ON org.sharing_policies AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.sharing_sessions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.sharing_points AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY not_for_vendors ON org.sharing_looks AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        """;

    /// <summary>
    /// Without the application nobody deletes positions when their time is over. So the way back stops while there is one.
    /// </summary>
    public const string LiveLocationDown =
        """
        ALTER TABLE org.sharing_sessions NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.sharing_sessions) THEN
                RAISE EXCEPTION 'There are shared positions. The version before cannot keep or delete them.';
            END IF;
        END $$;
        REVOKE SELECT (tenant_id, id, last_seen_at, expires_at) ON identity.sessions FROM proteofm_worker;
        """;

    /// <summary>
    /// The word of a person that they looked at a step is only added, and only while the inspection is open. A piece with a
    /// number comes back once. The worker makes no work from a template, so it reaches none of this.
    /// </summary>
    public const string WorkMaterials =
        """
        GRANT UPDATE (expected_cost, currency, document_id, vendor_id, requires_parts) ON org.work_order_templates
            TO proteofm_api;

        ALTER TABLE org.work_order_template_parts ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_order_template_parts FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_order_template_parts USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.work_order_template_parts AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (quantity, spare_quantity, needs_serial), DELETE ON org.work_order_template_parts
            TO proteofm_api;

        ALTER TABLE org.work_materials ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.work_materials FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.work_materials USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.work_materials AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT,
            UPDATE (expected_cost, currency, procedure_version_id, document_id, vendor_id, requires_parts)
            ON org.work_materials TO proteofm_api;

        ALTER TABLE org.serial_uses ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.serial_uses FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.serial_uses USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.serial_uses AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_while_out ON org.serial_uses AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (return_id IS NULL) WITH CHECK (true);
        GRANT SELECT, INSERT, UPDATE (return_id) ON org.serial_uses TO proteofm_api;

        ALTER TABLE org.inspection_reviews ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.inspection_reviews FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.inspection_reviews USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.inspection_reviews AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY only_while_open ON org.inspection_reviews AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (EXISTS (SELECT 1 FROM org.inspections i
                WHERE i.tenant_id = inspection_reviews.tenant_id AND i.id = inspection_reviews.inspection_id
                    AND i.status = 'Open'));
        GRANT SELECT, INSERT ON org.inspection_reviews TO proteofm_api;
        """;

    /// <summary>
    /// The version before knows no serial numbers, no confirmations and no materials, and it cannot read a procedure that asks
    /// for a confirmation. So the way back stops while there is one, before it takes anything away.
    /// </summary>
    public const string WorkMaterialsDown =
        """
        ALTER TABLE org.work_order_template_parts NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.work_materials NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.serial_uses NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.inspection_reviews NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.work_order_templates NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.part_needs NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.findings NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.time_entries NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.cost_entries NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.procedures NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.procedure_versions NO FORCE ROW LEVEL SECURITY;
        DO $$
        DECLARE
            marked CONSTANT jsonpath := '$.sections[*].fields[*] ? (exists(@.mustReview))';
        BEGIN
            IF EXISTS (SELECT 1 FROM org.work_order_template_parts) OR EXISTS (SELECT 1 FROM org.work_materials)
                OR EXISTS (SELECT 1 FROM org.work_order_templates WHERE requires_parts
                    OR num_nonnulls(expected_cost, document_id, vendor_id) > 0)
                OR EXISTS (SELECT 1 FROM org.part_needs WHERE spare_quantity > 0 OR needs_serial) THEN
                RAISE EXCEPTION 'There are materials of work. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.serial_uses)
                OR EXISTS (SELECT 1 FROM org.findings WHERE serial_number IS NOT NULL OR needs_service) THEN
                RAISE EXCEPTION 'There are serial numbers of parts. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.time_entries WHERE activity <> 'Work')
                OR EXISTS (SELECT 1 FROM org.cost_entries WHERE minutes IS NOT NULL AND kind <> 'Labour') THEN
                RAISE EXCEPTION 'There are kinds of time or costs of outside hours. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.inspection_reviews) OR EXISTS (SELECT 1 FROM org.procedures WHERE draft @? marked)
                OR EXISTS (SELECT 1 FROM org.procedure_versions WHERE definition @? marked) THEN
                RAISE EXCEPTION 'There are steps that ask for a confirmation. The version before cannot read them.';
            END IF;
        END $$;
        ALTER TABLE org.work_order_templates FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.part_needs FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.findings FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.time_entries FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.cost_entries FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.procedures FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.procedure_versions FORCE ROW LEVEL SECURITY;
        REVOKE UPDATE (expected_cost, currency, document_id, vendor_id, requires_parts) ON org.work_order_templates
            FROM proteofm_api;
        """;

    /// <summary>
    /// A dashboard and a planned report belong to one person. Others read a dashboard that its owner shares, and the service
    /// checks which right it is shared by. A delivery is seen by the person who planned it and by its recipient. Only the
    /// worker makes deliveries, and it finds what is due before it knows the organization.
    /// </summary>
    public const string Dashboards =
        """
        ALTER TABLE org.dashboards ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.dashboards FORCE ROW LEVEL SECURITY;
        CREATE POLICY own_rows ON org.dashboards TO proteofm_api
            USING (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id())
            WITH CHECK (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id());
        CREATE POLICY shared_rows ON org.dashboards FOR SELECT TO proteofm_api
            USING (tenant_id = platform.current_tenant_id() AND shared_with IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.dashboards AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (name, shared_with, cards, version), DELETE ON org.dashboards TO proteofm_api;

        ALTER TABLE org.report_schedules ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.report_schedules FORCE ROW LEVEL SECURITY;
        CREATE POLICY own_rows ON org.report_schedules TO proteofm_api
            USING (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id())
            WITH CHECK (tenant_id = platform.current_tenant_id() AND user_id = platform.current_user_id());
        CREATE POLICY tenant_rows ON org.report_schedules TO proteofm_worker
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.report_schedules FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_run_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.report_schedules AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (facility_id, name, report_id, filter, format, frequency, day, minute, recipient_ids,
            valid_until, state, next_run_at, version) ON org.report_schedules TO proteofm_api;
        GRANT SELECT, UPDATE (state, next_run_at) ON org.report_schedules TO proteofm_worker;

        ALTER TABLE org.report_runs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.report_runs FORCE ROW LEVEL SECURITY;
        CREATE POLICY own_rows ON org.report_runs TO proteofm_api
            USING (tenant_id = platform.current_tenant_id()
                AND (owner_id = platform.current_user_id() OR recipient_id = platform.current_user_id()))
            WITH CHECK (tenant_id = platform.current_tenant_id()
                AND (owner_id = platform.current_user_id() OR recipient_id = platform.current_user_id()));
        CREATE POLICY tenant_rows ON org.report_runs TO proteofm_worker
            USING (tenant_id = platform.current_tenant_id()) WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.report_runs FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_try_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.report_runs AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, UPDATE (state, next_try_at, downloaded_at, version) ON org.report_runs TO proteofm_api;
        GRANT SELECT, INSERT, UPDATE (state, attempts, last_error, next_try_at, sent_at, expires_at, version)
            ON org.report_runs TO proteofm_worker;
        """;

    /// <summary>People would lose what they put together, so the way back stops while there is something.</summary>
    public const string DashboardsDown =
        """
        ALTER TABLE org.dashboards NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.report_schedules NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.dashboards) OR EXISTS (SELECT 1 FROM org.report_schedules) THEN
                RAISE EXCEPTION 'There are dashboards or planned reports. The version before cannot keep them.';
            END IF;
        END $$;
        """;

    /// <summary>
    /// The plans of a year and the systems that keep stock outside. The numbers of a version change only while it is a draft,
    /// so what somebody approved stays what it was (ADR-0075).
    /// </summary>
    public const string Budgets =
        """
        ALTER TABLE org.annual_budgets ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.annual_budgets FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.annual_budgets USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.annual_budgets AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (version) ON org.annual_budgets TO proteofm_api;

        ALTER TABLE org.annual_budget_versions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.annual_budget_versions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.annual_budget_versions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.annual_budget_versions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (state, reason, approved_by, approved_at, replaced_at) ON org.annual_budget_versions
            TO proteofm_api;

        ALTER TABLE org.annual_budget_lines ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.annual_budget_lines FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.annual_budget_lines USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.annual_budget_lines AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, DELETE ON org.annual_budget_lines TO proteofm_api;

        ALTER TABLE org.stock_sources ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.stock_sources FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.stock_sources USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.stock_sources AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (last_reconciled_at, version), DELETE ON org.stock_sources TO proteofm_api;

        CREATE FUNCTION org.check_annual_budget_version() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW.state <> 'Draft' THEN
                    RAISE EXCEPTION 'A version of a budget begins as a draft.' USING ERRCODE = 'check_violation';
                END IF;
                RETURN NEW;
            END IF;
            IF TG_OP = 'DELETE' THEN
                IF OLD.state <> 'Draft' THEN
                    RAISE EXCEPTION 'An approved version of a budget stays.' USING ERRCODE = 'check_violation';
                END IF;
                RETURN OLD;
            END IF;
            IF (OLD.state = 'Draft' AND NEW.state NOT IN ('Draft', 'Approved'))
                OR (OLD.state <> 'Draft' AND (OLD.state <> 'Approved' OR NEW.state <> 'Replaced'
                    OR (NEW.tenant_id, NEW.budget_id, NEW.number, NEW.reason, NEW.approved_by, NEW.approved_at)
                        IS DISTINCT FROM
                        (OLD.tenant_id, OLD.budget_id, OLD.number, OLD.reason, OLD.approved_by, OLD.approved_at))) THEN
                RAISE EXCEPTION 'An approved version of a budget is only replaced.' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER tr_annual_budget_versions_state BEFORE INSERT OR UPDATE OR DELETE ON org.annual_budget_versions
            FOR EACH ROW EXECUTE FUNCTION org.check_annual_budget_version();

        CREATE FUNCTION org.check_annual_budget_line() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            line org.annual_budget_lines;
            present text;
        BEGIN
            IF TG_OP = 'UPDATE' THEN
                RAISE EXCEPTION 'A line of a budget is written again and never changed.' USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP = 'DELETE' THEN
                line := OLD;
            ELSE
                line := NEW;
            END IF;
            SELECT version.state INTO present FROM org.annual_budget_versions version
                WHERE version.tenant_id = line.tenant_id AND version.budget_id = line.budget_id
                    AND version.number = line.version_number
                FOR SHARE;
            IF present <> 'Draft' THEN
                RAISE EXCEPTION 'The lines of an approved version of a budget stay.' USING ERRCODE = 'check_violation';
            END IF;
            RETURN line;
        END $$;
        CREATE TRIGGER tr_annual_budget_lines_state BEFORE INSERT OR UPDATE OR DELETE ON org.annual_budget_lines
            FOR EACH ROW EXECUTE FUNCTION org.check_annual_budget_line();
        """;

    /// <summary>The version before knows neither. It would count imported stock as its own, so the way back stops.</summary>
    public const string BudgetsDown =
        """
        ALTER TABLE org.annual_budgets NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.annual_budget_versions NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.annual_budget_lines NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.stock_sources NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.annual_budgets) OR EXISTS (SELECT 1 FROM org.annual_budget_versions)
                OR EXISTS (SELECT 1 FROM org.annual_budget_lines) THEN
                RAISE EXCEPTION 'There are budgets of a year. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.stock_sources) THEN
                RAISE EXCEPTION 'There is stock that another system keeps. The version before cannot keep that apart.';
            END IF;
        END $$;
        DROP TRIGGER tr_annual_budget_lines_state ON org.annual_budget_lines;
        DROP TRIGGER tr_annual_budget_versions_state ON org.annual_budget_versions;
        DROP FUNCTION org.check_annual_budget_line();
        DROP FUNCTION org.check_annual_budget_version();
        """;

    /// <summary>
    /// An outside system shows its key before the organization is known, so its connection is found by the hash of the key. The
    /// worker only sends messages and deletes readings of datasets that are over. It cannot read what stands in them.
    /// </summary>
    public const string Integrations =
        """
        ALTER TABLE org.connectors ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.connectors FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.connectors USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY connector_by_key ON org.connectors FOR SELECT TO proteofm_api
            USING (key_hash = decode(nullif(current_setting('app.integration_key_hash', true), ''), 'hex'));
        CREATE POLICY not_for_vendors ON org.connectors AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (key_hash, valid_until, revoked_at, webhook_address, webhook_secret, webhook_events, version)
            ON org.connectors TO proteofm_api;
        GRANT SELECT ON org.connectors TO proteofm_worker;

        ALTER TABLE org.inbox_events ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.inbox_events FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.inbox_events USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.inbox_events AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (state, attempts, last_error, error_fields, applied_at, purchase_order_id,
            purchase_order_version, version) ON org.inbox_events TO proteofm_api;

        ALTER TABLE org.deliveries ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.deliveries FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.deliveries USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.deliveries FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_try_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.deliveries AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (state, next_try_at, version) ON org.deliveries TO proteofm_api;
        GRANT SELECT, UPDATE (state, attempts, next_try_at, last_error, answer_status, answer, sent_at, version)
            ON org.deliveries TO proteofm_worker;

        ALTER TABLE org.quick_parts ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.quick_parts FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.quick_parts USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.quick_parts AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (stock_quantity, stock_at), DELETE ON org.quick_parts TO proteofm_api;

        ALTER TABLE org.sku_reviews ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.sku_reviews FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.sku_reviews USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.sku_reviews AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (sku, name, reason, state, part_id, confirmed_sku, seen_at, decided_by, decided_at,
            version) ON org.sku_reviews TO proteofm_api;

        ALTER TABLE org.dataset_snapshots ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.dataset_snapshots FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.dataset_snapshots USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.dataset_snapshots FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.dataset_snapshots AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, DELETE ON org.dataset_snapshots TO proteofm_api;
        GRANT SELECT (tenant_id, id, expires_at), DELETE ON org.dataset_snapshots TO proteofm_worker;
        """;

    /// <summary>Outside systems would lose their access and their history, so the way back stops while there is a connection.</summary>
    public const string IntegrationsDown =
        """
        ALTER TABLE org.connectors NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.connectors) THEN
                RAISE EXCEPTION 'There are connections of outside systems. The version before cannot keep them.';
            END IF;
        END $$;
        """;

    /// <summary>The owner may change the language. The worker copies it into each run, and nobody changes it there.</summary>
    public const string ReportLanguage = "GRANT UPDATE (language) ON org.report_schedules TO proteofm_api;";

    /// <summary>
    /// The channels of sensors, which of them counts, their samples and the sums that outlive the samples. Nobody changes a
    /// stored value. The worker sums and deletes old ones, and reads for that when a counter began again.
    /// </summary>
    public const string Sensors =
        """
        ALTER TABLE org.channels ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.channels FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.channels USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.channels FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.channels AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (name, expected_seconds, is_submeter, is_active, version)
            ON org.channels TO proteofm_api;
        GRANT SELECT ON org.channels TO proteofm_worker;

        ALTER TABLE org.channel_choices ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.channel_choices FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.channel_choices USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.channel_choices AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.channel_choices TO proteofm_api;

        ALTER TABLE org.samples ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.samples FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.samples USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.samples FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.samples AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.samples TO proteofm_api;
        GRANT SELECT, DELETE ON org.samples TO proteofm_worker;

        ALTER TABLE org.sample_sums ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.sample_sums FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.sample_sums USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.sample_sums FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.sample_sums AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT ON org.sample_sums TO proteofm_api;
        GRANT SELECT, INSERT, DELETE ON org.sample_sums TO proteofm_worker;

        GRANT SELECT (id, tenant_id, meter_id, kind, epoch, value, observed_at, corrects_id)
            ON org.meter_readings TO proteofm_worker;
        """;

    /// <summary>The values that sensors have sent exist nowhere else, so the way back stops while there is a channel.</summary>
    public const string SensorsDown =
        """
        ALTER TABLE org.channels NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.channels) THEN
                RAISE EXCEPTION 'There are channels of sensors. The version before cannot keep them.';
            END IF;
        END $$;

        REVOKE SELECT (id, tenant_id, meter_id, kind, epoch, value, observed_at, corrects_id)
            ON org.meter_readings FROM proteofm_worker;
        """;

    /// <summary>
    /// The codes of machines, which asset a machine is, their alarms and messages. A message never changes: only the note of
    /// the person who looked at it is added. An alarm never changes its downtime or its work.
    /// </summary>
    public const string MachineEvents =
        """
        ALTER TABLE org.machine_codes ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.machine_codes FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.machine_codes USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.machine_codes AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (meaning, is_downtime, work_type_id, category_id, priority, changed_by, version)
            ON org.machine_codes TO proteofm_api;

        ALTER TABLE org.machine_devices ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.machine_devices FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.machine_devices USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.machine_devices AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (is_active, version)
            ON org.machine_devices TO proteofm_api;

        ALTER TABLE org.machine_alarms ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.machine_alarms FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.machine_alarms USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.machine_alarms AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (ended_at, ended_by, end_reason, version)
            ON org.machine_alarms TO proteofm_api;

        ALTER TABLE org.machine_events ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.machine_events FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.machine_events USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.machine_events AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (reviewed_by, reviewed_at, review_note, version)
            ON org.machine_events TO proteofm_api;
        """;

    /// <summary>What machines told and what people decided about their codes exist nowhere else, so the way back stops.</summary>
    public const string MachineEventsDown =
        """
        ALTER TABLE org.machine_codes NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.machine_devices NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.machine_codes) OR EXISTS (SELECT 1 FROM org.machine_devices) THEN
                RAISE EXCEPTION 'There are codes or machines of outside systems. The version before cannot keep them.';
            END IF;
        END $$;
        """;

    /// <summary>
    /// The worker sends a recording or the words of a suggestion to a server, and writes only what came back. Before that it
    /// looks whether the work behind a finding or an alarm is sensitive. It never decides:
    /// a decision is written once by a person and nobody changes it. A person of a vendor has nothing of this.
    /// </summary>
    public const string Suggestions =
        """
        ALTER TABLE org.assistance_settings ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.assistance_settings FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.assistance_settings USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.assistance_settings AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (transcribes, transcription_address, transcription_key, drafts, drafting_address,
            drafting_key, sends_sensitive, version) ON org.assistance_settings TO proteofm_api;
        GRANT SELECT ON org.assistance_settings TO proteofm_worker;

        ALTER TABLE org.transcripts ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.transcripts FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.transcripts USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.transcripts AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY worker_due ON org.transcripts FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND work_order_id IS NULL);
        GRANT SELECT, INSERT, DELETE, UPDATE (text, work_order_id, version) ON org.transcripts TO proteofm_api;
        GRANT SELECT, DELETE, UPDATE (state, machine_text, text, file_id, version) ON org.transcripts TO proteofm_worker;

        ALTER TABLE org.suggestions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.suggestions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.suggestions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.suggestions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY new_ones_are_open ON org.suggestions AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (state = 'Open');
        GRANT SELECT, INSERT, UPDATE (state, fields, category_id, work_type_id, is_asset_decided, version)
            ON org.suggestions TO proteofm_api;
        GRANT SELECT, UPDATE (draft, fields, category_id, work_type_id, cited_grounds, file_id, version)
            ON org.suggestions TO proteofm_worker;

        ALTER TABLE org.suggestion_decisions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.suggestion_decisions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.suggestion_decisions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.suggestion_decisions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.suggestion_decisions TO proteofm_api;

        DROP POLICY only_answer_files_change ON org.files;
        CREATE POLICY only_answer_files_change ON org.files AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (purpose IN ('Answer', 'MessageDraft', 'Suggestion'))
            WITH CHECK (purpose IN ('Request', 'Message', 'Suggestion'));
        GRANT SELECT (published_at) ON org.procedure_versions TO proteofm_worker;

        GRANT SELECT (id) ON org.inspections TO proteofm_worker;
        GRANT SELECT (tenant_id, id, reading_id) ON org.measurement_alarms TO proteofm_worker;
        GRANT SELECT (work_order_id) ON org.meter_readings TO proteofm_worker;
        GRANT SELECT (tenant_id, program_id, location_id, work_order_id, closed_at) ON org.cleaning_follow_ups TO proteofm_worker;
        """;

    /// <summary>
    /// The version before knows no recording and no suggestion, so the way back stops while there is one, before it takes
    /// anything away.
    /// </summary>
    public const string SuggestionsDown =
        """
        ALTER TABLE org.transcripts NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.suggestions NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.transcripts) OR EXISTS (SELECT 1 FROM org.suggestions) THEN
                RAISE EXCEPTION 'There are recordings or suggestions. The version before cannot keep them.';
            END IF;
        END $$;
        REVOKE SELECT (published_at) ON org.procedure_versions FROM proteofm_worker;
        REVOKE SELECT (id) ON org.inspections FROM proteofm_worker;
        REVOKE SELECT (tenant_id, id, reading_id) ON org.measurement_alarms FROM proteofm_worker;
        REVOKE SELECT (work_order_id) ON org.meter_readings FROM proteofm_worker;
        REVOKE SELECT (tenant_id, program_id, location_id, work_order_id, closed_at) ON org.cleaning_follow_ups FROM proteofm_worker;
        DROP POLICY only_answer_files_change ON org.files;
        CREATE POLICY only_answer_files_change ON org.files AS RESTRICTIVE FOR UPDATE TO proteofm_api
            USING (purpose IN ('Answer', 'MessageDraft')) WITH CHECK (purpose IN ('Request', 'Message'));
        """;

    /// <summary>
    /// The worker books the lines of a ledger and finds the ones that are due again. It also reads what an outside system says
    /// about the days and the certificates of a person, because it assigns work. A line that is sent stays.
    /// Entries of the inbox about people can go, because nothing of a person may stay behind. All others stay.
    /// </summary>
    public const string LedgerAndPeople =
        """
        ALTER TABLE org.ledger_lines ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.ledger_lines FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.ledger_lines USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.ledger_lines FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND next_try_at IS NOT NULL);
        CREATE POLICY not_for_vendors ON org.ledger_lines AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (connector_id, cost_centre, state, problem, next_try_at, sent_by, version)
            ON org.ledger_lines TO proteofm_api;
        GRANT SELECT, UPDATE (state, problem, attempts, next_try_at, acceptance_number, answered_at, version)
            ON org.ledger_lines TO proteofm_worker;

        ALTER TABLE org.outside_people ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.outside_people FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.outside_people USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.outside_people AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, DELETE ON org.outside_people TO proteofm_api;

        ALTER TABLE org.outside_availabilities ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.outside_availabilities FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.outside_availabilities USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.outside_availabilities AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (starts_at, ends_at, state, review, conflict, decided_by, decided_at, received_at, version),
            DELETE ON org.outside_availabilities TO proteofm_api;
        GRANT SELECT ON org.outside_availabilities TO proteofm_worker;

        ALTER TABLE org.outside_certificates ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.outside_certificates FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.outside_certificates USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.outside_certificates AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (skill_id, valid_from, valid_until, is_withdrawn, review, conflict, decided_by, decided_at,
            received_at, version), DELETE ON org.outside_certificates TO proteofm_api;
        GRANT SELECT ON org.outside_certificates TO proteofm_worker;

        CREATE POLICY only_people_go ON org.inbox_events AS RESTRICTIVE FOR DELETE TO proteofm_api
            USING (kind IN ('Availability', 'Certificate'));
        GRANT DELETE ON org.inbox_events TO proteofm_api;
        """;

    /// <summary>
    /// Without the numbers of the ledger a cost could be booked a second time, and without the people an absence would be
    /// forgotten. The version before also cannot read the new kinds of entries and scopes. So the way back stops while there is
    /// one of them.
    /// </summary>
    public const string LedgerAndPeopleDown =
        """
        ALTER TABLE org.ledger_lines NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.outside_people NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.inbox_events NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.connectors NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.ledger_lines) THEN
                RAISE EXCEPTION 'There are costs in an outside ledger. The version before cannot keep their numbers.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.outside_people) THEN
                RAISE EXCEPTION 'There are people from an outside system. The version before cannot keep them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.inbox_events WHERE kind IN ('Availability', 'Certificate')) THEN
                RAISE EXCEPTION 'There are entries about people in the inbox. The version before cannot read them.';
            END IF;
            IF EXISTS (SELECT 1 FROM org.connectors WHERE scopes && ARRAY['BookCosts', 'SendPeople']) THEN
                RAISE EXCEPTION 'There are connections for costs or people. The version before cannot read them.';
            END IF;
        END $$;
        ALTER TABLE org.inbox_events FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.connectors FORCE ROW LEVEL SECURITY;
        REVOKE DELETE ON org.inbox_events FROM proteofm_api;
        DROP POLICY only_people_go ON org.inbox_events;
        """;

    /// <summary>
    /// The runs that explain data (ADR-0085). A run begins open and without an answer. The worker writes the answer and removes
    /// what nobody accepted, and the application changes only the text and the decision.
    /// </summary>
    public const string Insights =
        """
        ALTER TABLE org.analysis_runs ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.analysis_runs FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.analysis_runs USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.analysis_runs AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        CREATE POLICY new_ones_are_open ON org.analysis_runs AS RESTRICTIVE FOR INSERT TO proteofm_api
            WITH CHECK (decision = 'Open' AND state = 'Waiting');
        CREATE POLICY worker_due ON org.analysis_runs FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND decision <> 'Accepted');
        GRANT SELECT, INSERT, DELETE, UPDATE (text, decision, reason, decided_by, decided_at, version)
            ON org.analysis_runs TO proteofm_api;
        GRANT SELECT, DELETE, UPDATE (state, refusal, model, explanations, text, version)
            ON org.analysis_runs TO proteofm_worker;
        GRANT UPDATE (explains) ON org.assistance_settings TO proteofm_api;
        """;

    /// <summary>The way back. An accepted run is a note of a person, so it is never thrown away silently.</summary>
    public const string InsightsDown =
        """
        ALTER TABLE org.analysis_runs NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.analysis_runs) THEN
                RAISE EXCEPTION 'There are explanations of data. The version before cannot keep them.';
            END IF;
        END $$;
        """;

    /// <summary>
    /// Observations of risks, proposals of intervals, analyses of failures and production records. The worker finds the
    /// observations and reads only the times of the downtimes. A decided proposal and a history are never deleted.
    /// </summary>
    public const string Reliability =
        """
        ALTER TABLE org.asset_risks ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.asset_risks FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.asset_risks USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.asset_risks AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT ON org.asset_risks TO proteofm_api;
        GRANT SELECT, INSERT, UPDATE (method, method_version, confidence, reason, horizon_days, action, factors, sources,
            counts_work, checked_at, ended_at, version) ON org.asset_risks TO proteofm_worker;

        ALTER TABLE org.asset_risk_checks ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.asset_risk_checks FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.asset_risk_checks USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.asset_risk_checks FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.asset_risk_checks AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (checked_at) ON org.asset_risk_checks TO proteofm_worker;

        ALTER TABLE org.interval_proposals ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.interval_proposals FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.interval_proposals USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.interval_proposals AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (state, decision_reason, decided_by, decided_at, version) ON org.interval_proposals TO proteofm_api;

        ALTER TABLE org.failure_analyses ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.failure_analyses FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.failure_analyses USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.failure_analyses AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (effect, cause, control, severity, occurrence, detection, is_active, version)
            ON org.failure_analyses TO proteofm_api;

        ALTER TABLE org.failure_analysis_changes ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.failure_analysis_changes FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.failure_analysis_changes USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.failure_analysis_changes AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.failure_analysis_changes TO proteofm_api;

        ALTER TABLE org.production_records ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.production_records FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.production_records USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.production_records AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (withdrawn_at, withdrawn_by, withdrawal_reason, version)
            ON org.production_records TO proteofm_api;

        CREATE POLICY worker_due ON org.assets FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL AND is_active AND sample_set_id IS NULL);
        GRANT SELECT (tenant_id, id, asset_id, is_planned, started_at, recorded_at, work_order_id)
            ON org.downtimes TO proteofm_worker;
        GRANT SELECT (tenant_id, downtime_id, corrected_at, is_planned, started_at)
            ON org.downtime_corrections TO proteofm_worker;
        """;

    /// <summary>
    /// Observations are found again, but decisions, analyses and entered amounts exist nowhere else. So the way back stops
    /// while there are some.
    /// </summary>
    public const string ReliabilityDown =
        """
        ALTER TABLE org.interval_proposals NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.failure_analyses NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.production_records NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.interval_proposals) OR EXISTS (SELECT 1 FROM org.failure_analyses)
                OR EXISTS (SELECT 1 FROM org.production_records) THEN
                RAISE EXCEPTION 'There are proposals, analyses of failures or production records. The version before cannot keep them.';
            END IF;
        END $$;

        DROP POLICY worker_due ON org.assets;
        REVOKE SELECT (tenant_id, id, asset_id, is_planned, started_at, recorded_at, work_order_id)
            ON org.downtimes FROM proteofm_worker;
        REVOKE SELECT (tenant_id, downtime_id, corrected_at, is_planned, started_at)
            ON org.downtime_corrections FROM proteofm_worker;
        """;

    /// <summary>
    /// Nobody deletes a manual, and its words and its days of validity stay as they were entered: only an earlier end, the
    /// file, the next edition and a withdrawal are written later. The worker writes the steps that came back, and a person
    /// copies them. The page and the quote of a copied step never change. A person of a vendor has nothing of this.
    /// The worker also takes back a decision about the asset when a picture shows another one than the report names.
    /// </summary>
    public const string Manuals =
        """
        ALTER TABLE org.manuals ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.manuals FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.manuals USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.manuals AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (ends_on, file_id, replaced_by_id, withdrawn_at, withdrawal_reason, version)
            ON org.manuals TO proteofm_api;
        GRANT SELECT, UPDATE (file_id) ON org.manuals TO proteofm_worker;

        ALTER TABLE org.manual_suggestions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.manual_suggestions FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.manual_suggestions USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.manual_suggestions AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (procedure_id, copied_at, version) ON org.manual_suggestions TO proteofm_api;
        GRANT SELECT, UPDATE (state, steps, version) ON org.manual_suggestions TO proteofm_worker;

        ALTER TABLE org.procedure_sources ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.procedure_sources FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.procedure_sources USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.procedure_sources AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT, UPDATE (reviewed_at, reviewed_by) ON org.procedure_sources TO proteofm_api;

        GRANT UPDATE (suggests_steps) ON org.assistance_settings TO proteofm_api;
        GRANT UPDATE (is_asset_decided) ON org.suggestions TO proteofm_worker;
        """;

    /// <summary>
    /// Without the manuals nobody could say where a step comes from, or that its manual was withdrawn. So the way back stops
    /// while there is one, before it takes anything away. Every suggestion and every source belongs to a manual.
    /// </summary>
    public const string ManualsDown =
        """
        ALTER TABLE org.manuals NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.manuals) THEN
                RAISE EXCEPTION 'There are manuals. The version before cannot keep them.';
            END IF;
        END $$;
        REVOKE UPDATE (is_asset_decided) ON org.suggestions FROM proteofm_worker;
        """;

    /// <summary>
    /// A sensor is at one machine at a time. The worker opens and ends the events of a connection, and the application only
    /// reads them. A run of the comparison is only added.
    /// </summary>
    public const string ConditionPilot =
        """
        ALTER TABLE org.channels ADD CONSTRAINT ex_channels_sensor
            EXCLUDE USING gist (tenant_id WITH =, source_system WITH =, key WITH =,
                tstzrange(installed_at, removed_at) WITH &&)
            WHERE (key IS NOT NULL);
        GRANT UPDATE (removed_at, removed_by, removal_reason, deactivated_at, reactivated_at) ON org.channels TO proteofm_api;

        ALTER TABLE org.channel_outages ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.channel_outages FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.channel_outages USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY worker_due ON org.channel_outages FOR SELECT TO proteofm_worker
            USING (platform.current_tenant_id() IS NULL);
        CREATE POLICY not_for_vendors ON org.channel_outages AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT ON org.channel_outages TO proteofm_api;
        GRANT SELECT, INSERT, UPDATE (ended_at, next_sample_at) ON org.channel_outages TO proteofm_worker;

        ALTER TABLE org.condition_pilots ENABLE ROW LEVEL SECURITY;
        ALTER TABLE org.condition_pilots FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_rows ON org.condition_pilots USING (tenant_id = platform.current_tenant_id())
            WITH CHECK (tenant_id = platform.current_tenant_id());
        CREATE POLICY not_for_vendors ON org.condition_pilots AS RESTRICTIVE TO proteofm_api
            USING ((SELECT platform.current_vendor_id()) IS NULL) WITH CHECK ((SELECT platform.current_vendor_id()) IS NULL);
        GRANT SELECT, INSERT ON org.condition_pilots TO proteofm_api;
        """;

    /// <summary>
    /// The version before would take the values of a sensor for the machine that it left, and it has no place for a run. So
    /// the way back stops while there are some.
    /// </summary>
    public const string ConditionPilotDown =
        """
        ALTER TABLE org.condition_pilots NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.channels NO FORCE ROW LEVEL SECURITY;
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM org.condition_pilots) OR EXISTS (SELECT 1 FROM org.channels WHERE removed_at IS NOT NULL) THEN
                RAISE EXCEPTION 'There are runs of the comparison or sensors that left a machine. The version before cannot keep them.';
            END IF;
        END $$;
        ALTER TABLE org.channels FORCE ROW LEVEL SECURITY;
        ALTER TABLE org.channels DROP CONSTRAINT ex_channels_sensor;
        """;
}
