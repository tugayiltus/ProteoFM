import {
  AdjustmentsHorizontalIcon,
  ArchiveBoxIcon,
  ArrowPathIcon,
  ArrowsRightLeftIcon,
  ArrowUpTrayIcon,
  BanknotesIcon,
  Bars3Icon,
  BeakerIcon,
  BellAlertIcon,
  BellIcon,
  BoltIcon,
  BookmarkSquareIcon,
  BookOpenIcon,
  BriefcaseIcon,
  BuildingOffice2Icon,
  BuildingStorefrontIcon,
  CalendarDaysIcon,
  CalendarIcon,
  ChartBarIcon,
  ChatBubbleLeftRightIcon,
  ChatBubbleLeftEllipsisIcon,
  CheckBadgeIcon,
  CheckCircleIcon,
  ClipboardDocumentCheckIcon,
  ClipboardDocumentListIcon,
  ClockIcon,
  Cog6ToothIcon,
  CpuChipIcon,
  CubeIcon,
  DocumentChartBarIcon,
  DocumentDuplicateIcon,
  DocumentTextIcon,
  EnvelopeIcon,
  ExclamationTriangleIcon,
  FingerPrintIcon,
  FireIcon,
  FolderOpenIcon,
  GlobeAltIcon,
  HandRaisedIcon,
  HomeIcon,
  IdentificationIcon,
  InboxStackIcon,
  KeyIcon,
  LanguageIcon,
  LightBulbIcon,
  LinkIcon,
  ListBulletIcon,
  LockClosedIcon,
  MapIcon,
  MapPinIcon,
  PaperAirplaneIcon,
  PauseCircleIcon,
  PencilSquareIcon,
  PresentationChartBarIcon,
  PresentationChartLineIcon,
  QrCodeIcon,
  QueueListIcon,
  RectangleGroupIcon,
  RectangleStackIcon,
  ScaleIcon,
  ServerStackIcon,
  ShieldCheckIcon,
  ShieldExclamationIcon,
  ShoppingCartIcon,
  SignalIcon,
  SparklesIcon,
  Squares2X2Icon,
  TableCellsIcon,
  TagIcon,
  TruckIcon,
  UserCircleIcon,
  UserGroupIcon,
  UsersIcon,
  WrenchScrewdriverIcon,
} from '@heroicons/react/24/outline';
import { isTrialOffered, type Entitlement } from '../api/entitlement';
import { isAllowed, isAllowedSomewhere, type Account } from '../api/session';
import { REPORT_ADDRESS } from '../features/cleaning/report';
import { CHECKS_ADDRESS } from '../features/controls/controls';
import { COSTS_ADDRESS } from '../features/costs/costs';
import { DASHBOARDS_ADDRESS } from '../features/dashboards/dashboards';
import { HISTORY_ADDRESS } from '../features/inspections/history';
import { PROGRAMS_ADDRESS } from '../features/inspections/programs';
import { ROUNDS_ADDRESS } from '../features/inspections/rounds';
import { INTEGRATIONS_ADDRESS } from '../features/integrations/integrations';
import { MANUALS_ADDRESS } from '../features/manuals/manuals';
import { canUseMessages, MESSAGES_ADDRESS } from '../features/messages/messages';
import { OPERATIONS_ADDRESS } from '../features/operationViews/operationViews';
import { PARTS_ADDRESS, QUICK_PARTS_ADDRESS, WAREHOUSES_ADDRESS } from '../features/parts/parts';
import { canReadProcedures, FORMS_ADDRESS, PROCEDURES_ADDRESS } from '../features/procedures/procedures';
import { canSeeRequests, ORDERS_ADDRESS, PURCHASING_ADDRESS } from '../features/purchasing/purchasing';
import { HOLDS_ADDRESS } from '../features/quality/holds';
import { ANALYSES_ADDRESS } from '../features/reliability/analyses';
import { PROPOSALS_ADDRESS } from '../features/reliability/proposals';
import { RISKS_ADDRESS } from '../features/reliability/risks';
import { CATALOGUE_ADDRESS } from '../features/reportCatalogue/catalogue';
import { SCHEDULES_ADDRESS } from '../features/reportSchedules/schedules';
import { HANDOVERS_ADDRESS } from '../features/security/handovers';
import { INCIDENTS_ADDRESS } from '../features/security/incidents';
import { PATROLS_ADDRESS } from '../features/security/patrols';
import { INCIDENT_REPORT_ADDRESS, PATROL_REPORT_ADDRESS } from '../features/security/reports';
import { VISITORS_ADDRESS } from '../features/security/visitors';
import { VENDORS_ADDRESS } from '../features/vendors/vendors';
import type en from '../i18n/locales/en.json';

export interface NavigationItem { href: string; text: keyof typeof en.nav; icon: typeof HomeIcon }
export interface NavigationGroup { title: 'main' | 'account' | 'administration'; items: NavigationItem[] }

/** The pages that this person can open. The side navigation and the menu page show the same list. */
export function navigationFor(account: Account, entitlement?: Entitlement): NavigationGroup[] {
  const groups: NavigationGroup[] = [
    { title: 'main', items: [
      { href: '/', text: 'home', icon: HomeIcon },
      { href: '/menu', text: 'menu', icon: Bars3Icon },
      { href: '/notifications', text: 'notifications', icon: BellIcon },
    ] },
    {
      title: 'account',
      items: [
        { href: '/profile', text: 'profile', icon: UserCircleIcon },
        { href: '/profile/security', text: 'security', icon: ShieldCheckIcon },
        { href: '/profile/data', text: 'personalData', icon: LockClosedIcon },
        { href: '/profile/location-sharing', text: 'locationSharing', icon: MapPinIcon },
        { href: '/profile/notifications', text: 'preferences', icon: BellAlertIcon },
      ],
    },
  ];
  groups[0]?.items.push({ href: '/dashboard', text: 'dashboard', icon: ChartBarIcon });

  if (isAllowedSomewhere(account, 'ViewLocations')) {
    groups[0]?.items.push({ href: '/locations', text: 'locations', icon: MapPinIcon });
  }

  if (isAllowedSomewhere(account, 'ViewAssets')) {
    groups[0]?.items.push({ href: '/assets', text: 'assets', icon: CubeIcon });
    groups[0]?.items.push({ href: CHECKS_ADDRESS, text: 'checks', icon: ScaleIcon });
  }

  if (canUseMessages(account)) {
    groups[0]?.items.push({ href: MESSAGES_ADDRESS, text: 'messages', icon: ChatBubbleLeftRightIcon });
  }

  if (isAllowedSomewhere(account, 'ViewWorkOrders')) {
    groups[0]?.items.push({ href: '/work-orders', text: 'workOrders', icon: WrenchScrewdriverIcon });
    groups[0]?.items.push({ href: '/work-permits', text: 'workPermits', icon: FireIcon });
    groups[0]?.items.push({ href: '/environment/obligations', text: 'environmentObligations', icon: GlobeAltIcon });
    groups[0]?.items.push({ href: '/field/my-jobs', text: 'myJobs', icon: ClipboardDocumentListIcon });
    groups[0]?.items.push({ href: '/findings', text: 'findings', icon: ExclamationTriangleIcon });
    groups[0]?.items.push({ href: HOLDS_ADDRESS, text: 'qualityHolds', icon: PauseCircleIcon });
    groups[0]?.items.push({ href: '/cleaning/rounds', text: 'cleaningRounds', icon: SparklesIcon });
    groups[0]?.items.push({ href: '/inspections', text: 'inspections', icon: CheckCircleIcon });
    groups[0]?.items.push({ href: ROUNDS_ADDRESS, text: 'inspectionRounds', icon: MapIcon });
    groups[0]?.items.push({ href: PATROLS_ADDRESS, text: 'patrols', icon: FingerPrintIcon });
  }

  if (isAllowedSomewhere(account, 'HandleIncidents')) {
    groups[0]?.items.push({ href: INCIDENTS_ADDRESS, text: 'incidents', icon: ShieldExclamationIcon });
    groups[0]?.items.push({ href: HANDOVERS_ADDRESS, text: 'handovers', icon: HandRaisedIcon });
  }

  if (isAllowedSomewhere(account, 'ViewLiveLocations')) {
    groups[0]?.items.push({ href: '/dispatch/live', text: 'liveBoard', icon: SignalIcon });
  }

  if (isAllowedSomewhere(account, 'ManageVisitors')) {
    groups[0]?.items.push({ href: VISITORS_ADDRESS, text: 'visitors', icon: IdentificationIcon });
  }

  if (isAllowedSomewhere(account, 'ViewWorkOrders') || isAllowedSomewhere(account, 'ManageWorkOrders')) {
    groups[0]?.items.push({ href: '/field-service', text: 'fieldService', icon: TruckIcon });
    groups[0]?.items.push({ href: '/workforce', text: 'workforce', icon: UsersIcon });
  }

  if (isAllowedSomewhere(account, 'ViewStock')) {
    groups[0]?.items.push({ href: PARTS_ADDRESS, text: 'parts', icon: ArchiveBoxIcon });
    groups[0]?.items.push({ href: WAREHOUSES_ADDRESS, text: 'warehouses', icon: BuildingStorefrontIcon });
    groups[0]?.items.push({ href: QUICK_PARTS_ADDRESS, text: 'quickParts', icon: RectangleStackIcon });
  }

  if (canSeeRequests(account)) {
    groups[0]?.items.push({ href: PURCHASING_ADDRESS, text: 'purchasing', icon: ShoppingCartIcon });
  } else if (isAllowedSomewhere(account, 'ReceiveStock')) {
    // Whoever only receives has no requests, but the orders that were sent.
    groups[0]?.items.push({ href: ORDERS_ADDRESS, text: 'purchasing', icon: ShoppingCartIcon });
  }

  if (isAllowedSomewhere(account, 'ViewStockCosts')) {
    groups[0]?.items.push({ href: COSTS_ADDRESS, text: 'costs', icon: BanknotesIcon });
  }

  if (isAllowedSomewhere(account, 'ViewVendors')) {
    groups[0]?.items.push({ href: VENDORS_ADDRESS, text: 'vendors', icon: BriefcaseIcon });
  }

  if (canReadProcedures(account)) {
    groups[0]?.items.push({ href: PROCEDURES_ADDRESS, text: 'procedures', icon: BookOpenIcon });
    groups[0]?.items.push({ href: FORMS_ADDRESS, text: 'forms', icon: DocumentTextIcon });
  }

  // The label of an asset leads to the asset, or to a request about it.
  if (isAllowedSomewhere(account, 'ViewAssets') || isAllowedSomewhere(account, 'CreateRequests')) {
    groups[0]?.items.push({ href: '/scan', text: 'scan', icon: QrCodeIcon });
  }

  if (isAllowedSomewhere(account, 'CreateRequests')) {
    groups[0]?.items.push({ href: '/portal/requests', text: 'requests', icon: ChatBubbleLeftEllipsisIcon });
  }

  if (isAllowedSomewhere(account, 'ViewReports')) {
    groups[0]?.items.push({ href: DASHBOARDS_ADDRESS, text: 'dashboards', icon: Squares2X2Icon });
    groups[0]?.items.push({ href: CATALOGUE_ADDRESS, text: 'reportCatalogue', icon: FolderOpenIcon });
    groups[0]?.items.push({ href: SCHEDULES_ADDRESS, text: 'reportSchedules', icon: PaperAirplaneIcon });
    groups[0]?.items.push({ href: OPERATIONS_ADDRESS, text: 'operationViews', icon: ChartBarIcon });
    groups[0]?.items.push({ href: '/reports/work-orders', text: 'reports', icon: DocumentChartBarIcon });
    groups[0]?.items.push({ href: REPORT_ADDRESS, text: 'cleaningReport', icon: TableCellsIcon });
    groups[0]?.items.push({ href: HISTORY_ADDRESS, text: 'inspectionHistory', icon: PresentationChartBarIcon });
    groups[0]?.items.push({ href: PATROL_REPORT_ADDRESS, text: 'patrolReport', icon: TableCellsIcon });
  }

  if (isAllowedSomewhere(account, 'ViewReports') && isAllowedSomewhere(account, 'HandleIncidents')) {
    groups[0]?.items.push({ href: INCIDENT_REPORT_ADDRESS, text: 'incidentReport', icon: DocumentChartBarIcon });
  }

  if (isAllowedSomewhere(account, 'ManageWorkOrders')) {
    groups[0]?.items.push({ href: '/operations/approvals', text: 'approvals', icon: ClipboardDocumentCheckIcon });
    groups[0]?.items.push({ href: '/suggestions', text: 'suggestions', icon: PencilSquareIcon });
    groups[0]?.items.push({ href: '/maintenance/plans', text: 'maintenancePlans', icon: ArrowPathIcon });
    groups[0]?.items.push({ href: '/maintenance/calendar', text: 'maintenanceCalendar', icon: CalendarDaysIcon });
    groups[0]?.items.push({ href: PROPOSALS_ADDRESS, text: 'intervals', icon: ClockIcon });
    groups[0]?.items.push({ href: '/work-schedule', text: 'workSchedule', icon: CalendarIcon });
    groups[0]?.items.push({ href: PROGRAMS_ADDRESS, text: 'inspectionPrograms', icon: QueueListIcon });
    groups[0]?.items.push({ href: '/machine-codes', text: 'machineCodes', icon: TagIcon });
  }

  if (isAllowedSomewhere(account, 'ViewAssets')) {
    groups[0]?.items.push({ href: MANUALS_ADDRESS, text: 'manuals', icon: BookmarkSquareIcon });
    groups[0]?.items.push({ href: '/meters', text: 'meters', icon: PresentationChartLineIcon });
    groups[0]?.items.push({ href: '/measurements', text: 'measurements', icon: AdjustmentsHorizontalIcon });
    groups[0]?.items.push({ href: '/channels', text: 'channels', icon: CpuChipIcon });
    groups[0]?.items.push({ href: '/machine-devices', text: 'machineDevices', icon: LinkIcon });
    groups[0]?.items.push({ href: '/machine-events', text: 'machineEvents', icon: SignalIcon });
    groups[0]?.items.push({ href: '/energy', text: 'energy', icon: LightBulbIcon });
    groups[0]?.items.push({ href: RISKS_ADDRESS, text: 'risks', icon: ExclamationTriangleIcon });
    groups[0]?.items.push({ href: ANALYSES_ADDRESS, text: 'analyses', icon: ExclamationTriangleIcon });
  }

  if (isAllowedSomewhere(account, 'ViewWorkOrders') || isAllowedSomewhere(account, 'ViewAssets')) {
    groups[1]?.items.push({ href: '/activity', text: 'activity', icon: ListBulletIcon });
  }

  if (account.organizations.length > 1) {
    groups[1]?.items.push({ href: '/organizations/select', text: 'organizations', icon: BuildingOffice2Icon });
  }

  const administration: NavigationItem[] = [];
  if (isAllowedSomewhere(account, 'ViewMembers')) {
    administration.push({ href: '/admin/members', text: 'members', icon: UsersIcon });
  }

  if (isAllowedSomewhere(account, 'AssignRoles')) {
    administration.push({ href: '/admin/roles', text: 'roles', icon: IdentificationIcon });
    administration.push({ href: '/admin/invitations', text: 'invitations', icon: EnvelopeIcon });
    administration.push({ href: '/admin/join-requests', text: 'joinRequests', icon: QrCodeIcon });
  }

  if (isAllowed(account, 'ManageMembers')) {
    administration.push({ href: '/admin/permissions', text: 'workTypeLimits', icon: AdjustmentsHorizontalIcon });
  }

  if (isAllowedSomewhere(account, 'ManageLocations')) {
    administration.push({ href: '/admin/guest-links', text: 'guestLinks', icon: LinkIcon });
  }

  if (isAllowed(account, 'ManagePersonalData')) {
    administration.push({ href: '/admin/personal-data', text: 'dataRequests', icon: LockClosedIcon });
  }

  if (isAllowedSomewhere(account, 'ViewTeams')) {
    administration.push({ href: '/admin/departments', text: 'departments', icon: RectangleGroupIcon });
    administration.push({ href: '/admin/teams', text: 'teams', icon: UserGroupIcon });
  }

  if (isAllowed(account, 'ManageCategories')) {
    administration.push({ href: '/admin/categories', text: 'categories', icon: TagIcon });
    administration.push({ href: '/admin/request-categories', text: 'requestCategories', icon: InboxStackIcon });
    administration.push({ href: '/admin/request-catalog', text: 'requestCatalog', icon: ListBulletIcon });
    administration.push({ href: '/admin/request-routing', text: 'requestRouting', icon: ArrowsRightLeftIcon });
    administration.push({ href: '/admin/closure-codes', text: 'closureCodes', icon: CheckBadgeIcon });
    administration.push({ href: '/admin/failure-modes', text: 'failureModes', icon: ExclamationTriangleIcon });
    administration.push({ href: '/admin/work-types', text: 'workTypes', icon: WrenchScrewdriverIcon });
    administration.push({ href: '/admin/work-permit-types', text: 'workPermitTypes', icon: FireIcon });
    administration.push({ href: '/admin/templates', text: 'templates', icon: DocumentDuplicateIcon });
  }

  if (isAllowed(account, 'ImportData')) {
    administration.push({ href: '/admin/imports', text: 'imports', icon: ArrowUpTrayIcon });
  }

  if (isAllowed(account, 'ManageIntegrations')) {
    administration.push({ href: INTEGRATIONS_ADDRESS, text: 'integrations', icon: ServerStackIcon });
  }

  if (isAllowed(account, 'ManageSla')) {
    administration.push({ href: '/admin/calendars', text: 'calendars', icon: CalendarDaysIcon });
    administration.push({ href: '/admin/sla', text: 'policies', icon: ClockIcon });
    administration.push({ href: '/admin/escalations', text: 'escalations', icon: BellAlertIcon });
  }

  if (isAllowed(account, 'ManageOrgSettings')) {
    administration.push({ href: '/admin/workflows', text: 'workflows', icon: BoltIcon });
    administration.push({ href: '/admin/finding-rule', text: 'findingRule', icon: ExclamationTriangleIcon });
    administration.push({ href: '/admin/location-sharing', text: 'sharingPolicy', icon: MapPinIcon });
    administration.push({ href: '/settings/translations', text: 'translations', icon: LanguageIcon });
    administration.push({ href: '/settings/assistance', text: 'assistance', icon: SparklesIcon });
    administration.push({ href: '/admin/organization', text: 'organization', icon: Cog6ToothIcon });
    administration.push({ href: '/admin/authentication', text: 'authentication', icon: KeyIcon });
  }

  if (entitlement?.administration && isTrialOffered(entitlement)) {
    administration.push({ href: '/trial', text: 'trial', icon: BeakerIcon });
  }

  if (administration.length > 0) {
    groups.push({ title: 'administration', items: administration });
  }

  return groups;
}
