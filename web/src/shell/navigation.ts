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
  DocumentMagnifyingGlassIcon,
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
export interface NavigationGroup { title: 'main' | 'work' | 'upkeep' | 'safety' | 'supply' | 'evaluation' | 'account' | 'administration'; icon: typeof HomeIcon; items: NavigationItem[] }

/** The pages that this person can open. The side navigation and the menu page show the same list. */
export function navigationFor(account: Account, entitlement?: Entitlement): NavigationGroup[] {
  const main: NavigationItem[] = [
    { href: '/', text: 'home', icon: HomeIcon },
    { href: '/menu', text: 'menu', icon: Bars3Icon },
    { href: '/notifications', text: 'notifications', icon: BellIcon },
    { href: '/dashboard', text: 'dashboard', icon: ChartBarIcon },
  ];
  const own: NavigationItem[] = [
    { href: '/profile', text: 'profile', icon: UserCircleIcon },
    { href: '/profile/security', text: 'security', icon: ShieldCheckIcon },
    { href: '/profile/data', text: 'personalData', icon: LockClosedIcon },
    { href: '/profile/location-sharing', text: 'locationSharing', icon: MapPinIcon },
    { href: '/profile/notifications', text: 'preferences', icon: BellAlertIcon },
  ];
  const work: NavigationItem[] = [];
  const upkeep: NavigationItem[] = [];
  const safety: NavigationItem[] = [];
  const supply: NavigationItem[] = [];
  const evaluation: NavigationItem[] = [];
  const administration: NavigationItem[] = [];

  if (isAllowedSomewhere(account, 'ViewLocations')) {
    upkeep.push({ href: '/locations', text: 'locations', icon: MapPinIcon });
  }

  if (isAllowedSomewhere(account, 'ViewAssets')) {
    upkeep.push({ href: '/assets', text: 'assets', icon: CubeIcon });
    upkeep.push({ href: CHECKS_ADDRESS, text: 'checks', icon: ScaleIcon });
  }

  if (canUseMessages(account)) {
    main.push({ href: MESSAGES_ADDRESS, text: 'messages', icon: ChatBubbleLeftRightIcon });
  }

  if (isAllowedSomewhere(account, 'ViewWorkOrders')) {
    work.push({ href: '/work-orders', text: 'workOrders', icon: WrenchScrewdriverIcon });
    safety.push({ href: '/work-permits', text: 'workPermits', icon: FireIcon });
    safety.push({ href: '/environment/obligations', text: 'environmentObligations', icon: GlobeAltIcon });
    work.push({ href: '/field/my-jobs', text: 'myJobs', icon: ClipboardDocumentListIcon });
    safety.push({ href: '/findings', text: 'findings', icon: ExclamationTriangleIcon });
    upkeep.push({ href: HOLDS_ADDRESS, text: 'qualityHolds', icon: PauseCircleIcon });
    work.push({ href: '/cleaning/rounds', text: 'cleaningRounds', icon: SparklesIcon });
    upkeep.push({ href: '/inspections', text: 'inspections', icon: CheckCircleIcon });
    upkeep.push({ href: ROUNDS_ADDRESS, text: 'inspectionRounds', icon: MapIcon });
    safety.push({ href: PATROLS_ADDRESS, text: 'patrols', icon: FingerPrintIcon });
  }

  if (isAllowedSomewhere(account, 'HandleIncidents')) {
    safety.push({ href: INCIDENTS_ADDRESS, text: 'incidents', icon: ShieldExclamationIcon });
    safety.push({ href: HANDOVERS_ADDRESS, text: 'handovers', icon: HandRaisedIcon });
  }

  if (isAllowedSomewhere(account, 'ViewLiveLocations')) {
    work.push({ href: '/dispatch/live', text: 'liveBoard', icon: SignalIcon });
  }

  if (isAllowedSomewhere(account, 'ManageVisitors')) {
    safety.push({ href: VISITORS_ADDRESS, text: 'visitors', icon: IdentificationIcon });
  }

  if (isAllowedSomewhere(account, 'ViewWorkOrders') || isAllowedSomewhere(account, 'ManageWorkOrders')) {
    work.push({ href: '/field-service', text: 'fieldService', icon: TruckIcon });
    work.push({ href: '/workforce', text: 'workforce', icon: UsersIcon });
  }

  if (isAllowedSomewhere(account, 'ViewStock')) {
    supply.push({ href: PARTS_ADDRESS, text: 'parts', icon: ArchiveBoxIcon });
    supply.push({ href: WAREHOUSES_ADDRESS, text: 'warehouses', icon: BuildingStorefrontIcon });
    supply.push({ href: QUICK_PARTS_ADDRESS, text: 'quickParts', icon: RectangleStackIcon });
  }

  if (canSeeRequests(account)) {
    supply.push({ href: PURCHASING_ADDRESS, text: 'purchasing', icon: ShoppingCartIcon });
  } else if (isAllowedSomewhere(account, 'ReceiveStock')) {
    // Whoever only receives has no requests, but the orders that were sent.
    supply.push({ href: ORDERS_ADDRESS, text: 'purchasing', icon: ShoppingCartIcon });
  }

  if (isAllowedSomewhere(account, 'ViewStockCosts')) {
    supply.push({ href: COSTS_ADDRESS, text: 'costs', icon: BanknotesIcon });
  }

  if (isAllowedSomewhere(account, 'ViewVendors')) {
    supply.push({ href: VENDORS_ADDRESS, text: 'vendors', icon: BriefcaseIcon });
  }

  if (canReadProcedures(account)) {
    upkeep.push({ href: PROCEDURES_ADDRESS, text: 'procedures', icon: BookOpenIcon });
    upkeep.push({ href: FORMS_ADDRESS, text: 'forms', icon: DocumentTextIcon });
  }

  // The label of an asset leads to the asset, or to a request about it.
  if (isAllowedSomewhere(account, 'ViewAssets') || isAllowedSomewhere(account, 'CreateRequests')) {
    main.push({ href: '/scan', text: 'scan', icon: QrCodeIcon });
  }

  if (isAllowedSomewhere(account, 'CreateRequests')) {
    work.push({ href: '/portal/requests', text: 'requests', icon: ChatBubbleLeftEllipsisIcon });
  }

  if (isAllowedSomewhere(account, 'ViewReports')) {
    evaluation.push({ href: DASHBOARDS_ADDRESS, text: 'dashboards', icon: Squares2X2Icon });
    evaluation.push({ href: CATALOGUE_ADDRESS, text: 'reportCatalogue', icon: FolderOpenIcon });
    evaluation.push({ href: SCHEDULES_ADDRESS, text: 'reportSchedules', icon: PaperAirplaneIcon });
    evaluation.push({ href: OPERATIONS_ADDRESS, text: 'operationViews', icon: ChartBarIcon });
    evaluation.push({ href: '/reports/work-orders', text: 'reports', icon: DocumentChartBarIcon });
    evaluation.push({ href: REPORT_ADDRESS, text: 'cleaningReport', icon: TableCellsIcon });
    evaluation.push({ href: HISTORY_ADDRESS, text: 'inspectionHistory', icon: PresentationChartBarIcon });
    evaluation.push({ href: PATROL_REPORT_ADDRESS, text: 'patrolReport', icon: TableCellsIcon });
  }

  if (isAllowedSomewhere(account, 'ViewReports') && isAllowedSomewhere(account, 'HandleIncidents')) {
    evaluation.push({ href: INCIDENT_REPORT_ADDRESS, text: 'incidentReport', icon: DocumentChartBarIcon });
  }

  if (isAllowedSomewhere(account, 'ManageWorkOrders')) {
    work.push({ href: '/operations/approvals', text: 'approvals', icon: ClipboardDocumentCheckIcon });
    work.push({ href: '/suggestions', text: 'suggestions', icon: PencilSquareIcon });
    upkeep.push({ href: '/maintenance/plans', text: 'maintenancePlans', icon: ArrowPathIcon });
    upkeep.push({ href: '/maintenance/calendar', text: 'maintenanceCalendar', icon: CalendarDaysIcon });
    upkeep.push({ href: PROPOSALS_ADDRESS, text: 'intervals', icon: ClockIcon });
    work.push({ href: '/work-schedule', text: 'workSchedule', icon: CalendarIcon });
    upkeep.push({ href: PROGRAMS_ADDRESS, text: 'inspectionPrograms', icon: QueueListIcon });
    upkeep.push({ href: '/machine-codes', text: 'machineCodes', icon: TagIcon });
  }

  if (isAllowedSomewhere(account, 'ViewAssets')) {
    upkeep.push({ href: MANUALS_ADDRESS, text: 'manuals', icon: BookmarkSquareIcon });
    upkeep.push({ href: '/meters', text: 'meters', icon: PresentationChartLineIcon });
    upkeep.push({ href: '/measurements', text: 'measurements', icon: AdjustmentsHorizontalIcon });
    upkeep.push({ href: '/channels', text: 'channels', icon: CpuChipIcon });
    upkeep.push({ href: '/machine-devices', text: 'machineDevices', icon: LinkIcon });
    upkeep.push({ href: '/machine-events', text: 'machineEvents', icon: SignalIcon });
    upkeep.push({ href: '/energy', text: 'energy', icon: LightBulbIcon });
    upkeep.push({ href: RISKS_ADDRESS, text: 'risks', icon: ExclamationTriangleIcon });
    upkeep.push({ href: ANALYSES_ADDRESS, text: 'analyses', icon: DocumentMagnifyingGlassIcon });
  }

  if (isAllowedSomewhere(account, 'ViewWorkOrders') || isAllowedSomewhere(account, 'ViewAssets')) {
    own.push({ href: '/activity', text: 'activity', icon: ListBulletIcon });
  }

  if (account.organizations.length > 1) {
    own.push({ href: '/organizations/select', text: 'organizations', icon: BuildingOffice2Icon });
  }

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

  const groups: NavigationGroup[] = [
    { title: 'main', icon: HomeIcon, items: main },
    { title: 'work', icon: WrenchScrewdriverIcon, items: work },
    { title: 'upkeep', icon: CubeIcon, items: upkeep },
    { title: 'safety', icon: ShieldCheckIcon, items: safety },
    { title: 'supply', icon: ArchiveBoxIcon, items: supply },
    { title: 'evaluation', icon: PresentationChartBarIcon, items: evaluation },
    { title: 'account', icon: UserCircleIcon, items: own },
    { title: 'administration', icon: Cog6ToothIcon, items: administration },
  ];
  return groups.filter(({ items }) => items.length > 0);
}

/** Pages that are reached from another page, with the entry of that page. Their own address does not lie below it. */
const REACHED_FROM: Readonly<Record<string, string>> = {
  '/budgets': COSTS_ADDRESS,
  '/cleaning/programs': '/cleaning/rounds',
  '/inspection-programs': '/inspection-rounds',
  '/outside-people/conflicts': '/workforce',
  '/ready-forms': PROCEDURES_ADDRESS,
  '/security/routes': PATROLS_ADDRESS,
  '/stock/proposals': WAREHOUSES_ADDRESS,
  '/stock/slow': WAREHOUSES_ADDRESS,
  '/stock/window-needs': WAREHOUSES_ADDRESS,
};

const isAtOrBelow = (pathname: string, href: string) => pathname === href || (href !== '/' && pathname.startsWith(`${href}/`));

/** The entry to which a page belongs. A page below it, such as one work order, has no entry of its own and is found under the longest address. */
export function entryOf(groups: readonly NavigationGroup[], pathname: string): string | undefined {
  const entries = groups.flatMap(({ items }) => items.map(({ href }) => href));
  const own = entries.filter((href) => isAtOrBelow(pathname, href)).sort((one, other) => other.length - one.length)[0];
  const from = Object.entries(REACHED_FROM).find(([address]) => isAtOrBelow(pathname, address))?.[1];
  return own ?? entries.find((href) => href === from);
}
