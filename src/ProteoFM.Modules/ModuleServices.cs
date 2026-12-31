using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoFM.Images;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Automation;
using ProteoFM.Modules.Compliance;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Identity.Joining;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Importing;
using ProteoFM.Modules.LocationSharing;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Machines;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Manuals;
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
using ProteoFM.Modules.Sms;
using ProteoFM.Modules.Telemetry;
using ProteoFM.Modules.Translations;
using ProteoFM.Modules.Trials;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;
using ProteoFM.Modules.Workforce;
using ProteoFM.Modules.WorkOrders.Guests;

namespace ProteoFM.Modules;

public static class ModuleServices
{
    private const string ApplicationName = "ProteoFM";
    private const int ProviderResponseLimit = 1024 * 1024;
    private static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ImageServiceConnectTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ConnectionLifetime = TimeSpan.FromMinutes(5);

    /// <summary>Registers the services shared by the API, the worker and the migrator.</summary>
    public static IServiceCollection AddProteoModules(
        this IServiceCollection services, string? migrationsAssembly = null)
    {
        services.AddOptions<DatabaseOptions>().BindConfiguration(DatabaseOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<OutboundOptions>().BindConfiguration(OutboundOptions.Section);
        services.TryAddSingleton<TimeProvider, DatabaseClock>();
        services.AddScoped<TenantContext>();
        services.AddDbContext<ProteoDbContext>((provider, options) => ConfigureDatabase(
            options, provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.ToConnectionString(),
            migrationsAssembly));
        services.AddScoped<ITenantSession, TenantSession>();
        services.AddScoped<EventRecorder>();
        services.AddScoped<Notifier>();
        services.AddScoped<FindingNotifier>();
        services.AddScoped<WorkOrderAccess>();
        services.AddScoped<ApprovalSteps>();
        services.AddScoped<NotificationAccess>();
        services.AddScoped<IdempotencyGuard>();
        services.AddScoped<DeadLetterService>();
        services.AddScoped<TenantBootstrapper>();
        services.AddScoped<SessionTerminator>();
        services.AddScoped<LinkInvalidator>();
        services.AddScoped<SessionService>();
        services.AddScoped<MemberLookup>();
        services.AddScoped<CredentialCheck>();
        services.AddScoped<LocalSignInService>();
        services.AddScoped<AccountChanges>();
        services.AddScoped<AccountSecurityService>();
        services.AddScoped<AccountRecoveryService>();
        services.AddScoped<AccountReader>();
        services.AddScoped<ProfileService>();
        services.AddScoped<DomainVerifier>();
        services.AddScoped<TrialContinuation>();
        services.AddScoped<TrialGate>();
        services.AddOptions<MailOptions>().BindConfiguration(MailOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<SmsOptions>().BindConfiguration(SmsOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<PhoneCodeSecrets>();
        services.AddOptions<SessionOptions>().BindConfiguration(SessionOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<ImportOptions>().BindConfiguration(ImportOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<OnboardingOptions>().BindConfiguration(OnboardingOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<FieldServiceOptions>().BindConfiguration(FieldServiceOptions.Section)
            .ValidateOnStart();
        services.AddOptions<TrialOptions>().BindConfiguration(TrialOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<GuestOptions>().BindConfiguration(GuestOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<SecurityOptions>().BindConfiguration(SecurityOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<IntegrationOptions>().BindConfiguration(IntegrationOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<TelemetryOptions>().BindConfiguration(TelemetryOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddLogging(QuietLibraries);
        services.AddDataProtection().SetApplicationName(ApplicationName);
        services.AddIdentityCore<User>(LocalAccountPolicy.Configure)
            .AddUserStore<ProtectedUserStore>()
            .AddDefaultTokenProviders();
        services.Configure<DataProtectionTokenProviderOptions>(
            options => options.TokenLifespan = LocalAccountPolicy.LinkLifetime);
        return services;
    }

    /// <summary>
    /// Keeps the encryption keys in a directory that every replica of the API and the worker shares. Without
    /// the same keys, one process cannot read what another one encrypted. A certificate protects the files.
    /// </summary>
    public static IServiceCollection AddSharedKeys(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var path = configuration["DataProtection:KeysPath"]
            ?? throw new InvalidOperationException("DataProtection:KeysPath is required.");
        var certificate = KeyRing.ReadCertificate(configuration[KeyRing.CertificateSetting]
            ?? throw new InvalidOperationException($"{KeyRing.CertificateSetting} is required."));
        var directory = new DirectoryInfo(path);
        KeyRing.Encrypt(directory, certificate);
        services.AddDataProtection().PersistKeysToFileSystem(directory).ProtectKeysWithCertificate(certificate);
        return services;
    }

    /// <summary>Registers the store for the content of files. The migrator does not need one.</summary>
    public static IServiceCollection AddFileStorage(this IServiceCollection services)
    {
        services.AddOptions<StorageOptions>().BindConfiguration(StorageOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        return services.AddSingleton<IObjectStorage, S3ObjectStorage>();
    }

    /// <summary>Registers the client of the image service. Only the API calls this.</summary>
    public static IServiceCollection AddImagePreparation(this IServiceCollection services)
    {
        services.AddOptions<ImageServiceOptions>().BindConfiguration(ImageServiceOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<ImageTurns>().AddSingleton<PrintTurns>();
        services.AddHttpClient<ImageServiceClient>((provider, client) =>
            {
                var options = provider.GetRequiredService<IOptions<ImageServiceOptions>>().Value;
                client.BaseAddress = new Uri(options.Url);
                client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
                client.MaxResponseContentBufferSize = ImageProtocol.LargestAnswer;
            })
            // The answer comes from a process that reads untrusted bytes. It must not send the API somewhere else.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                UseProxy = false,
                ConnectTimeout = ImageServiceConnectTimeout,
            });
        return services;
    }

    /// <summary>Registers a client that reaches only the hosts that the operator approved, and follows no redirect.</summary>
    private static IHttpClientBuilder AddApprovedClient(this IServiceCollection services, string name)
    {
        services.AddOptions<FederationOptions>().BindConfiguration(FederationOptions.Section);
        services.TryAddSingleton<ApprovedDestinations>();
        services.TryAddTransient<ApprovedDestinationHandler>();
        return services.AddHttpClient(name, client =>
            {
                client.Timeout = ProviderTimeout;
                client.MaxResponseContentBufferSize = ProviderResponseLimit;
            })
            .AddHttpMessageHandler<ApprovedDestinationHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                PooledConnectionLifetime = ConnectionLifetime,
            });
    }

    /// <summary>Registers sign-in through the identity providers of organizations. Only the API calls this.</summary>
    public static IServiceCollection AddFederation(this IServiceCollection services)
    {
        services.AddApprovedClient(ApprovedDestinations.HttpClientName)
            // Cached provider settings keep their client, so connections are renewed in the handler instead.
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan);
        return services
            .AddSingleton<ProviderSecrets>()
            .AddSingleton<OidcMetadata>()
            .AddSingleton<LdapDirectory>()
            .AddScoped<TranslationSettingsService>()
            .AddSingleton<AssistanceSecrets>().AddScoped<AssistanceSettingsService>()
            .AddScoped<AssistanceGate>().AddScoped<TranscriptService>()
            .AddScoped<SuggestionAccess>().AddScoped<SuggestionSources>().AddScoped<SuggestionGrounds>()
            .AddScoped<SuggestionOrigins>()
            .AddScoped<AssetMatcher>().AddScoped<SuggestionReader>().AddScoped<SuggestionService>()
            .AddScoped<SuggestionApproval>()
            .AddScoped<InsightSources>().AddScoped<InsightOrigins>().AddScoped<InsightService>()
            .AddSingleton<DirectoryLoginLimit>()
            .AddScoped<OrganizationAccess>()
            .AddScoped<OrganizationReader>()
            .AddScoped<LocationReader>()
            .AddScoped<LocationService>()
            .AddScoped<MemberService>()
            .AddScoped<PersonalDataClearing>()
            .AddScoped<MembershipEnd>().AddScoped<MemberAccessNotice>()
            .AddScoped<IdentityProof>()
            .AddScoped<PersonalDataRequestService>()
            .AddScoped<AccountExit>()
            .AddSingleton<ImportFileLimit>()
            .AddScoped<ImportService>()
            .AddScoped<EarlyMailLimit>()
            .AddScoped<SmsLimit>()
            .AddScoped<PhoneCodes>()
            .AddScoped<PhoneService>()
            .AddScoped<InvitationAddress>()
            .AddScoped<InvitationService>()
            .AddScoped<InvitationAcceptance>()
            .AddScoped<NewAccounts>()
            .AddScoped<OnboardingAccess>()
            .AddScoped<RegistrationService>()
            .AddScoped<OnboardingService>()
            .AddScoped<TrialService>()
            .AddScoped<SampleSetService>()
            .AddScoped<AdministrationHandover>()
            .AddScoped<SetupTourService>()
            .AddScoped<JoinLinkService>()
            .AddScoped<JoinRequestService>()
            .AddScoped<JoinService>()
            .AddScoped<PersonDirectory>()
            .AddScoped<DepartmentService>()
            .AddScoped<TeamService>()
            .AddScoped<CategoryService>()
            .AddScoped<RequestCategoryService>()
            .AddScoped<CategoryTreeService>()
            .AddScoped<RequestDefinitionService>()
            .AddScoped<RequestCatalogService>()
            .AddScoped<RequestForms>()
            .AddScoped<RequestRoutingService>()
            .AddScoped<RequestRouter>()
            .AddScoped<ClosureCodeService>()
            .AddScoped<FailureModeService>()
            .AddScoped<DowntimeReader>()
            .AddScoped<DowntimeService>()
            .AddScoped<ReliabilityService>()
            .AddScoped<RiskHistory>()
            .AddScoped<RiskReader>()
            .AddScoped<RiskReviewService>()
            .AddScoped<IntervalProposalService>()
            .AddScoped<ConditionPilotService>()
            .AddScoped<FailureAnalysisService>()
            .AddScoped<ProductionService>()
            .AddScoped<EvidenceCheck>()
            .AddScoped<ClosureService>()
            .AddScoped<PostponeService>()
            .AddScoped<WorkOrderPdfService>()
            .AddScoped<PdfMailService>()
            .AddScoped<CalendarService>()
            .AddScoped<PolicyService>()
            .AddScoped<EscalationService>()
            .AddScoped<SlaClock>()
            .AddScoped<WorkTypeService>()
            .AddScoped<WorkTypeGrantService>()
            .AddScoped<RoleProfileService>().AddScoped<StatusNameService>()
            .AddSingleton<TranslationSecrets>()
            .AddScoped<TranslationSources>()
            .AddScoped<TranslationProtection>()
            .AddScoped<TranslationAccess>()
            .AddScoped<TranslationService>()
            .AddScoped<RuleEngine>().AddScoped<AutomationService>()
            .AddScoped<UserPreferenceService>()
            .AddScoped<SavedFilterService>()
            .AddScoped<WorkOverviewService>()
            .AddScoped<WorkOrderNumbers>()
            .AddScoped<RequestIntake>()
            .AddScoped<RequestService>()
            .AddScoped<GuestServices>()
            .AddScoped<GuestLimits>()
            .AddScoped<GuestLinkService>()
            .AddScoped<GuestRequestService>()
            .AddScoped<AssignmentRules>()
            .AddScoped<ApprovalService>()
            .AddScoped<PlaceRules>()
            .AddScoped<WorkMeasures>()
            .AddScoped<ApprovalStepReader>()
            .AddScoped<WorkOrderReader>()
            .AddScoped<DashboardService>()
            .AddScoped<ActivityService>()
            .AddScoped<WorkOrderReportService>()
            .AddScoped<InspectionHistoryService>()
            .AddScoped<ReportExportService>()
            .AddScoped<OperationsReports>().AddScoped<MaintenanceReports>().AddScoped<InspectionReports>()
            .AddScoped<MaterialReports>().AddScoped<ReportSources>().AddScoped<ReportService>().AddScoped<ReportFileService>()
            .AddScoped<ReportBoardService>().AddScoped<ReportScheduleService>().AddScoped<ReportRunService>()
            .AddScoped<OperationWorks>().AddScoped<OperationWorkViews>().AddScoped<OperationTimeViews>()
            .AddScoped<OperationPlanViews>().AddScoped<OperationPlaceReader>().AddScoped<OperationInterventionViews>()
            .AddScoped<OperationAssetViews>().AddScoped<OperationSupplyViews>().AddScoped<OperationInspectionViews>()
            .AddScoped<OperationPauseViews>().AddScoped<OperationFaults>().AddScoped<OperationActionReader>()
            .AddScoped<OperationViewService>()
            .AddScoped<StockExportService>()
            .AddScoped<CostRecorder>().AddScoped<CostReader>().AddScoped<CostService>().AddScoped<RateService>()
            .AddScoped<BudgetService>().AddScoped<AnnualBudgetService>()
            .AddScoped<BudgetCommitments>().AddScoped<BudgetFigureService>().AddScoped<BudgetScenarioService>().AddScoped<CostExportService>()
            .AddScoped<AssetLife>().AddScoped<AssetLifeService>().AddScoped<AssetTransferService>()
            .AddScoped<DepreciationService>()
            .AddScoped<WorkTimer>().AddScoped<SensitiveHandover>()
            .AddScoped<IMemberAccessObserver>(services => services.GetRequiredService<WorkTimer>())
            .AddScoped<IMemberAccessObserver>(services => services.GetRequiredService<BookingKeeper>())
            .AddScoped<ExecutionService>()
            .AddScoped<RecurrenceService>()
            .AddScoped<ScheduledWork>()
            .AddScoped<MaintenanceSettlement>()
            .AddScoped<MaintenanceConflicts>()
            .AddScoped<MaintenanceNames>()
            .AddScoped<MaintenanceReader>()
            .AddScoped<MaintenanceCalendar>()
            .AddScoped<MaintenancePlanService>()
            .AddScoped<MaintenanceRescheduling>()
            .AddScoped<MeterSettlement>()
            .AddScoped<MeterReader>()
            .AddScoped<MeterWriter>()
            .AddScoped<MeterService>()
            .AddScoped<MeterReadingService>()
            .AddScoped<IDeviceCheck, DeviceInUseCheck>()
            .AddScoped<IDeviceCheck, CalibrationCheck>()
            .AddScoped<MeasurementSettlement>()
            .AddScoped<MeasurementReader>()
            .AddScoped<MeasurementChart>()
            .AddScoped<MeasurementWriter>()
            .AddScoped<MeasurementService>()
            .AddScoped<MeasurementReadingService>()
            .AddScoped<WorkOrderService>()
            .AddScoped<DependentWork>().AddScoped<DependencyLinks>()
            .AddScoped<AssignmentService>()
            .AddScoped<PersonTimeReader>().AddScoped<PersonRulesReader>().AddScoped<BookingRules>().AddScoped<BookingKeeper>()
            .AddScoped<AssignmentAssistant>()
            .AddScoped<ShiftService>()
            .AddScoped<SkillService>()
            .AddScoped<WorkforceService>()
            .AddScoped<ServiceZoneService>()
            .AddScoped<QualificationService>()
            .AddScoped<DeputyFinder>().AddScoped<LeaveImpactReader>().AddScoped<LeavePlanners>().AddScoped<LeaveService>()
            .AddScoped<OutsideComparison>().AddScoped<OutsideConflictService>()
            .AddScoped<AffectedWorkReader>()
            .AddScoped<ScheduleReader>()
            .AddScoped<BookingService>()
            .AddScoped<SupportRequestService>()
            .AddScoped<AssignmentPolicyService>()
            .AddScoped<DispatchService>()
            .AddScoped<ServiceCallService>()
            .AddScoped<CallList>()
            .AddScoped<CallExportService>()
            .AddScoped<VisitReader>()
            .AddScoped<SharingPolicyService>()
            .AddScoped<SharingFactReader>()
            .AddScoped<SharingShiftReader>()
            .AddScoped<SharingService>()
            .AddScoped<SharingHistory>()
            .AddScoped<SharingBoard>()
            .AddScoped<VisitService>()
            .AddScoped<VisitCloser>()
            .AddScoped<FieldDayReader>()
            .AddScoped<VisitCandidates>()
            .AddScoped<BulkService>()
            .AddScoped<CommentService>()
            .AddScoped<NotificationService>()
            .AddScoped<ConversationService>()
            .AddScoped<MessageService>()
            .AddScoped<PresenceReader>()
            .AddSingleton<LiveConnections>()
            .AddSingleton<LiveMessages>()
            .AddSingleton<LiveSharing>()
            .AddScoped<TemplateService>()
            .AddScoped<TemplateRules>()
            .AddScoped<TemplateMaterialRules>()
            .AddScoped<TemplateFilling>()
            .AddScoped<ProcedureVersions>()
            .AddScoped<ProcedureBinding>()
            .AddScoped<InspectionReader>()
            .AddScoped<InspectionService>()
            .AddScoped<InspectionForms>()
            .AddScoped<InspectionWriter>()
            .AddScoped<InspectionAnswerService>()
            .AddScoped<InspectionReviewService>()
            .AddScoped<InspectionEvidenceService>()
            .AddScoped<InspectionHandIn>()
            .AddScoped<FieldRuleService>()
            .AddScoped<PlaceChecker>()
            .AddScoped<PlaceCenterService>()
            .AddScoped<FieldRuleGate>()
            .AddScoped<FieldConditionService>()
            .AddScoped<InspectionPdfService>()
            .AddScoped<ResultLinkService>()
            .AddScoped<SharedResultService>()
            .AddScoped<HoldRuleService>()
            .AddScoped<HoldOpening>()
            .AddScoped<QualityHoldReader>()
            .AddScoped<QualityHoldService>()
            .AddScoped<PrintPictures>()
            .AddScoped<InspectionStops>()
            .AddScoped<InspectionProgramReader>()
            .AddScoped<InspectionProgramService>()
            .AddScoped<InspectionRoundReader>()
            .AddScoped<InspectionRoundMaker>()
            .AddScoped<InspectionRoundClosing>()
            .AddScoped<InspectionRoundService>()
            .AddScoped<InspectionQueues>()
            .AddScoped<CleaningTargets>()
            .AddScoped<CleaningGate>()
            .AddScoped<CleaningClosing>()
            .AddScoped<CleaningFollowUps>()
            .AddScoped<CleaningProgramService>()
            .AddScoped<CleaningRoundReader>()
            .AddScoped<CleaningRoundService>()
            .AddScoped<CleaningReport>()
            .AddScoped<PatrolTargets>()
            .AddScoped<PatrolGate>()
            .AddScoped<PatrolMisses>()
            .AddScoped<PatrolProgramService>()
            .AddScoped<PatrolReader>()
            .AddScoped<PatrolService>()
            .AddScoped<PatrolReport>()
            .AddScoped<IncidentReader>()
            .AddScoped<IncidentNotices>()
            .AddScoped<IncidentService>()
            .AddScoped<HandoverService>()
            .AddScoped<SecurityPeople>()
            .AddScoped<VisitorService>()
            .AddScoped<IncidentReport>()
            .AddScoped<PermitGate>()
            .AddScoped<PermitTypeService>()
            .AddScoped<PermitReader>()
            .AddScoped<PermitService>()
            .AddScoped<InspectionFindings>()
            .AddScoped<MeasurementFindings>()
            .AddScoped<FindingReader>()
            .AddScoped<InspectionResultReader>()
            .AddScoped<ComplianceRecorder>()
            .AddScoped<ComplianceDocumentReader>()
            .AddScoped<FindingWriter>()
            .AddScoped<FindingService>()
            .AddScoped<FindingVerifier>()
            .AddScoped<FindingRuleService>()
            .AddScoped<CorrectiveWork>()
            .AddScoped<ControlAssets>()
            .AddScoped<ControlPlanReader>()
            .AddScoped<ControlPlanService>()
            .AddScoped<CertificateReader>()
            .AddScoped<EnvironmentReader>()
            .AddScoped<EnvironmentCases>()
            .AddScoped<EnvironmentRecorder>()
            .AddScoped<EnvironmentService>()
            .AddScoped<EnvironmentEvidence>()
            .AddScoped<CertificateService>()
            .AddScoped<CalibrationReader>()
            .AddScoped<CalibrationService>()
            .AddScoped<LastControls>()
            .AddScoped<LastControlReader>()
            .AddScoped<LastControlService>()
            .AddScoped<StockReader>()
            .AddScoped<PartService>()
            .AddScoped<WarehouseService>()
            .AddScoped<StockLedger>()
            .AddScoped<StockQueries>()
            .AddScoped<StockService>()
            .AddScoped<StockSourceService>()
            .AddScoped<WorkPartService>()
            .AddScoped<WorkMaterialService>()
            .AddScoped<WindowNeedService>()
            .AddScoped<ProposalService>()
            .AddScoped<ProcedureService>()
            .AddScoped<ManualService>()
            .AddScoped<ManualSuggestionService>()
            .AddScoped<ManualCopyService>()
            .AddScoped<ProcedureSourceService>()
            .AddSingleton(_ => ProcedureGallery.Load())
            .AddScoped<GalleryService>()
            .AddScoped<AssetReader>()
            .AddScoped<AssetService>()
            .AddScoped<LabelService>()
            .AddScoped<FileService>()
            .AddScoped<VendorService>()
            .AddScoped<VendorPaperService>()
            .AddScoped<VendorAccessService>()
            .AddScoped<VendorJobService>()
            .AddScoped<VendorPortalService>()
            .AddScoped<VendorFigures>()
            .AddScoped<IVendorSpending, PurchaseSpending>()
            .AddScoped<PurchaseGate>()
            .AddScoped<PurchaseQueueService>()
            .AddScoped<PurchaseRequestService>()
            .AddScoped<SupplierOfferService>()
            .AddScoped<PurchaseOrderLines>()
            .AddScoped<PurchaseOrderReader>()
            .AddScoped<PurchaseOrderService>()
            .AddScoped<PurchaseReceiptService>()
            .AddScoped<PurchasePortalService>()
            .AddScoped<PartSupplyService>()
            .AddScoped<SettingsService>()
            .AddScoped<ProviderDirectory>()
            .AddScoped<ProviderAdministration>()
            .AddScoped<FederatedSignIn>()
            .AddScoped<DirectorySignIn>()
            .AddScoped<IdentityLinks>()
            .AddSingleton<IntegrationLimits>()
            .AddScoped<IntegrationAccess>()
            .AddScoped<ConnectorService>()
            .AddScoped<OrderInbox>()
            .AddScoped<PartInbox>()
            .AddScoped<PeopleInbox>()
            .AddScoped<OutsidePersonService>()
            .AddScoped<QuickPartService>()
            .AddScoped<SkuReviewService>()
            .AddScoped<IErpAdapter, FakeErpAdapter>()
            .AddScoped<ErpSyncService>()
            .AddScoped<ILedgerAdapter, FakeLedgerAdapter>()
            .AddScoped<LedgerService>()
            .AddScoped<DatasetService>()
            .AddScoped<InboxProcessor>()
            .AddScoped<InboxComparer>()
            .AddScoped<InboxService>()
            .AddScoped<InboxAdministration>()
            .AddScoped<ChannelReader>()
            .AddScoped<ChannelService>().AddScoped<SampleIntake>().AddScoped<SampleService>()
            .AddScoped<SampleReader>().AddScoped<ChannelCheckService>().AddScoped<MeterFeed>()
            .AddScoped<SeriesCalculator>().AddScoped<SeriesReader>()
            .AddScoped<MachineSettlement>().AddScoped<MachineEventService>().AddScoped<MachineCodeService>()
            .AddScoped<MachineDeviceService>().AddScoped<MachineEventReader>().AddScoped<MachineReviewService>()
            .AddScoped<AssetSignalReader>()
            .AddSingleton<WebhookSecrets>()
            .AddScoped<WebhookWriter>()
            .AddScoped<DeliveryService>();
    }

    /// <summary>Registers what the worker needs to handle records whose time has come.</summary>
    public static IServiceCollection AddDueSweep(this IServiceCollection services) =>
        services.AddScoped<AssignmentRules>().AddScoped<CostRecorder>().AddScoped<WorkTimer>().AddScoped<SlaClock>()
            .AddSingleton<DueSweep>().AddSingleton<ReminderSweep>().AddSingleton<FindingSweep>().AddSingleton<ControlSweep>()
            .AddSingleton<CertificateSweep>().AddSingleton<RegistrationMailSweep>()
            .AddScoped<WorkOrderNumbers>().AddScoped<ScheduledWork>().AddSingleton<RecurrenceSweep>()
            .AddScoped<MaintenanceSettlement>().AddSingleton<MaintenanceSweep>()
            .AddScoped<MeterSettlement>().AddSingleton<MeterSweep>()
            .AddScoped<PersonTimeReader>().AddScoped<PersonRulesReader>().AddScoped<BookingRules>().AddScoped<BookingKeeper>()
            .AddScoped<AssignmentAssistant>().AddSingleton<AssignmentSweep>()
            .AddScoped<InspectionRoundMaker>().AddSingleton<InspectionRoundSweep>()
            .AddSingleton<CleaningDelaySweep>()
            .AddScoped<IOpenOrders, PurchaseOpenOrders>().AddScoped<StockLedger>().AddSingleton<StockSweep>()
            .AddSingleton<VendorDocumentSweep>().AddSingleton<VendorContractSweep>()
            .AddScoped<PatrolMisses>().AddSingleton<PatrolSweep>()
            .AddScoped<IncidentNotices>().AddSingleton<IncidentNoticeSweep>()
            .AddSingleton<VisitorSweep>().AddScoped<PermitGate>().AddSingleton<PermitSweep>()
            .AddScoped<DependencyLinks>().AddScoped<CorrectiveWork>().AddScoped<EnvironmentCases>().AddSingleton<EnvironmentSweep>()
            .AddScoped<SharingFactReader>().AddSingleton<SharingSweep>()
            .AddSingleton<ReportSweep>()
            .AddSingleton<IntegrationSweep>().AddSingleton<SampleSweep>().AddSingleton<ConnectionSweep>()
            .AddScoped<RiskHistory>().AddSingleton<RiskSweep>();

    /// <summary>Registers the check of new files and the clean-up of the object store. Only the worker calls this.</summary>
    public static IServiceCollection AddFileUpkeep(this IServiceCollection services)
    {
        services.AddOptions<ScannerOptions>().BindConfiguration(ScannerOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        return services.AddSingleton<IFileScanner, ClamAvScanner>().AddSingleton<ScannerProof>().AddSingleton<FileScanSweep>()
            .AddSingleton<FileCleanup>().AddSingleton<AnswerFileSweep>().AddSingleton<TranscriptSweep>()
            .AddSingleton<AnalysisSweep>()
            .AddSingleton<FileStatusReader>();
    }

    /// <summary>Registers event delivery. Only the worker process calls this.</summary>
    public static IServiceCollection AddOutboxProcessing(this IServiceCollection services)
    {
        services.AddApprovedClient(LibreTranslateProvider.HttpClientName);
        services.AddApprovedClient(HttpTranscriptionProvider.HttpClientName);
        services.AddApprovedClient(WebhookClient.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,

                // A proxy would connect in place of the check.
                UseProxy = false,
                ConnectCallback = PublicAddresses.ConnectAsync,

                // Every message opens its own connection, so the address is checked each time.
                PooledConnectionLifetime = TimeSpan.Zero,
            });
        return services
            .AddSingleton<OutboxProcessor>()
            .AddSingleton<SmtpMailSender>()
            .AddSingleton<NoSmsSender>()
            .AddSingleton<TestSmsSender>()
            .AddSingleton<ISmsSender>(provider =>
                provider.GetRequiredService<IOptions<SmsOptions>>().Value.Adapter == SmsAdapter.Test
                    ? provider.GetRequiredService<TestSmsSender>()
                    : provider.GetRequiredService<NoSmsSender>())
            .AddScoped<AccountMailer>()
            .AddScoped<IOutboxConsumer, ProfileUpdatedConsumer>()
            .AddScoped<IOutboxConsumer, PasswordResetMail>()
            .AddScoped<IOutboxConsumer, EmailConfirmationMail>()
            .AddScoped<IOutboxConsumer, SecurityChangedMail>()
            .AddScoped<IOutboxConsumer, IdentityLinkedMail>()
            .AddScoped<IOutboxConsumer, InvitationMail>()
            .AddScoped<IOutboxConsumer, InvitationMessage>()
            .AddScoped<IOutboxConsumer, PhoneCodeMessage>()
            .AddScoped<IOutboxConsumer, JoinProofMail>()
            .AddScoped<IOutboxConsumer, JoinApprovedMail>()
            .AddScoped<IOutboxConsumer, AdministrationMail>()
            .AddScoped<IOutboxConsumer, PersonalDataDecidedMail>()
            .AddScoped<IOutboxConsumer, NotificationDelivery>()
            .AddScoped<IOutboxConsumer, NotificationMail>()
            .AddScoped<OrganizationAccess>()
            .AddScoped<LocationReader>()
            .AddScoped<PersonDirectory>()
            .AddScoped<AssignmentRules>()
            .AddScoped<WorkMeasures>()
            .AddScoped<ApprovalStepReader>()
            .AddScoped<WorkOrderReader>()
            .AddScoped<RequestForms>()
            .AddScoped<ProcedureVersions>()
            .AddScoped<WorkOrderPdfService>()
            .AddScoped<IOutboxConsumer, WorkOrderPdfMail>()
            .AddScoped<IOutboxConsumer, ReportDelivery>()
            .AddScoped<IOutboxConsumer, ComplianceDocumentMaker>()
            .AddScoped<IOutboxConsumer, LastControlOpening>()
            .AddScoped<IOutboxConsumer, RuleRunner>()
            .AddScoped<RuleEngine>()
            .AddSingleton<ITranslationProvider, LibreTranslateProvider>()
            .AddSingleton<TranslationSecrets>()
            .AddScoped<TranslationSources>()
            .AddScoped<TranslationProtection>()
            .AddScoped<IOutboxConsumer, TranslationDelivery>()
            .AddScoped<IOutboxConsumer, TranscriptDelivery>().AddScoped<AssistanceGate>()
            .AddScoped<IOutboxConsumer, ManualStepDelivery>()
            .AddScoped<IOutboxConsumer, SuggestionDelivery>().AddScoped<SuggestionGrounds>()
            .AddScoped<SuggestionOrigins>()
            .AddScoped<IOutboxConsumer, InsightDelivery>().AddScoped<InsightOrigins>()
            .AddSingleton<ITranscriptionProvider, HttpTranscriptionProvider>()
            .AddSingleton<IDraftProvider, HttpDraftProvider>()
            .AddSingleton<AssistanceSecrets>()
            .AddSingleton<WebhookSecrets>()
            .AddScoped<WebhookClient>()
            .AddScoped<IOutboxConsumer, WebhookDelivery>()
            .AddScoped<IOutboxConsumer, LedgerDelivery>()
            .AddScoped<ILedgerAdapter, FakeLedgerAdapter>()
            .AddScoped<SlaClock>()
            .AddScoped<CostRecorder>()
            .AddScoped<WorkTimer>()
            .AddScoped<PersonRulesReader>()
            .AddScoped<WorkOrderNumbers>()
            .AddScoped<ScheduledWork>()
            .AddScoped<PersonTimeReader>()
            .AddScoped<BookingRules>()
            .AddScoped<BookingKeeper>()
            .AddScoped<IOutboxConsumer, FileContentRemoval>();
    }

    public static DbContextOptionsBuilder ConfigureDatabase(
        DbContextOptionsBuilder options, string connectionString, string? migrationsAssembly) => options
        .UseNpgsql(connectionString, npgsql => npgsql
            .MigrationsAssembly(migrationsAssembly)
            .MigrationsHistoryTable("schema_migrations", "migrations"))
        .UseSnakeCaseNamingConvention();

    /// <summary>
    /// The libraries describe every request and statement. Their lines hold addresses with sign-in codes and mail
    /// links, so only warnings and errors are kept.
    /// </summary>
    private static void QuietLibraries(ILoggingBuilder logging) => logging
        .AddFilter("Microsoft.AspNetCore", LogLevel.Warning)
        .AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning)
        .AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
}
