import { expect, test, type Page } from '@playwright/test';
import { onAnnualBudgets, onScenario, YEAR_PLAN } from '../test/annualBudgets';
import { onAssetLife } from '../test/assetLife';
import { BOOSTER, MOTOR, SCRAPPED } from '../test/assets';
import { LEAK_DRAFT, REFUSED_DRAFT } from '../test/assistance';
import { BY_HAND, COUNTING, SILENT, TAKEN_OFF } from '../test/channels';
import { MAKE_UP, MISSED_CLEANING, MORNING_CLEANING, WAITING_CLEANING } from '../test/cleaning';
import { LDAP, OIDC } from '../test/connections';
import { OUTSIDE, RESTING, VESSEL, YEARLY } from '../test/controls';
import { onCosts, PLANNING_COSTS } from '../test/costs';
import { MORNING_VIEW, MY_NOTES } from '../test/dashboards';
import { NOISE, WASTE_WATER } from '../test/environment';
import { problem } from '../test/fakeApi';
import { CAN_ON_SITE, HIDDEN_VISIT, MY_VISIT } from '../test/fieldService';
import { FINDING_LIST, PROGRAM } from '../test/findings';
import { HEATING_PUMP } from '../test/gallery';
import { GUEST_CODE, TRACKING_KEY } from '../test/guests';
import { ACCEPTED_RUN, COLD_RUN, REJECTED_RUN, REPORT_RUN, ROUND_RUN, WAITING_RUN } from '../test/insights';
import { FAILED, OPEN } from '../test/inspections';
import { CLOSED_LINK, PURCHASING_LINK } from '../test/integrations';
import { CODE } from '../test/invitations';
import { LINK_CODE, PROOF_CODE } from '../test/joining';
import { REVOKED_CODE } from '../test/labels';
import { BUILDING, FLOOR, ROOM, SITE } from '../test/locations';
import { ACTIVE_PLAN, DRAFT_PLAN, MOVED_PERIOD, onMaintenance, SUSPENDED_PLAN } from '../test/maintenance';
import { MANUAL_ANSWERS, MANUAL_ROWS } from '../test/manuals';
import { COLD_STORE, PRESSURE } from '../test/measurements';
import { BORA } from '../test/members';
import { DIRECT } from '../test/messages';
import { CYCLES, HEAT } from '../test/meters';
import { ATTEMPT, REGISTRATION_CODE } from '../test/onboarding';
import { CATALOG, DISMISSED, MAIN_STORE, PROPOSAL, SMALL_SEAL } from '../test/parts';
import { administrator, NORTH } from '../test/people';
import { DRAFT_PERMIT, HOT_WORK, OWN_PERMIT, REVIEWED_PERMIT, SUSPENDED_PERMIT } from '../test/permits';
import { ALL_PILOTS } from '../test/pilots';
import { PUMP_ROUND } from '../test/procedures';
import { APPROVING, DRAFT, onPurchases } from '../test/purchasing';
import { HOLD_LIST } from '../test/quality';
import { COMPLETED_WORK } from '../test/reportCatalogue';
import { MY_RUN } from '../test/reportSchedules';
import { POS_ITEM, POS_REQUEST } from '../test/requestCatalog';
import { LEAK, REFUSED } from '../test/requests';
import { RESULT_CODE } from '../test/results';
import { ALL_PROPOSALS, ALL_RISKS } from '../test/risks';
import { FINISHED_ROUND, MISSED_ROUND, MORNING, WAITING_ROUND } from '../test/rounds';
import {
  ACCEPTED_HANDOVER, MISSED_PATROL, NIGHT_ROUTE, OPEN_INCIDENT, RESOLVED_INCIDENT, WAITING_HANDOVER, WAITING_PATROL,
} from '../test/security';
import { FILTER_CHANGE } from '../test/templates';
import { forAdministrator, RUNNING, SAMPLES } from '../test/trial';
import { COMPLETED, JOBS_OF_WORK, onPortal, OTHER_OFFER, PUMP_CARE, RETURNED, SENT_ORDER, SUBMITTED } from '../test/vendors';
import { CLEANING, INSPECTION } from '../test/workCatalog';
import { CAN, DRIP, JOB, PUMP_CHECK } from '../test/workOrders';
import { WATER_RULE } from '../test/workflows';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, expectRoomForValues, open, server } from './app';

const LOCALES = ['en', 'tr', 'de', 'fr', 'es'];
const PUBLIC = [
  '/sign-in', '/forgot-password', '/reset-password', '/verify-email',
  '/invitations', '/invitations/accept', `/invitations/accept#code=${CODE}`, '/invitations/phone', `/invitations/phone#code=${CODE}`,
  '/register', `/register/confirm#code=${REGISTRATION_CODE}`, `/organizations/new?attempt=${ATTEMPT}`,
  '/join', `/join#code=${LINK_CODE}`, `/join/request#code=${PROOF_CODE}`,
  '/guest/requests/new', `/guest/requests/new#code=${GUEST_CODE}`, '/guest/requests/status', `/guest/requests/status#key=${TRACKING_KEY}`,
  '/guest/results', `/guest/results#code=${RESULT_CODE}`,
];
const PRIVATE = [
  '/', '/menu', '/organizations/select', '/profile', '/profile/security', '/profile/data', '/profile/location-sharing', '/notifications', '/profile/notifications', '/messages', `/messages/${DIRECT.id}`, '/admin/authentication',
  `/admin/authentication?connection=${OIDC.id}`, `/admin/authentication?connection=${LDAP.id}`,
  '/locations', '/locations?search=R204', '/locations/new', `/locations/new?parent=${BUILDING.id}`, `/locations/${FLOOR.id}`,
  ...['below', 'assets', 'openWork', 'pastWork', 'files', 'history'].map((tab) => `/locations/${BUILDING.id}?tab=${tab}`),
  ...[SITE, BUILDING, ROOM].map(({ id }) => `/locations/${id}/label`),
  `/locations/${ROOM.id}`, '/admin/authentication?connection=new', '/admin/members', '/admin/members?role=Planner&page=2', '/admin/roles',
  '/admin/permissions', `/admin/permissions?type=${INSPECTION.id}&limit=limited&page=2`,
  '/admin/departments', '/admin/departments?search=el&state=active', '/admin/teams', '/admin/teams?page=2',
  '/assets', '/assets?search=pump&status=Running&criticality=High&state=active&page=2', '/assets/critical', '/assets/new',
  `/assets/new?copyOf=${BOOSTER.id}`, `/assets/${BOOSTER.id}`, `/assets/${BOOSTER.id}?tab=service`, `/assets/${BOOSTER.id}?tab=parts`,
  `/assets/${BOOSTER.id}?tab=files`, `/assets/${BOOSTER.id}?tab=history`, `/assets/${SCRAPPED.id}`, `/assets/${BOOSTER.id}/edit`,
  `/assets/${BOOSTER.id}/label`, `/assets/${SCRAPPED.id}/label`, `/assets/${BOOSTER.id}/downtime`, `/assets/${MOTOR.id}/downtime`, `/assets/${BOOSTER.id}/health`, `/assets/${BOOSTER.id}/production`, `/assets/${MOTOR.id}/health`,
  ...['', '?page=2', '/new', ...ALL_PILOTS.map(({ id }) => `/${id}`)].map((part) => `/assets/${MOTOR.id}/condition-pilots${part}`), `/assets/${BOOSTER.id}/condition-pilots`,
  `/assets/${BOOSTER.id}/signals`, '/reports/critical-assets', '/scan', `/q/${REVOKED_CODE}`,
  '/admin/categories', '/admin/categories?state=inactive&page=2',
  '/admin/request-catalog', '/admin/request-catalog?search=pos&state=active&page=2', '/admin/request-catalog?tab=categories',
  ...['', '/draft', '/preview'].map((part) => `/admin/request-catalog/${POS_ITEM.id}${part}`), `/portal/requests/${POS_REQUEST.id}`,
  ...['', '/preview', '/versions/2'].map((part) => `/admin/request-routing${part}`),
  '/admin/request-categories', '/admin/request-categories?state=inactive&page=2', '/admin/work-types', '/admin/work-types?state=inactive&page=2',
  `/admin/work-types/${CLEANING.id}/rules`, '/admin/work-permit-types', `/admin/work-permit-types/${HOT_WORK.id}`,
  '/admin/calendars', '/admin/sla', '/admin/escalations',
  '/admin/workflows', '/admin/workflows?tab=roles', '/admin/workflows?tab=states', `/admin/workflows/${WATER_RULE.id}`, `/admin/workflows/${WATER_RULE.id}?page=2`,
  '/admin/closure-codes', '/admin/closure-codes?state=inactive&page=2', '/admin/failure-modes', '/admin/failure-modes?state=inactive&page=2',
  '/admin/templates', '/admin/templates?state=inactive&page=2',
  '/procedures', '/procedures?state=Archived&page=2', `/procedures/${PUMP_ROUND.id}`, `/procedures/${PUMP_ROUND.id}/edit`,
  `/procedures/${PUMP_ROUND.id}/preview`, `/procedures/${PUMP_ROUND.id}/preview?version=1`, '/forms',
  '/ready-forms', '/ready-forms?equipmentKind=pump&language=de', `/ready-forms/${HEATING_PUMP.code}?language=fr`,
  '/portal/requests', '/portal/requests/new', `/portal/requests/new?asset=${BOOSTER.id}`, `/portal/requests/new?location=${BUILDING.id}`, `/portal/requests/new?location=${ROOM.id}`,
  `/portal/requests/${LEAK.id}`,
  `/portal/requests/${REFUSED.id}`, '/operations/approvals', '/operations/approvals?age=3&page=2',
  '/inspections', `/inspections?show=mine&status=Late&site=${SITE.id}&page=2`, '/inspections/new', `/inspections/${OPEN.id}`, `/inspections/${FAILED.id}`,
  `/inspections/${FAILED.id}/result`, '/quality-holds', `/quality-holds?status=Rejected&site=${SITE.id}&page=2`,
  ...HOLD_LIST.map(({ id }) => `/quality-holds/${id}`), `/procedures/${PUMP_ROUND.id}/hold-rule`,
  '/inspection-rounds', `/inspection-rounds?show=mine&status=Late&program=${MORNING.id}&page=2`,
  ...[WAITING_ROUND, FINISHED_ROUND, MISSED_ROUND].map(({ id }) => `/inspection-rounds/${id}`),
  '/inspection-programs', '/inspection-programs/new', `/inspection-programs/${MORNING.id}`, `/inspection-programs/${MORNING.id}/edit`,
  '/reports/inspections', `/reports/inspections?by=Program&program=${MORNING.id}&count=inspections&from=2027-01-04&to=2027-01-17`,
  '/work-orders', '/work-orders?show=MyTeams&dueFrom=2027-01-04&page=2', '/work-orders?view=board&priority=High', '/work-orders?week=2027-01-04',
  `/work-orders?measure=Overdue&type=${INSPECTION.id}&from=2027-01-04&to=2027-01-05`, '/work-orders/new', `/work-orders/new?asset=${BOOSTER.id}`, `/work-orders/new?location=${BUILDING.id}`,
  `/work-orders/new?template=${FILTER_CHANGE.id}&location=${BUILDING.id}`,
  `/work-orders/${PUMP_CHECK.id}`, `/work-orders/${PUMP_CHECK.id}/edit`, `/work-orders/${DRIP.id}`,
  '/environment/obligations', `/environment/obligations?medium=Water&missing=yes&site=${SITE.id}&page=2`,
  ...[WASTE_WATER, NOISE].map(({ item }) => `/environment/obligations/${item.id}`),
  '/environment/obligations/new', `/environment/obligations/${WASTE_WATER.item.id}/edit`,
  `/environment/obligations/${WASTE_WATER.item.id}?status=Missing&page=2`,
  '/work-permits', `/work-permits?search=pump&status=Suspended&type=${HOT_WORK.id}&site=${SITE.id}&page=2`,
  ...[REVIEWED_PERMIT, DRAFT_PERMIT, OWN_PERMIT, SUSPENDED_PERMIT].map(({ item }) => `/work-permits/${item.id}`),
  '/suggestions', '/suggestions?state=Rejected', '/suggestions/new',
  `/suggestions/${LEAK_DRAFT.id}`, `/suggestions/${LEAK_DRAFT.id}/edit`, `/suggestions/${REFUSED_DRAFT.id}`,
  `/insights/new?measurement=${COLD_STORE.measurement.id}`, `/insights/new?inspection=${FAILED.id}`, `/insights/new?report=${COMPLETED_WORK.id}&site=${SITE.id}`,
  ...[COLD_RUN, WAITING_RUN, ROUND_RUN, REPORT_RUN, ACCEPTED_RUN, REJECTED_RUN].map(({ id }) => `/insights/${id}`),
  '/findings', '/findings?queue=Overdue&severity=High&mine=true&page=2', `/findings?queue=WaitingSignature&site=${SITE.id}&program=${PROGRAM.id}`,
  '/findings?queue=MissingEvidence', ...FINDING_LIST.map(({ id }) => `/findings/${id}`), '/admin/finding-rule', '/admin/location-sharing',
  '/maintenance/plans', '/maintenance/plans?search=pump&state=Active&page=2', '/maintenance/plans/new', `/maintenance/plans/new?asset=${BOOSTER.id}`,
  ...[ACTIVE_PLAN, SUSPENDED_PLAN, DRAFT_PLAN].map(({ id }) => `/maintenance/plans/${id}`), `/maintenance/plans/${ACTIVE_PLAN.id}/edit`,
  `/maintenance/plans/${ACTIVE_PLAN.id}/periods/${MOVED_PERIOD.periodOn}`,
  ...['week', 'month', 'list'].map((view) => `/maintenance/calendar?view=${view}&day=2027-01-20`), `/assets/${BOOSTER.id}?tab=maintenance`,
  '/manuals', '/manuals?search=pump&state=active&page=2', ...MANUAL_ROWS.map(({ id }) => `/manuals/${id}`),
  ...MANUAL_ANSWERS.map(({ id }) => `/manual-suggestions/${id}`),
  '/meters', '/meters?search=pump&overdue=yes', '/meters/new', `/meters/new?asset=${BOOSTER.id}`,
  ...[CYCLES, HEAT].map(({ meter }) => `/meters/${meter.id}`), `/meters/${CYCLES.meter.id}/edit`,
  ...['day', 'week', 'month'].map((view) => `/work-schedule?view=${view}&day=2027-01-20`), '/work-schedule?by=status&day=2027-01-20',
  `/work-schedule?person=${CAN.id}&day=2027-01-20`, '/workforce', '/outside-people/conflicts', '/workforce?by=person&also=Postponed,InReview,WaitingForApproval,Rejected',
  ...['work', 'people', 'shifts', 'skills', 'zones', 'leave', 'affected', 'assignment', 'own'].map((tab) => `/workforce?tab=${tab}`),
  '/cleaning/rounds', `/cleaning/rounds?show=mine&status=Late&site=${SITE.id}&program=${MORNING_CLEANING.id}&page=2`,
  ...[WAITING_CLEANING, MAKE_UP, MISSED_CLEANING].map(({ id }) => `/cleaning/rounds/${id}`),
  '/cleaning/programs', '/cleaning/programs/new', `/cleaning/programs/new?site=${SITE.id}`,
  `/cleaning/programs/${MORNING_CLEANING.id}`, `/cleaning/programs/${MORNING_CLEANING.id}/edit`,
  '/field-service', `/field-service?source=Phone&priority=High&site=${SITE.id}&page=2`, '/field-service?tab=day&day=2027-01-20',
  '/field-service?tab=mine', '/field-service?tab=mine&view=Past', '/field-service/calls/new', `/field-service/calls/${PUMP_CHECK.id}`,
  ...[MY_VISIT, CAN_ON_SITE, HIDDEN_VISIT].map(({ id }) => `/field-service/visits/${id}`),
  '/checks', '/checks?type=SafetyTest&state=Overdue&mine=true&page=2', `/checks?view=certificates&site=${SITE.id}`, '/checks?view=certificates&ending=true',
  '/checks?view=measurements&outside=true', '/checks?view=lastControls', ...[YEARLY, OUTSIDE, RESTING].map(({ id }) => `/checks/controls/${id}`),
  `/checks/certificates/${VESSEL.id}`, `/assets/${BOOSTER.id}?tab=compliance`,
  '/machine-codes', '/machine-codes?named=no', '/machine-devices', `/machine-devices?site=${SITE.id}`,
  '/machine-events', '/machine-events?review=open',
  '/reliability', '/reliability?kind=FailureTrend&confidence=Low&state=ended&page=2', ...ALL_RISKS.map(({ id }) => `/reliability/risks/${id}`),
  '/reliability/intervals', '/reliability/intervals?state=Rejected&page=2', ...ALL_PROPOSALS.map(({ id }) => `/reliability/intervals/${id}`),
  '/reliability/analyses', '/reliability/analyses?state=inactive&page=2',
  '/energy', '/channels', '/channels/new', ...[COUNTING, BY_HAND, SILENT, TAKEN_OFF].map(({ channel }) => `/channels/${channel.id}`),
  `/channels/${COUNTING.channel.id}/edit`, `/channels/new?from=${TAKEN_OFF.channel.id}`,
  '/measurements', '/measurements?search=cold&alarm=yes&from=2026-12-01', '/measurements/new', `/measurements/new?location=${BUILDING.id}`,
  ...[COLD_STORE, PRESSURE].map(({ measurement }) => `/measurements/${measurement.id}`), `/measurements/${COLD_STORE.measurement.id}/edit`,
  `/assets/${BOOSTER.id}?tab=measurements`, `/locations/${BUILDING.id}?tab=measurements`,
  ...['', '?view=cards', '?view=groups&by=Warehouse', '?category=Seals&state=active&page=2', '/new', ...CATALOG.map(({ id }) => `/${id}`)].map((part) => `/parts${part}`),
  `/parts/${SMALL_SEAL.id}?tab=supply&store=${MAIN_STORE.id}&quantity=10`, ...['supply', 'stock', 'movements', 'serials', 'files'].map((tab) => `/parts/${SMALL_SEAL.id}?tab=${tab}`), `/parts/${SMALL_SEAL.id}/edit`,
  '/warehouses', ...['stock', 'movements', 'reservations', 'bins', 'source'].map((tab) => `/warehouses/${MAIN_STORE.id}?tab=${tab}`),
  '/stock/proposals', '/stock/proposals?decision=Open', ...[PROPOSAL, DISMISSED].map(({ id }) => `/stock/proposals/${id}`), '/stock/slow?days=365',
  '/quick-parts', '/stock/window-needs', `/stock/window-needs?site=${SITE.id}&from=2027-01-04&to=2027-01-10`,
  '/dashboard', `/dashboard?site=${SITE.id}&from=2027-01-04&to=2027-01-05`,
  '/reports/cleaning', `/reports/cleaning?site=${SITE.id}&from=2027-01-04&to=2027-01-17`, '/reports/cleaning?from=2027-01-17&to=2027-01-04',
  '/reports', '/reports?search=no-such-report', `/reports/${COMPLETED_WORK.id}?dimension=Site`, `/reports/${COMPLETED_WORK.id}?dimension=Day`,
  '/reports/operations', '/reports/operations/OP01', '/reports/operations/OP03', '/reports/operations/OP01/works?figure=Completed&row=main-inspection', '/reports/schedules', '/reports/schedules?tab=deliveries', `/reports/runs/${MY_RUN.id}`,
  '/dashboards', '/dashboards/new', `/dashboards/${MORNING_VIEW.id}`, `/dashboards/${MORNING_VIEW.id}/edit`, `/dashboards/${MY_NOTES.id}`,
  '/reports/work-orders', `/reports/work-orders?person=${CAN.id}&measure=Overdue&priority=High&from=2027-01-04&to=2027-01-05&page=2`,
  '/security/patrols', `/security/patrols?show=mine&status=Late&site=${SITE.id}&route=${NIGHT_ROUTE.id}&page=2`,
  ...[WAITING_PATROL, MISSED_PATROL].map(({ id }) => `/security/patrols/${id}`),
  '/security/routes', '/security/routes/new', `/security/routes/new?site=${SITE.id}`, `/security/routes/${NIGHT_ROUTE.id}`,
  `/security/routes/${NIGHT_ROUTE.id}/edit`, '/security/incidents', `/security/incidents?status=Open&severity=High&site=${SITE.id}&page=2`,
  ...[OPEN_INCIDENT, RESOLVED_INCIDENT].map(({ id }) => `/security/incidents/${id}`),
  '/security/handovers', ...[WAITING_HANDOVER, ACCEPTED_HANDOVER].map(({ id }) => `/security/handovers/${id}`),
  '/dispatch/live', `/dispatch/live?site=${SITE.id}`,
  '/security/visitors', `/security/visitors?presence=present&site=${SITE.id}`,
  '/reports/patrols', `/reports/patrols?site=${SITE.id}&from=2027-01-04&to=2027-01-17`, '/reports/incidents', '/reports/incidents?from=2027-01-17&to=2027-01-04',
  '/activity', `/activity?person=${BORA.id}&today=true&page=2`,
  '/field/my-jobs', `/field/my-jobs/${JOB.id}`, `/field/my-jobs/${PUMP_CHECK.id}`,
  '/admin/organization', '/admin/imports', '/settings/translations', '/settings/translations?tab=glossary',
  '/settings/translations?tab=review', '/settings/assistance',
  '/admin/invitations', '/admin/invitations?status=Pending&page=2',
  '/admin/guest-links', '/admin/join-requests', '/admin/join-requests?status=Pending&page=2',
  '/admin/personal-data', '/admin/personal-data?status=Open&page=2',
  '/vendors', '/vendors?search=pump&state=active&page=2', '/vendors/new', `/vendors/${PUMP_CARE.id}`, `/vendors/${PUMP_CARE.id}/edit`,
  ...['contracts', 'documents', 'access', 'jobs'].map((tab) => `/vendors/${PUMP_CARE.id}?tab=${tab}`),
  '/integrations', '/integrations?page=2', '/integrations/events', '/integrations/events?state=Applied', '/integrations/deliveries', '/integrations/sku-reviews?state=Open',
  '/integrations/people',
  `/integrations/${PURCHASING_LINK.id}`, `/integrations/${CLOSED_LINK.id}`,
  '/trial', '/trial/evidence', '/trial/form', '/trial/table', '/no-such-page',
];

/** A trial that runs, with samples. Then its page is at its longest, and a notice stands above every page. */
const RUNNING_TRIAL = { [`GET /orgs/${NORTH.id}/entitlement`]: () => forAdministrator(RUNNING, { samples: SAMPLES }) };
/** In every language: the way to the site with the samples. */
const samplesOf = (page: Page) => page.getByRole('main').locator(`a[href="/locations/${SITE.id}"]`);

async function expectGoodScreen(page: Page) {
  await expectAccessible(page);

  await page.emulateMedia({ colorScheme: 'dark' });
  await expectAccessible(page);

  await page.setViewportSize(NARROW_SCREEN);
  await expectNoSidewaysScroll(page);
  await expectAccessible(page);

  // The same as 200% text in the settings of the browser.
  await page.addStyleTag({ content: 'html { font-size: 200% }' });
  await expectNoSidewaysScroll(page);
}

/** The pages of a person of a vendor: the own jobs and orders, one with everything on it, one that is closed, and the own account. */
const FROM_OUTSIDE = [
  '/vendor/jobs', `/vendor/jobs/${RETURNED.id}`, `/vendor/jobs/${OTHER_OFFER.id}`, '/vendor/orders', `/vendor/orders/${SENT_ORDER.id}`,
  '/profile', '/profile/security', '/profile/data', '/profile/location-sharing',
];

const visitor = () => server().on({ 'GET /me': problem(401, 'auth.required') });

for (const path of [...PUBLIC, ...PRIVATE]) {
  const api = () => (PUBLIC.includes(path) ? visitor() : server());

  test(`${path} is accessible and fits on a narrow screen with large text`, async ({ page }) => {
    await open(page, path, api());
    await expectGoodScreen(page);
  });
}

/** The pages of the purchases, for a person who may do everything there. */
const PURCHASES = [
  '/purchasing', '/purchasing?state=Open&page=2', `/purchasing?part=${SMALL_SEAL.id}`, '/purchasing/queues',
  `/purchasing/comparison?site=${SITE.id}&part=${SMALL_SEAL.id}&quantity=10`, '/purchasing/offers', '/purchasing/offers/new',
  '/purchasing/orders', '/purchasing/orders?state=Draft&page=2', `/purchasing/orders/${DRAFT.id}`, `/purchasing/orders/${DRAFT.id}/edit`,
  `/purchasing/orders/new?site=${SITE.id}&part=${SMALL_SEAL.id}&vendor=${PUMP_CARE.id}&quantity=10`,
];

for (const path of PURCHASES) {
  test(`${path} is accessible and fits on a narrow screen with large text`, async ({ page }) => {
    await open(page, path, onPurchases(server()).on({ 'GET /me': administrator({ permissions: APPROVING }) }));
    await expectGoodScreen(page);
  });
}

/** The pages of the costs, for a person who may do everything there. */
const COST_PAGES = [
  '/costs', `/costs?kind=Part&site=${SITE.id}&from=2026-12-01&to=2026-12-31&page=2`, `/costs?asset=${BOOSTER.id}`, '/costs?currency=EUR',
  `/assets/${BOOSTER.id}?tab=life`, '/assets/transfers', `/assets/transfers?asset=${BOOSTER.id}&status=Requested`, '/costs/rates', '/ledger-lines', `/ledger-lines?state=Refused&site=${SITE.id}&work=${PUMP_CHECK.id}&page=2`,
  '/budgets', `/budgets?site=${SITE.id}&on=2026-12-01&page=2`,
  '/budgets?tab=annual', `/budgets?tab=annual&site=${SITE.id}&year=2027&page=2`, '/budgets/annual/new',
  `/budgets/annual/${YEAR_PLAN.id}`, `/budgets/annual/${YEAR_PLAN.id}?by=site&site=${SITE.id}`, `/budgets/annual/${YEAR_PLAN.id}?tab=commitments&month=3`,
  `/budgets/annual/${YEAR_PLAN.id}?tab=versions&version=1`, `/budgets/annual/${YEAR_PLAN.id}/edit`,
  '/budgets/scenario', `/budgets/scenario?site=${SITE.id}&from=2027-02-01&to=2028-01-31&plan=${ACTIVE_PLAN.id}&every=4&unit=Month`,
];

for (const path of COST_PAGES) {
  test(`${path} is accessible and fits on a narrow screen with large text`, async ({ page }) => {
    const api = onScenario(onAssetLife(onAnnualBudgets(onCosts(onMaintenance(server())))));
    await open(page, path, api.on({ 'GET /me': administrator({ permissions: PLANNING_COSTS }) }));
    await expectGoodScreen(page);
  });
}

for (const path of FROM_OUTSIDE) {
  test(`${path} of a vendor is accessible and fits on a narrow screen with large text`, async ({ page }) => {
    await open(page, path, onPortal(server(), PUMP_CARE, [RETURNED]));
    await expectGoodScreen(page);
  });
}

test('a work with an outside job is accessible and fits on a narrow screen with large text', async ({ page }) => {
  const jobs = [{ ...COMPLETED, id: OTHER_OFFER.id }, SUBMITTED];
  await open(page, `/work-orders/${PUMP_CHECK.id}`, server().on({ [`GET ${JOBS_OF_WORK}`]: () => jobs }));
  await expect(page.getByRole('button', { name: 'Approve the service' })).toBeVisible();
  await expectGoodScreen(page);
});

test('/trial with a running trial and samples is accessible and fits on a narrow screen with large text', async ({ page }) => {
  await open(page, '/trial', server().on(RUNNING_TRIAL));
  await expect(samplesOf(page)).toBeVisible();
  await expectGoodScreen(page);
});

for (const locale of LOCALES) {
  test(`the longest pages fit on a narrow screen in ${locale}`, async ({ page }) => {
    await page.setViewportSize(NARROW_SCREEN);
    await open(page, `/admin/authentication?connection=${LDAP.id}`, server(locale).on(RUNNING_TRIAL));
    await expect(page.locator('html')).toHaveAttribute('lang', locale);
    await expectNoSidewaysScroll(page);
    await page.goto('/profile/security');
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    await expectNoSidewaysScroll(page);
    await page.goto('/trial');
    await expect(samplesOf(page)).toBeVisible();
    await expectNoSidewaysScroll(page);
  });
}

for (const locale of LOCALES) {
  test(`long labels leave room for their values on a narrow screen in ${locale}, also with large text`, async ({ page }) => {
    await page.setViewportSize(NARROW_SCREEN);
    await open(page, `/admin/authentication?connection=${OIDC.id}`, server(locale));
    await expect(page.locator('html')).toHaveAttribute('lang', locale);
    await expect(page.locator('.astryx-metadata-list dd').first()).toBeVisible();
    await expectNoSidewaysScroll(page);
    // The same as 200% text in the settings of the browser.
    await page.evaluate(() => { document.documentElement.style.fontSize = '200%'; });
    await expectRoomForValues(page);
  });
}
