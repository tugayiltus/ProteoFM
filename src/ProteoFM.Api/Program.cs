using System.Globalization;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using ProteoFM.Api.Purchasing;
using ProteoFM.Api;
using ProteoFM.Api.Assets;
using ProteoFM.Api.Assistance;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Automation;
using ProteoFM.Api.Cleaning;
using ProteoFM.Api.Compliance;
using ProteoFM.Api.Controls;
using ProteoFM.Api.Costs;
using ProteoFM.Api.EnvironmentDuties;
using ProteoFM.Api.FieldService;
using ProteoFM.Api.Files;
using ProteoFM.Api.Findings;
using ProteoFM.Api.Importing;
using ProteoFM.Api.Inspections;
using ProteoFM.Api.Integrations;
using ProteoFM.Api.LocationSharing;
using ProteoFM.Api.Locations;
using ProteoFM.Api.Machines;
using ProteoFM.Api.Maintenance;
using ProteoFM.Api.Manuals;
using ProteoFM.Api.Measurements;
using ProteoFM.Api.Members;
using ProteoFM.Api.Messaging;
using ProteoFM.Api.Meters;
using ProteoFM.Api.Notifications;
using ProteoFM.Api.Onboarding;
using ProteoFM.Api.Organizations;
using ProteoFM.Api.Parts;
using ProteoFM.Api.Procedures;
using ProteoFM.Api.Profile;
using ProteoFM.Api.Quality;
using ProteoFM.Api.Reliability;
using ProteoFM.Api.Reports;
using ProteoFM.Api.Security;
using ProteoFM.Api.Sla;
using ProteoFM.Api.Telemetry;
using ProteoFM.Api.Translations;
using ProteoFM.Api.Trials;
using ProteoFM.Api.Vendors;
using ProteoFM.Api.WorkOrders;
using ProteoFM.Api.WorkPermits;
using ProteoFM.Api.Workforce;
using ProteoFM.Modules;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

const string ReadyTag = "ready";

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

InstallationCheck.Require(builder.Configuration, answersRequests: true);
builder.Services.AddProteoModules().AddSharedKeys(builder.Configuration).AddFileStorage()
    .AddImagePreparation().AddFederation();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<OidcSchemes>();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ApiProblem.AddDefaultCode);
builder.Services.AddExceptionHandler<RejectionHandler>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: [ReadyTag]);
builder.Services.AddOpenApi(ApiContract.DocumentName, ApiContract.Configure);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));

    // Without this, the contract describes every number as "integer or string".
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});

// Only the gateway may name the client's address and protocol. Anybody else could forge them.
var gatewayNetwork = builder.Configuration["Gateway:Network"];
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Clear();
    if (gatewayNetwork is not null)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(gatewayNetwork));
    }
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "__Host-proteofm-antiforgery";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.Path = "/";
});
builder.Services.AddAuthentication(SessionAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(
        SessionAuthenticationHandler.SchemeName, configureOptions: null);
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddOptions<SignInRateLimit>().BindConfiguration(SignInRateLimit.Section)
    .ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<GuestRateLimit>().BindConfiguration(GuestRateLimit.Section)
    .ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<IntegrationRateLimit>().BindConfiguration(IntegrationRateLimit.Section)
    .ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = (rejected, _) =>
    {
        if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var delay))
        {
            rejected.HttpContext.Response.Headers.RetryAfter =
                Math.Ceiling(delay.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        return ValueTask.CompletedTask;
    };
    options.AddPolicy(SignInRateLimit.PolicyName, SignInRateLimit.CreatePartition);
    options.AddPolicy(GuestRateLimit.Read, GuestRateLimit.LimitReads);
    options.AddPolicy(GuestRateLimit.Send, GuestRateLimit.LimitRequests);
    options.AddPolicy(GuestRateLimit.Photo, GuestRateLimit.LimitPhotos);
    options.AddPolicy(IntegrationRateLimit.PolicyName, IntegrationRateLimit.CreatePartition);
});

var app = builder.Build();
app.UseMiddleware<PeerGuard>();
app.UseForwardedHeaders();
app.UseMiddleware<RequestLog>();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<VendorGuard>();
app.UseMiddleware<AntiforgeryMiddleware>();

// A process that only waits for the database must not be restarted, so "live" checks nothing else. Probes come over
// plain HTTP from inside the container, which the antiforgery protection refuses, so these skip the other middleware.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).ShortCircuit();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains(ReadyTag) })
    .ShortCircuit();
var api = app.MapGroup("/api/v1");
api.MapAuth();
api.MapAccountRecovery();
api.MapInvitationAcceptance();
api.MapJoining();
api.MapGuests();
api.MapSharedResults();
api.MapOutsideSystems();
api.MapOnboarding();
api.MapProfile();
api.MapAccountSecurity();
api.MapOidc();
api.MapLdap();
var organization = api.MapGroup("/orgs/{orgId:guid}").AddEndpointFilter<OrganizationFilter>()
    .AddEndpointFilter<TrialFilter>();
api.MapProviders(organization);
organization.MapOrganization();
organization.MapLocations();
organization.MapMembers();
organization.MapInvitations();
organization.MapJoinAdministration();
api.MapPersonalData(organization);
organization.MapDepartments();
organization.MapTeams();
organization.MapAssetCategories();
organization.MapAssets();
organization.MapRequestCategories();
organization.MapRequestDefinitions();
organization.MapRequestRouting();
organization.MapRequestCatalog();
organization.MapClosureCodes();
organization.MapReliability();
organization.MapRisks();
organization.MapIntervalProposals();
organization.MapConditionPilots();
organization.MapFailureAnalyses();
organization.MapProduction();
organization.MapCalendars();
organization.MapPolicies();
organization.MapEscalations();
organization.MapWorkOrderTemplates();
organization.MapProcedures();
organization.MapProcedureGallery();
organization.MapWorkTypes();
organization.MapWorkTypeGrants();
organization.MapRoleProfiles();
organization.MapAutomation();
organization.MapTranslations();
organization.MapAssistance();
organization.MapInsights();
organization.MapManuals();
organization.MapUserPreferences();
organization.MapSavedFilters();
organization.MapRequests();
organization.MapGuestLinks();
organization.MapApprovals();
organization.MapWorkOrders();
organization.MapSupportRequests();
organization.MapInspections();
organization.MapResultLinks();
organization.MapFieldRules();
organization.MapInspectionRounds();
organization.MapCleaning();
organization.MapPatrols();
organization.MapSecurity();
organization.MapWorkPermits();
organization.MapFindings();
organization.MapQualityHolds();
organization.MapControls();
organization.MapCertificates();
organization.MapEnvironmentObligations();
organization.MapCalibrations();
organization.MapLastControls();
organization.MapParts();
organization.MapWarehouses();
organization.MapStock();
organization.MapStockSources();
organization.MapVendors();
organization.MapVendorJobs();
organization.MapVendorPortal();
organization.MapPurchaseRequests();
organization.MapSupplierOffers();
organization.MapPurchaseOrders();
organization.MapVendorOrders();
organization.MapCosts();
organization.MapAnnualBudgets();
organization.MapAssetLife();
organization.MapAssetTransfers();
organization.MapComplianceDocuments();
organization.MapReports();
organization.MapDashboards();
organization.MapReportSchedules();
organization.MapIntegrations();
organization.MapLedgers();
organization.MapNotifications();
organization.MapMessaging();
organization.MapWorkOrderRecurrence();
organization.MapMaintenance();
organization.MapMeters();
organization.MapWorkforce();
organization.MapSchedule();
organization.MapFieldService();
organization.MapLocationSharing();
organization.MapMeasurements();
organization.MapChannels();
organization.MapMachines();
api.MapLabels(organization);
organization.MapFiles();
organization.MapImports();
organization.MapSettings();
organization.MapTrials();

// A faulty ready form stops the start and not the first request.
app.Services.GetRequiredService<ProcedureGallery>();
await app.RunAsync();
