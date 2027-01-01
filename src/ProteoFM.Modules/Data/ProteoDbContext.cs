using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Automation;
using ProteoFM.Modules.Compliance;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Identity.Joining;
using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Importing;
using ProteoFM.Modules.LocationSharing;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Manuals;
using ProteoFM.Modules.Machines;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Measurements;
using ProteoFM.Modules.Messaging;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Onboarding;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.Quality;
using ProteoFM.Modules.Reliability;
using ProteoFM.Modules.Reports;
using ProteoFM.Modules.Security;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.Telemetry;
using ProteoFM.Modules.Translations;
using ProteoFM.Modules.Trials;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;
using ProteoFM.Modules.Workforce;
using ProteoFM.Modules.WorkOrders.Guests;

namespace ProteoFM.Modules.Data;

public sealed class ProteoDbContext(DbContextOptions<ProteoDbContext> options, TenantContext tenant)
    : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Facility> Facilities => Set<Facility>();

    public DbSet<Location> Locations => Set<Location>();

    public DbSet<LocationNode> LocationNodes => Set<LocationNode>();

    public DbSet<Department> Departments => Set<Department>();

    public DbSet<DepartmentMember> DepartmentMembers => Set<DepartmentMember>();

    public DbSet<Team> Teams => Set<Team>();

    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();

    public DbSet<Asset> Assets => Set<Asset>();

    public DbSet<AssetCategory> AssetCategories => Set<AssetCategory>();

    public DbSet<RequestCategory> RequestCategories => Set<RequestCategory>();

    public DbSet<RequestCategoryTeam> RequestCategoryTeams => Set<RequestCategoryTeam>();

    public DbSet<RequestDefinition> RequestDefinitions => Set<RequestDefinition>();

    public DbSet<RequestDefinitionVersion> RequestDefinitionVersions => Set<RequestDefinitionVersion>();

    public DbSet<RequestAnswerSet> RequestAnswerSets => Set<RequestAnswerSet>();

    public DbSet<RequestRouting> RequestRoutings => Set<RequestRouting>();

    public DbSet<RequestRoutingRuleVersion> RequestRoutingRuleVersions => Set<RequestRoutingRuleVersion>();

    public DbSet<RequestRoute> RequestRoutes => Set<RequestRoute>();

    public DbSet<RequestApprovalStep> RequestApprovalSteps => Set<RequestApprovalStep>();

    public DbSet<GuestLink> GuestLinks => Set<GuestLink>();

    public DbSet<GuestRequest> GuestRequests => Set<GuestRequest>();

    public DbSet<WorkCalendar> WorkCalendars => Set<WorkCalendar>();

    public DbSet<SlaPolicy> SlaPolicies => Set<SlaPolicy>();

    public DbSet<EscalationRuleSet> EscalationRuleSets => Set<EscalationRuleSet>();

    public DbSet<Escalation> Escalations => Set<Escalation>();

    public DbSet<SlaPeriod> SlaPeriods => Set<SlaPeriod>();

    public DbSet<ClosureCode> ClosureCodes => Set<ClosureCode>();

    public DbSet<FailureMode> FailureModes => Set<FailureMode>();

    public DbSet<Downtime> Downtimes => Set<Downtime>();

    public DbSet<DowntimeCorrection> DowntimeCorrections => Set<DowntimeCorrection>();

    public DbSet<WorkType> WorkTypes => Set<WorkType>();

    public DbSet<WorkTypeGrant> WorkTypeGrants => Set<WorkTypeGrant>();

    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();

    public DbSet<SavedFilter> SavedFilters => Set<SavedFilter>();

    public DbSet<WorkOrderTemplate> WorkOrderTemplates => Set<WorkOrderTemplate>();

    public DbSet<TemplateFollowUp> TemplateFollowUps => Set<TemplateFollowUp>();

    public DbSet<TemplatePart> TemplateParts => Set<TemplatePart>();

    public DbSet<WorkMaterials> WorkMaterials => Set<WorkMaterials>();

    public DbSet<Procedure> Procedures => Set<Procedure>();

    public DbSet<PublishedProcedure> PublishedProcedures => Set<PublishedProcedure>();

    public DbSet<ProcedureFile> ProcedureFiles => Set<ProcedureFile>();

    public DbSet<PublishedProcedureFile> PublishedProcedureFiles => Set<PublishedProcedureFile>();

    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();

    public DbSet<Recurrence> Recurrences => Set<Recurrence>();

    public DbSet<MaintenancePlan> MaintenancePlans => Set<MaintenancePlan>();

    public DbSet<MaintenancePlanRevision> MaintenancePlanRevisions => Set<MaintenancePlanRevision>();

    public DbSet<MaintenanceOccurrence> MaintenanceOccurrences => Set<MaintenanceOccurrence>();

    public DbSet<MaintenanceMove> MaintenanceMoves => Set<MaintenanceMove>();

    public DbSet<Meter> Meters => Set<Meter>();

    public DbSet<MeterReading> MeterReadings => Set<MeterReading>();

    public DbSet<MeterRule> MeterRules => Set<MeterRule>();

    public DbSet<MeterCrossing> MeterCrossings => Set<MeterCrossing>();

    public DbSet<MeterReadingTask> MeterReadingTasks => Set<MeterReadingTask>();

    public DbSet<Shift> Shifts => Set<Shift>();

    public DbSet<ShiftMember> ShiftMembers => Set<ShiftMember>();

    public DbSet<Absence> Absences => Set<Absence>();

    public DbSet<Skill> Skills => Set<Skill>();

    public DbSet<WorkforceProfile> WorkforceProfiles => Set<WorkforceProfile>();

    public DbSet<Qualification> Qualifications => Set<Qualification>();

    public DbSet<ServiceZone> ServiceZones => Set<ServiceZone>();

    public DbSet<ServiceZonePlace> ServiceZonePlaces => Set<ServiceZonePlace>();

    public DbSet<ServiceZoneMember> ServiceZoneMembers => Set<ServiceZoneMember>();

    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();

    public DbSet<Booking> Bookings => Set<Booking>();

    public DbSet<ShiftHandover> ShiftHandovers => Set<ShiftHandover>();

    public DbSet<WorkSupportRequest> WorkSupportRequests => Set<WorkSupportRequest>();

    public DbSet<AssignmentPolicy> AssignmentPolicies => Set<AssignmentPolicy>();

    public DbSet<AssignmentCheck> AssignmentChecks => Set<AssignmentCheck>();

    public DbSet<ServiceCall> ServiceCalls => Set<ServiceCall>();

    public DbSet<Visit> Visits => Set<Visit>();

    public DbSet<VisitPosition> VisitPositions => Set<VisitPosition>();
    public DbSet<MeasurementDefinition> MeasurementDefinitions => Set<MeasurementDefinition>();

    public DbSet<MeasurementLimit> MeasurementLimits => Set<MeasurementLimit>();

    public DbSet<MeasurementAlarm> MeasurementAlarms => Set<MeasurementAlarm>();

    public DbSet<MeasurementReview> MeasurementReviews => Set<MeasurementReview>();

    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();

    public DbSet<Inspection> Inspections => Set<Inspection>();

    public DbSet<InspectionAnswer> InspectionAnswers => Set<InspectionAnswer>();

    public DbSet<InspectionReview> InspectionReviews => Set<InspectionReview>();

    public DbSet<InspectionEvidence> InspectionEvidence => Set<InspectionEvidence>();

    public DbSet<FieldRuleSet> FieldRuleSets => Set<FieldRuleSet>();

    public DbSet<FieldRuleVersion> FieldRuleVersions => Set<FieldRuleVersion>();

    public DbSet<FieldProof> FieldProofs => Set<FieldProof>();

    public DbSet<PlaceCenter> PlaceCenters => Set<PlaceCenter>();

    public DbSet<PlaceCheck> PlaceChecks => Set<PlaceCheck>();

    public DbSet<FieldRuleRelease> FieldRuleReleases => Set<FieldRuleRelease>();

    public DbSet<ThresholdFollowUp> ThresholdFollowUps => Set<ThresholdFollowUp>();

    public DbSet<InspectionProgram> InspectionPrograms => Set<InspectionProgram>();

    public DbSet<InspectionProgramCheckpoint> InspectionProgramCheckpoints => Set<InspectionProgramCheckpoint>();

    public DbSet<InspectionRound> InspectionRounds => Set<InspectionRound>();

    public DbSet<InspectionRoundCheckpoint> InspectionRoundCheckpoints => Set<InspectionRoundCheckpoint>();

    public DbSet<Finding> Findings => Set<Finding>();

    public DbSet<FindingCorrection> FindingCorrections => Set<FindingCorrection>();

    public DbSet<FindingVerification> FindingVerifications => Set<FindingVerification>();

    public DbSet<FindingRule> FindingRules => Set<FindingRule>();

    public DbSet<ResultLink> ResultLinks => Set<ResultLink>();

    public DbSet<ResultLinkOpening> ResultLinkOpenings => Set<ResultLinkOpening>();

    public DbSet<HoldRule> HoldRules => Set<HoldRule>();

    public DbSet<QualityHold> QualityHolds => Set<QualityHold>();

    public DbSet<QualityHoldIsolation> QualityHoldIsolations => Set<QualityHoldIsolation>();

    public DbSet<QualityHoldDecision> QualityHoldDecisions => Set<QualityHoldDecision>();

    public DbSet<ControlPlan> ControlPlans => Set<ControlPlan>();

    public DbSet<ControlRecord> ControlRecords => Set<ControlRecord>();

    public DbSet<Certificate> Certificates => Set<Certificate>();

    public DbSet<CertificateVersion> CertificateVersions => Set<CertificateVersion>();

    public DbSet<Calibration> Calibrations => Set<Calibration>();

    public DbSet<LastControl> LastControls => Set<LastControl>();

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<ConversationMessage> ConversationMessages => Set<ConversationMessage>();

    public DbSet<ConversationReceipt> ConversationReceipts => Set<ConversationReceipt>();

    public DbSet<PersonPresence> Presences => Set<PersonPresence>();

    public DbSet<CleaningProgram> CleaningPrograms => Set<CleaningProgram>();

    public DbSet<CleaningRound> CleaningRounds => Set<CleaningRound>();

    public DbSet<CleaningConfirmation> CleaningConfirmations => Set<CleaningConfirmation>();

    public DbSet<CleaningCheck> CleaningChecks => Set<CleaningCheck>();

    public DbSet<CleaningFollowUp> CleaningFollowUps => Set<CleaningFollowUp>();

    public DbSet<PatrolProgram> PatrolPrograms => Set<PatrolProgram>();

    public DbSet<PatrolRound> PatrolRounds => Set<PatrolRound>();

    public DbSet<PatrolVisit> PatrolVisits => Set<PatrolVisit>();

    public DbSet<PatrolMiss> PatrolMisses => Set<PatrolMiss>();

    public DbSet<SecurityIncident> SecurityIncidents => Set<SecurityIncident>();

    public DbSet<SecurityIncidentEntry> SecurityIncidentEntries => Set<SecurityIncidentEntry>();

    public DbSet<SecurityIncidentFile> SecurityIncidentFiles => Set<SecurityIncidentFile>();

    public DbSet<SecurityIncidentNotice> SecurityIncidentNotices => Set<SecurityIncidentNotice>();

    public DbSet<SecurityHandover> SecurityHandovers => Set<SecurityHandover>();

    public DbSet<SecurityHandoverIncident> SecurityHandoverIncidents => Set<SecurityHandoverIncident>();

    public DbSet<SecurityVisitor> SecurityVisitors => Set<SecurityVisitor>();

    public DbSet<WorkPermitType> WorkPermitTypes => Set<WorkPermitType>();

    public DbSet<WorkPermitTypeVersion> WorkPermitTypeVersions => Set<WorkPermitTypeVersion>();

    public DbSet<WorkPermitRequirement> WorkPermitRequirements => Set<WorkPermitRequirement>();

    public DbSet<WorkPermit> WorkPermits => Set<WorkPermit>();

    public DbSet<WorkPermitCrewMember> WorkPermitCrew => Set<WorkPermitCrewMember>();

    public DbSet<EnvironmentObligation> EnvironmentObligations => Set<EnvironmentObligation>();

    public DbSet<EnvironmentThreshold> EnvironmentThresholds => Set<EnvironmentThreshold>();

    public DbSet<EnvironmentPeriod> EnvironmentPeriods => Set<EnvironmentPeriod>();

    public DbSet<EnvironmentBreach> EnvironmentBreaches => Set<EnvironmentBreach>();

    public DbSet<EnvironmentDocument> EnvironmentDocuments => Set<EnvironmentDocument>();

    public DbSet<ReportBoard> ReportBoards => Set<ReportBoard>();

    public DbSet<ReportSchedule> ReportSchedules => Set<ReportSchedule>();

    public DbSet<ReportRun> ReportRuns => Set<ReportRun>();

    public DbSet<SharingPolicy> SharingPolicies => Set<SharingPolicy>();

    public DbSet<SharingSession> SharingSessions => Set<SharingSession>();

    public DbSet<SharingPoint> SharingPoints => Set<SharingPoint>();

    public DbSet<SharingLook> SharingLooks => Set<SharingLook>();

    public DbSet<ComplianceDocument> ComplianceDocuments => Set<ComplianceDocument>();

    public DbSet<WorkOrderDependency> WorkOrderDependencies => Set<WorkOrderDependency>();

    public DbSet<Part> Parts => Set<Part>();

    public DbSet<PartEquivalent> PartEquivalents => Set<PartEquivalent>();

    public DbSet<PartAsset> PartAssets => Set<PartAsset>();

    public DbSet<Warehouse> Warehouses => Set<Warehouse>();

    public DbSet<Bin> Bins => Set<Bin>();

    public DbSet<StockBalance> StockBalances => Set<StockBalance>();

    public DbSet<StockSource> StockSources => Set<StockSource>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<PartNeed> PartNeeds => Set<PartNeed>();

    public DbSet<StockReservation> StockReservations => Set<StockReservation>();

    public DbSet<SerialUse> SerialUses => Set<SerialUse>();

    public DbSet<StockProposal> StockProposals => Set<StockProposal>();

    public DbSet<Vendor> Vendors => Set<Vendor>();

    public DbSet<VendorSite> VendorSites => Set<VendorSite>();

    public DbSet<VendorCategory> VendorCategories => Set<VendorCategory>();

    public DbSet<VendorPart> VendorParts => Set<VendorPart>();

    public DbSet<VendorAsset> VendorAssets => Set<VendorAsset>();

    public DbSet<VendorDocument> VendorDocuments => Set<VendorDocument>();

    public DbSet<VendorContract> VendorContracts => Set<VendorContract>();

    public DbSet<VendorJob> VendorJobs => Set<VendorJob>();

    public DbSet<VendorUpdate> VendorUpdates => Set<VendorUpdate>();

    public DbSet<VendorFile> VendorFiles => Set<VendorFile>();

    public DbSet<VendorRating> VendorRatings => Set<VendorRating>();

    public DbSet<VendorAccess> VendorAccesses => Set<VendorAccess>();

    public DbSet<VendorAccessJob> VendorAccessJobs => Set<VendorAccessJob>();

    public DbSet<PurchaseQueueRecord> PurchaseQueues => Set<PurchaseQueueRecord>();

    public DbSet<PurchaseQueueCategory> PurchaseQueueCategories => Set<PurchaseQueueCategory>();

    public DbSet<PurchaseQueueMember> PurchaseQueueMembers => Set<PurchaseQueueMember>();

    public DbSet<PurchaseRequest> PurchaseRequests => Set<PurchaseRequest>();

    public DbSet<CatalogVersion> CatalogVersions => Set<CatalogVersion>();

    public DbSet<SupplierOffer> SupplierOffers => Set<SupplierOffer>();

    public DbSet<QuoteLine> QuoteLines => Set<QuoteLine>();

    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();

    public DbSet<PurchaseOrderCounter> PurchaseOrderCounters => Set<PurchaseOrderCounter>();

    public DbSet<PurchaseOrderVersion> PurchaseOrderVersions => Set<PurchaseOrderVersion>();

    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();

    public DbSet<PurchaseOrderUpdate> PurchaseOrderUpdates => Set<PurchaseOrderUpdate>();

    public DbSet<PurchaseReceipt> PurchaseReceipts => Set<PurchaseReceipt>();

    public DbSet<PurchaseReceiptLine> PurchaseReceiptLines => Set<PurchaseReceiptLine>();

    public DbSet<RateVersion> CostRates => Set<RateVersion>();

    public DbSet<CostEntry> CostEntries => Set<CostEntry>();

    public DbSet<Budget> Budgets => Set<Budget>();

    public DbSet<BudgetVersion> BudgetVersions => Set<BudgetVersion>();

    public DbSet<AnnualBudget> AnnualBudgets => Set<AnnualBudget>();

    public DbSet<AnnualBudgetVersion> AnnualBudgetVersions => Set<AnnualBudgetVersion>();

    public DbSet<AnnualBudgetLine> AnnualBudgetLines => Set<AnnualBudgetLine>();

    public DbSet<AssetEvent> AssetEvents => Set<AssetEvent>();

    public DbSet<AssetTransfer> AssetTransfers => Set<AssetTransfer>();

    public DbSet<WorkOrderComment> Comments => Set<WorkOrderComment>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();

    public DbSet<WorkOrderCounter> WorkOrderCounters => Set<WorkOrderCounter>();

    public DbSet<AttributeDefinition> AttributeDefinitions => Set<AttributeDefinition>();

    public DbSet<AssetAttributeValue> AssetAttributeValues => Set<AssetAttributeValue>();

    public DbSet<AssetLabel> AssetLabels => Set<AssetLabel>();

    public DbSet<LocationLabel> LocationLabels => Set<LocationLabel>();

    public DbSet<StoredFile> Files => Set<StoredFile>();

    public DbSet<FileDeletion> FileDeletions => Set<FileDeletion>();

    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();

    public DbSet<ImportRow> ImportRows => Set<ImportRow>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<InvitationGrant> InvitationGrants => Set<InvitationGrant>();

    public DbSet<JoinLink> JoinLinks => Set<JoinLink>();

    public DbSet<JoinProof> JoinProofs => Set<JoinProof>();

    public DbSet<PhoneCode> PhoneCodes => Set<PhoneCode>();

    public DbSet<Registration> Registrations => Set<Registration>();

    public DbSet<OnboardingSession> OnboardingSessions => Set<OnboardingSession>();

    public DbSet<OnboardingAttempt> OnboardingAttempts => Set<OnboardingAttempt>();

    public DbSet<TrialPeriod> TrialPeriods => Set<TrialPeriod>();

    public DbSet<SampleSet> SampleSets => Set<SampleSet>();

    public DbSet<JoinRequest> JoinRequests => Set<JoinRequest>();

    public DbSet<PersonalDataRequest> PersonalDataRequests => Set<PersonalDataRequest>();

    public DbSet<User> Users => Set<User>();

    public DbSet<MemberProfile> MemberProfiles => Set<MemberProfile>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();

    public DbSet<RoleProfile> RoleProfiles => Set<RoleProfile>();

    public DbSet<RoleProfileGrant> RoleProfileGrants => Set<RoleProfileGrant>();

    public DbSet<StatusName> StatusNames => Set<StatusName>();

    public DbSet<AutomationRule> AutomationRules => Set<AutomationRule>();

    public DbSet<AutomationVersion> AutomationVersions => Set<AutomationVersion>();

    public DbSet<RuleRun> RuleRuns => Set<RuleRun>();

    public DbSet<TranslationSettings> TranslationSettings => Set<TranslationSettings>();

    public DbSet<TranslationGlossary> TranslationGlossaries => Set<TranslationGlossary>();

    public DbSet<Translation> Translations => Set<Translation>();

    public DbSet<AssistanceSettings> AssistanceSettings => Set<AssistanceSettings>();

    public DbSet<Transcript> Transcripts => Set<Transcript>();

    public DbSet<Suggestion> Suggestions => Set<Suggestion>();

    public DbSet<SuggestionDecision> SuggestionDecisions => Set<SuggestionDecision>();

    public DbSet<AnalysisRun> AnalysisRuns => Set<AnalysisRun>();

    public DbSet<Manual> Manuals => Set<Manual>();

    public DbSet<ManualSuggestion> ManualSuggestions => Set<ManualSuggestion>();

    public DbSet<ProcedureSource> ProcedureSources => Set<ProcedureSource>();

    public DbSet<AuthProvider> AuthProviders => Set<AuthProvider>();

    public DbSet<AuthProviderDomain> AuthProviderDomains => Set<AuthProviderDomain>();

    public DbSet<ExternalIdentity> ExternalIdentities => Set<ExternalIdentity>();

    public DbSet<IdentityLinkRequest> IdentityLinkRequests => Set<IdentityLinkRequest>();

    public DbSet<UserSession> Sessions => Set<UserSession>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<Connector> Connectors => Set<Connector>();

    public DbSet<Delivery> Deliveries => Set<Delivery>();

    public DbSet<InboxEvent> InboxEvents => Set<InboxEvent>();

    public DbSet<QuickPart> QuickParts => Set<QuickPart>();

    public DbSet<SkuReview> SkuReviews => Set<SkuReview>();

    public DbSet<LedgerLine> LedgerLines => Set<LedgerLine>();

    public DbSet<OutsidePerson> OutsidePeople => Set<OutsidePerson>();

    public DbSet<OutsideAvailability> OutsideAvailabilities => Set<OutsideAvailability>();

    public DbSet<OutsideCertificate> OutsideCertificates => Set<OutsideCertificate>();

    public DbSet<DatasetSnapshot> DatasetSnapshots => Set<DatasetSnapshot>();

    public DbSet<Channel> Channels => Set<Channel>();

    public DbSet<ChannelChoice> ChannelChoices => Set<ChannelChoice>();

    public DbSet<ChannelOutage> ChannelOutages => Set<ChannelOutage>();

    public DbSet<Sample> Samples => Set<Sample>();

    public DbSet<SampleSum> SampleSums => Set<SampleSum>();

    public DbSet<MachineCode> MachineCodes => Set<MachineCode>();

    public DbSet<MachineDevice> MachineDevices => Set<MachineDevice>();

    public DbSet<MachineAlarm> MachineAlarms => Set<MachineAlarm>();

    public DbSet<MachineEvent> MachineEvents => Set<MachineEvent>();

    public DbSet<AssetRisk> AssetRisks => Set<AssetRisk>();

    public DbSet<AssetRiskCheck> AssetRiskChecks => Set<AssetRiskCheck>();

    public DbSet<IntervalProposal> IntervalProposals => Set<IntervalProposal>();

    public DbSet<ConditionPilot> ConditionPilots => Set<ConditionPilot>();

    public DbSet<FailureAnalysis> FailureAnalyses => Set<FailureAnalysis>();

    public DbSet<FailureAnalysisChange> FailureAnalysisChanges => Set<FailureAnalysisChange>();

    public DbSet<ProductionRecord> ProductionRecords => Set<ProductionRecord>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    public DbSet<OutboxDelivery> OutboxDeliveries => Set<OutboxDelivery>();

    /// <summary>Reads an account and makes parallel changes to it wait for this transaction.</summary>
    /// <summary>Lets the running transaction reach the row of the key. The end of the transaction forgets it.</summary>
    internal Task UseLookupAsync(LookupKey key, CancellationToken cancellationToken) =>
        Database.ExecuteSqlAsync($"SELECT set_config({key.Setting}, {key.Value}, true)", cancellationToken);

    internal async Task<User> LockUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await TryLockUserAsync(userId, cancellationToken)
        ?? throw new InvalidOperationException("The account does not exist.");

    internal Task<User?> TryLockUserAsync(Guid userId, CancellationToken cancellationToken) =>
        Users.FromSql($"SELECT * FROM identity.users WHERE id = {userId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

    private Guid? TenantId => tenant.Current?.TenantId;

    /// <summary>
    /// Marks new records while samples are added. No other code sets the mark. Also notes what a rule of the organization
    /// waits for.
    /// </summary>
    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        if (tenant.SampleSetId is { } samples)
        {
            foreach (var entry in ChangeTracker.Entries<ISampleMarked>().Where(row => row.State is EntityState.Added))
            {
                entry.Property(nameof(ISampleMarked.SampleSetId)).CurrentValue = samples;
            }
        }

        if (tenant is { Current: { } scope, SampleSetId: null, IsRuleActing: false })
        {
            await RuleEvents.AddAsync(this, scope, cancellationToken);
        }

        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ProteoDbContext).Assembly);

        // Database policies are the boundary. These filters keep a mistake from reaching it.
        modelBuilder.Entity<Facility>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Location>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<LocationNode>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Department>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<DepartmentMember>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Asset>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AssetCategory>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AttributeDefinition>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AssetAttributeValue>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Team>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<TeamMember>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Invitation>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<InvitationGrant>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ImportBatch>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ImportRow>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<JoinLink>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<JoinProof>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PhoneCode>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<OnboardingAttempt>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<TrialPeriod>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SampleSet>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PersonalDataRequest>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<JoinRequest>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RoleAssignment>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RoleProfile>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RoleProfileGrant>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<StatusName>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AutomationRule>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AutomationVersion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RuleRun>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<TranslationSettings>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<TranslationGlossary>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Translation>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AssistanceSettings>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Transcript>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Suggestion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SuggestionDecision>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AnalysisRun>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Manual>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ManualSuggestion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ProcedureSource>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AuthProvider>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AuthProviderDomain>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ExternalIdentity>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<IdentityLinkRequest>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AuditEvent>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<IdempotencyRecord>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<OutboxMessage>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<OutboxDelivery>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MemberProfile>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkOrderComment>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Notification>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<NotificationPreference>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Membership>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<UserSession>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<StoredFile>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<FileDeletion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AssetLabel>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<LocationLabel>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RequestCategory>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RequestCategoryTeam>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RequestDefinition>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RequestDefinitionVersion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RequestAnswerSet>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RequestRouting>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RequestRoutingRuleVersion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RequestRoute>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RequestApprovalStep>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<GuestLink>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<GuestRequest>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkType>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkTypeGrant>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<UserPreference>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SavedFilter>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkOrder>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Recurrence>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MaintenancePlan>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MaintenancePlanRevision>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MaintenanceOccurrence>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MaintenanceMove>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Meter>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MeterReading>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MeterRule>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MeterCrossing>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MeterReadingTask>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Shift>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ShiftMember>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Absence>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Skill>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkforceProfile>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Qualification>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ServiceZone>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ServiceZonePlace>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ServiceZoneMember>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<LeaveRequest>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Booking>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkSupportRequest>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ShiftHandover>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AssignmentPolicy>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AssignmentCheck>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ServiceCall>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Visit>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VisitPosition>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MeasurementDefinition>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MeasurementLimit>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MeasurementAlarm>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MeasurementReview>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkOrderCounter>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkOrderTemplate>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<TemplateFollowUp>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<TemplatePart>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkMaterials>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Procedure>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PublishedProcedure>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ProcedureFile>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PublishedProcedureFile>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<TimeEntry>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Inspection>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<InspectionAnswer>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<InspectionReview>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<InspectionEvidence>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<FieldRuleSet>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<FieldRuleVersion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<FieldProof>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PlaceCenter>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PlaceCheck>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<FieldRuleRelease>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ThresholdFollowUp>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<InspectionProgram>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<InspectionProgramCheckpoint>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<InspectionRound>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<InspectionRoundCheckpoint>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Finding>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<FindingCorrection>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<FindingVerification>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<FindingRule>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Conversation>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ConversationMessage>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ConversationReceipt>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PersonPresence>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<CleaningProgram>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<CleaningRound>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<CleaningConfirmation>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<CleaningCheck>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<CleaningFollowUp>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ResultLink>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ResultLinkOpening>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<HoldRule>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<QualityHold>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<QualityHoldIsolation>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<QualityHoldDecision>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Calibration>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Certificate>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<CertificateVersion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ControlPlan>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ControlRecord>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<LastControl>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PatrolProgram>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PatrolRound>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PatrolVisit>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PatrolMiss>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SecurityIncident>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SecurityIncidentEntry>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SecurityIncidentFile>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SecurityIncidentNotice>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SecurityHandover>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SecurityHandoverIncident>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SecurityVisitor>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkPermitType>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkPermitTypeVersion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkPermitRequirement>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkPermit>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkPermitCrewMember>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<EnvironmentObligation>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<EnvironmentThreshold>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<EnvironmentPeriod>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<EnvironmentBreach>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<EnvironmentDocument>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ReportBoard>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ReportSchedule>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ReportRun>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SharingPolicy>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SharingSession>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SharingPoint>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SharingLook>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ComplianceDocument>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkOrderDependency>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ClosureCode>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<FailureMode>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Downtime>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<DowntimeCorrection>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<WorkCalendar>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SlaPolicy>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SlaPeriod>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<EscalationRuleSet>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Escalation>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Part>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PartEquivalent>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PartAsset>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Warehouse>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Bin>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<StockBalance>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<StockSource>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<StockMovement>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PartNeed>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<StockReservation>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SerialUse>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<StockProposal>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Vendor>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VendorSite>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VendorCategory>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VendorPart>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VendorAsset>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VendorDocument>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VendorContract>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VendorJob>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VendorUpdate>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VendorFile>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VendorRating>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VendorAccess>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<VendorAccessJob>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PurchaseQueueRecord>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PurchaseQueueCategory>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PurchaseQueueMember>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PurchaseRequest>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<CatalogVersion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SupplierOffer>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<QuoteLine>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PurchaseOrder>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PurchaseOrderCounter>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PurchaseOrderVersion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PurchaseOrderLine>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PurchaseOrderUpdate>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PurchaseReceipt>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<PurchaseReceiptLine>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<RateVersion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<CostEntry>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Budget>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<BudgetVersion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AnnualBudget>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AnnualBudgetVersion>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AnnualBudgetLine>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AssetEvent>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AssetTransfer>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Connector>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Delivery>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<InboxEvent>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<QuickPart>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SkuReview>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<LedgerLine>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<OutsidePerson>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<OutsideAvailability>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<OutsideCertificate>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<DatasetSnapshot>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Channel>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ChannelChoice>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ChannelOutage>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<Sample>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<SampleSum>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MachineCode>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MachineDevice>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MachineAlarm>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<MachineEvent>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AssetRisk>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<AssetRiskCheck>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<IntervalProposal>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ConditionPilot>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<FailureAnalysis>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<FailureAnalysisChange>().HasQueryFilter(row => row.TenantId == TenantId);
        modelBuilder.Entity<ProductionRecord>().HasQueryFilter(row => row.TenantId == TenantId);
    }
}
