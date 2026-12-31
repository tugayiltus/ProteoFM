using System.Data.Common;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.LocationSharing;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Onboarding;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Reliability;
using ProteoFM.Modules.Reports;
using ProteoFM.Modules.Security;
using ProteoFM.Modules.Telemetry;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Worker;

/// <summary>Looks regularly for records whose time has come.</summary>
internal sealed partial class SweepWorker(
    DueSweep sweep, ReminderSweep reminders, RecurrenceSweep recurrences, MaintenanceSweep maintenance, MeterSweep meters,
    InspectionRoundSweep rounds, RegistrationMailSweep registrations, FindingSweep findings, AssignmentSweep assignments,
    CleaningDelaySweep cleaning, ControlSweep controls, CertificateSweep certificates, StockSweep stock,
    VendorDocumentSweep vendorDocuments, VendorContractSweep vendorContracts,
    PatrolSweep patrols, IncidentNoticeSweep incidents, VisitorSweep visitors, PermitSweep permits,
    EnvironmentSweep environment, SharingSweep sharing, ReportSweep reports, IntegrationSweep integrations,
    SampleSweep samples, ConnectionSweep connections, RiskSweep risks, TimeProvider clock, ILogger<SweepWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var count = 0;
            foreach (var run in (Func<CancellationToken, Task<int>>[])
                     [
                         sweep.RunAsync, reminders.RunAsync, recurrences.RunAsync, maintenance.RunAsync, meters.RunAsync,
                         rounds.RunAsync, registrations.RunAsync, findings.RunAsync, assignments.RunAsync,
                         cleaning.RunAsync, controls.RunAsync, certificates.RunAsync, stock.RunAsync,
                         vendorDocuments.RunAsync, vendorContracts.RunAsync,
                         patrols.RunAsync, incidents.RunAsync, visitors.RunAsync, permits.RunAsync,
                         environment.RunAsync, sharing.RunAsync, reports.RunAsync, integrations.RunAsync,
                         samples.RunAsync, connections.RunAsync, risks.RunAsync,
                     ])
            {
                try
                {
                    count += await run(stoppingToken);
                }
                catch (Exception error) when (error is DbException or InvalidOperationException { InnerException: DbException })
                {
                    // The database can restart. What is due stays due, and the other kinds do not wait for this one.
                    LogOutage(logger, error);
                }
            }

            if (count > 0)
            {
                continue;
            }

            await Task.Delay(Interval, clock, stoppingToken);
        }
    }

    [LoggerMessage(LogLevel.Error, "Due records could not be read. Trying again soon.")]
    private static partial void LogOutage(ILogger logger, Exception error);
}
