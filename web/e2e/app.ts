import { AxeBuilder } from '@axe-core/playwright';
import { expect, type Page } from '@playwright/test';
import { ASSETS, BOOSTER, HISTORY, itemOf, MOTOR } from '../test/assets';
import { onAssistance } from '../test/assistance';
import { CALENDARS } from '../test/calendars';
import { CATEGORIES } from '../test/categories';
import { onChannels } from '../test/channels';
import { onCleaning } from '../test/cleaning';
import { LDAP, OIDC } from '../test/connections';
import { onControls } from '../test/controls';
import { onDashboards } from '../test/dashboards';
import { onEnvironment } from '../test/environment';
import { RULE_SETS } from '../test/escalations';
import { FakeApi, problem } from '../test/fakeApi';
import { conflictOf, rulesAnswers } from '../test/fieldRules';
import { onFieldService } from '../test/fieldService';
import { FILES, PHOTO, SETTINGS, STEPS } from '../test/files';
import { onFindings } from '../test/findings';
import { galleryServer } from '../test/gallery';
import { GUEST_LINKS, GUEST_PLACE, GUEST_STATUS } from '../test/guests';
import { importAnswers } from '../test/imports';
import { onInsights } from '../test/insights';
import { answered, evidence, EVIDENCE_IDS, FAILED, INSPECTIONS, inspectionServer, LATE, LEAKING, OPEN, signature, SIGNED } from '../test/inspections';
import { onIntegrations } from '../test/integrations';
import { INVITATIONS, PHONE } from '../test/invitations';
import { LINKS, REQUESTS } from '../test/joining';
import { drawing, LABEL, LABEL_CODE, REVOKED_CODE } from '../test/labels';
import { BUILDING, details, LOCATION_HISTORY, ROOM, SITE, TREE } from '../test/locations';
import { onMachines } from '../test/machines';
import { onMaintenance } from '../test/maintenance';
import { onManuals } from '../test/manuals';
import { onMeasurements } from '../test/measurements';
import { LIMITED_MEMBERS, MEMBERS } from '../test/members';
import { onMessages } from '../test/messages';
import { onMeters } from '../test/meters';
import { NOTIFICATIONS, PREFERENCES } from '../test/notifications';
import { founder, INVITED, TOUR } from '../test/onboarding';
import { onOperationViews } from '../test/operationViews';
import { onParts, STOCK_RIGHTS } from '../test/parts';
import { administrator, NORTH, SOUTH, WHOLE_ORGANIZATION } from '../test/people';
import { onPermits } from '../test/permits';
import { DATA_REQUESTS, OWN_REQUESTS } from '../test/personalData';
import { pilotAnswers } from '../test/pilots';
import { POLICIES } from '../test/policies';
import { LEAKS, procedureServer } from '../test/procedures';
import { onQuality } from '../test/quality';
import { reliabilityAnswers } from '../test/reliability';
import { onReportCatalogue } from '../test/reportCatalogue';
import { onReportSchedules } from '../test/reportSchedules';
import { ACTIVITIES, DASHBOARD, OVERVIEW, REPORT } from '../test/reports';
import { onCatalogAdministration, POS_REQUEST } from '../test/requestCatalog';
import { onRouting } from '../test/requestRouting';
import { LEAK, REFUSED, requestItem, SCANNED, WAITING } from '../test/requests';
import { onResults } from '../test/results';
import { riskAnswers } from '../test/risks';
import { inspectionRounds } from '../test/rounds';
import { onSecurity } from '../test/security';
import { onSharing } from '../test/sharing';
import { DEPARTMENTS, TEAMS } from '../test/teams';
import { FILTER_CHANGE, TEMPLATES } from '../test/templates';
import { onTranslations } from '../test/translations';
import { onVendors } from '../test/vendors';
import { BUSY_DAY, DISTRIBUTION, HANDOVER_REQUEST, REFUSED_SUPPORT, WAITING_SUPPORT } from '../test/workBoard';
import { CLEANING, CLOSURE_CODES, REQUEST_CATEGORIES, WORK_TYPES } from '../test/workCatalog';
import { BY_HAND, CAN, DRIP, ECE, JOB, MEASURED, PUMP_CHECK, RUNNING, sideRoutes, WORK_HISTORY, workItem } from '../test/workOrders';
import { workflowAnswers } from '../test/workflows';
import { onWorkforce } from '../test/workforce';

const PROVIDERS = `/orgs/${NORTH.id}/auth-providers`;

const LOCATIONS = `/orgs/${NORTH.id}/locations`;

/** One inspection with everything that a question can show, and one that has ended. */
const FILLED = inspectionServer({ answers: [answered(LEAKING)], pieces: [
  evidence(0, { note: 'Wet below the seal' }), evidence(1, { fieldId: SIGNED, signature: signature(false) }), evidence(2, { fieldId: SIGNED, signature: signature(true) }),
  evidence(3, { originalId: evidence(0).id, marks: [
    { kind: 'Arrow', color: 'Red', x: 0.2, y: 0.2, toX: 0.8, toY: 0.2 }, { kind: 'Text', color: 'White', x: 0.5, y: 0.5, words: 'Leak' },
  ] }),
] });
const FINISHED = inspectionServer({ item: FAILED, answers: [answered(LEAKING)], pieces: [evidence(0)], more: {
  handedInByName: CAN.name,
  result: { score: 66.67, points: 20, highestPoints: 30, failedFieldIds: [LEAKS], criticalFieldIds: [LEAKS], isNonconforming: true },
} });

/** A small drawing that stands for every picture. */
/** The narrowest screen that every page has to fit on. */
export const NARROW_SCREEN = { width: 320, height: 740 };
/** From this width on, the menu stands at the side of the page. */
const MENU_AT_THE_SIDE = 768;

export const picture = () => new Response(
  '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1 1"><rect width="1" height="1" fill="teal"/></svg>',
  { headers: { 'Content-Type': 'image/svg+xml' } },
);

/** An organization with data on every page. */
export function server(locale = 'en') {
  const person = administrator({ organizations: [NORTH, SOUTH], permissions: [
    ...WHOLE_ORGANIZATION, ...STOCK_RIGHTS, ...([
      'ViewReports', 'HandleIncidents', 'ManageVisitors', 'RequestWorkPermits', 'ApproveWorkPermits', 'StartWorkPermits',
      'ApproveEnvironmentLimits', 'ViewLiveLocations', 'ManageIntegrations',
    ] as const).map((permission) => ({ permission, facilityIds: null })),
  ] });
  const api = new FakeApi({
    'GET /me': { ...person, user: { ...person.user, locale } },
    'GET /profile': { displayName: person.user.displayName, email: person.user.email, locale, timeZone: null, version: 1 },
    'GET /profile/phone': { isAvailable: true, number: PHONE, isConfirmed: false },
    'GET /profile/security': { hasPassword: true, emailVerified: false, mfaEnabled: true, recoveryCodesLeft: 4 },
    'GET /profile/identities': () => [],
    [`GET /orgs/${NORTH.id}/notifications`]: () => ({ items: NOTIFICATIONS, total: 60 }),
    [`GET /orgs/${NORTH.id}/notification-preferences`]: () => PREFERENCES,
    'POST /auth/providers/discover': { providers: [] },
    [`GET ${PROVIDERS}`]: () => [OIDC, LDAP],
    [`GET ${LOCATIONS}/tree`]: () => TREE,
    [`GET /orgs/${NORTH.id}/members`]: () => ({ items: MEMBERS, total: 60 }),
    [`GET /orgs/${NORTH.id}/work-type-grants`]: () => ({ items: LIMITED_MEMBERS, total: 60 }),
    [`GET /orgs/${NORTH.id}/departments`]: () => ({ items: DEPARTMENTS, total: 60 }),
    [`GET /orgs/${NORTH.id}/teams`]: () => ({ items: TEAMS, total: 60 }),
    ...workflowAnswers(),
    [`GET /orgs/${NORTH.id}/asset-categories`]: () => ({ items: CATEGORIES, total: 60 }),
    [`GET /orgs/${NORTH.id}/request-categories`]: () => ({ items: REQUEST_CATEGORIES, total: 60 }),
    [`GET /orgs/${NORTH.id}/work-order-templates`]: () => ({ items: TEMPLATES, total: 60 }),
    [`GET /orgs/${NORTH.id}/work-order-templates/${FILTER_CHANGE.id}`]: FILTER_CHANGE,
    ...procedureServer().routes,
    ...inspectionRounds(),
    ...galleryServer().routes,
    [`GET /orgs/${NORTH.id}/sla/calendars`]: () => ({ items: CALENDARS, total: CALENDARS.length }),
    [`GET /orgs/${NORTH.id}/sla/policies`]: () => ({ items: POLICIES, total: POLICIES.length }),
    [`GET /orgs/${NORTH.id}/escalation-rule-sets`]: () => ({ items: RULE_SETS, total: RULE_SETS.length }),
    [`GET /orgs/${NORTH.id}/closure-codes`]: () => ({ items: CLOSURE_CODES, total: 60 }),
    [`GET /orgs/${NORTH.id}/work-types`]: () => ({ items: WORK_TYPES, total: 60 }),
    ...rulesAnswers(CLEANING.id),
    [`GET /orgs/${NORTH.id}/field-rules/conflicts`]: () => [conflictOf(CLEANING)],
    ...importAnswers(),
    ...reliabilityAnswers(),
    ...riskAnswers(),
    ...pilotAnswers(),
    [`GET /orgs/${NORTH.id}/invitations/options`]: () => ({ byPhone: true }),
    [`GET /orgs/${NORTH.id}/invitations`]: () => ({ items: INVITATIONS, total: 60 }),
    'GET /profile/data-requests': { items: OWN_REQUESTS, total: 60 },
    [`GET /orgs/${NORTH.id}/personal-data-requests`]: () => ({ items: DATA_REQUESTS, total: 60 }),
    [`GET /orgs/${NORTH.id}/join-requests`]: () => ({ items: REQUESTS, total: 60 }),
    [`GET /orgs/${NORTH.id}/join-links`]: () => ({ items: LINKS, total: 60 }),
    [`GET /orgs/${NORTH.id}/guest-links`]: () => ({ items: GUEST_LINKS, total: 60 }),
    'POST /guest/requests/preview': () => GUEST_PLACE,
    'POST /guest/requests/status': () => GUEST_STATUS,
    'GET /registration': () => ({ isOpen: true }),
    'POST /registration/preview': { email: 'gul@mail.test', hasAccount: false },
    'GET /onboarding': () => founder({ invitations: [INVITED] }),
    'POST /join/preview': { organization: NORTH.name, facility: SITE.name, hasAccount: false, offersPhone: true },
    [`GET /orgs/${NORTH.id}/settings`]: () => SETTINGS,
    [`GET /orgs/${NORTH.id}/settings/setup-steps`]: () => STEPS,
    [`GET /orgs/${NORTH.id}/settings/setup-tour`]: () => TOUR,
    [`GET /orgs/${NORTH.id}/settings/logo`]: picture,
    [`GET /orgs/${NORTH.id}/files/${PHOTO.id}/thumbnail`]: picture,
    ...Object.fromEntries([PHOTO.id, ...EVIDENCE_IDS].map((id) => [`GET /orgs/${NORTH.id}/files/${id}/content`, picture])),
    [`GET /orgs/${NORTH.id}/link-requests`]: () => [{
      id: '0199b3a0-0000-7000-8000-0000000000e1', providerId: OIDC.id, providerName: OIDC.name, subjectId: 's-1',
      email: 'c.demir@north.test', displayName: 'Can Demir', expiresAt: '2026-12-31T08:00:00Z',
    }],
  });
  for (const { id } of [OIDC, LDAP]) {
    api.on({
      [`GET ${PROVIDERS}/${id}/events`]: () => [
        { id: '1', action: 'provider.test_passed', actorUserId: null, occurredAt: '2026-12-24T09:00:00Z' },
      ],
      [`GET ${PROVIDERS}/${id}/identities`]: () => [{
        id: '0199b3a0-0000-7000-8000-0000000000d1', userId: person.user.id, displayName: 'Can Demir', email: 'can.demir@north.test',
        subjectId: 'e7a1', createdAt: '2026-12-20T08:00:00Z',
      }],
    });
  }
  for (const item of TREE) {
    api.on({
      [`GET ${LOCATIONS}/${item.id}`]: () => details(item),
      [`GET ${LOCATIONS}/${item.id}/deactivation-impact`]: () => ({ activeLocations: 2, activeAssets: 1 }),
      [`GET ${LOCATIONS}/${item.id}/work`]: () => ({ items: [PUMP_CHECK, DRIP].map(workItem), total: 60 }),
      [`GET ${LOCATIONS}/${item.id}/history`]: () => ({ items: LOCATION_HISTORY, total: 60 }),
      [`GET ${LOCATIONS}/${item.id}/files`]: () => ({ items: FILES, total: 60 }),
      [`GET ${LOCATIONS}/${item.id}/labels/current`]: () => (item === SITE ? undefined : LABEL),
      [`GET ${LOCATIONS}/${item.id}/labels/current/svg`]: drawing,
    });
  }
  for (const category of CATEGORIES) {
    api.on({ [`GET /orgs/${NORTH.id}/asset-categories/${category.id}`]: () => category });
  }
  const requests = `/orgs/${NORTH.id}/requests`;
  api.on({
    [`GET ${requests}/mine`]: () => ({ items: [LEAK, REFUSED].map(requestItem), total: 60 }),
    [`GET ${requests}/locations`]: () => ({ items: [{ id: SITE.id, facilityId: SITE.id, kind: 'Facility', path: [SITE.name] }], total: 1 }),
    [`GET ${requests}/locations/${BUILDING.id}`]: () => ({
      id: BUILDING.id, facilityId: SITE.id, kind: 'Building', path: [SITE.name, BUILDING.name],
    }),
    [`GET ${requests}/locations/${ROOM.id}`]: () => problem(404, 'not_found'),
    [`GET ${requests}/assets/${BOOSTER.id}`]: () => SCANNED,
    [`GET /orgs/${NORTH.id}/approvals`]: () => ({ items: [WAITING], total: 60 }),
  });
  for (const request of [LEAK, REFUSED, POS_REQUEST]) {
    api.on({ [`GET ${requests}/mine/${request.id}`]: () => request });
    for (const { id } of request.files) {
      api.on({ [`GET /orgs/${NORTH.id}/files/${id}/thumbnail`]: picture });
    }
  }
  const work = `/orgs/${NORTH.id}/work-orders`;
  api.on({ [`GET ${work}`]: () => {
    // The page of a technician reads its list to the end, so there the number has to be true.
    const query = new URLSearchParams(api.asked(`GET ${work}`).at(-1));
    const isOwn = query.get('group') === 'AssignedToMe';
    if (isOwn && query.has('measure')) return { items: [], total: 0 };
    return { items: [PUMP_CHECK, DRIP].map(workItem), total: isOwn ? 2 : 60 };
  } });
  api.on({ [`GET ${work}/assignees`]: () => ({ items: [CAN, ECE], total: 2 }) });
  for (const one of [PUMP_CHECK, DRIP, JOB]) {
    api.on({
      ...sideRoutes(`${work}/${one.id}`),
      [`GET ${work}/${one.id}/mention-candidates`]: () => ({ items: [CAN, ECE], total: 2 }),
      [`GET ${work}/${one.id}/pdf/recipients`]: () => ({ items: [CAN, ECE], total: 2 }),
      [`GET ${work}/${one.id}`]: () => one,
      [`GET ${work}/${one.id}/history`]: () => ({ items: WORK_HISTORY, total: 60 }),
      [`GET ${work}/${one.id}/time-entries`]: () => ({ items: [RUNNING, MEASURED, BY_HAND], total: 3 }),
      [`GET ${work}/${one.id}/files`]: () => ({ items: FILES, total: FILES.length }),
    });
    for (const { id } of one.files) {
      api.on({ [`GET /orgs/${NORTH.id}/files/${id}/thumbnail`]: picture });
    }
  }
  onResults(api).on({
    ...FILLED.routes,
    ...FINISHED.routes,
    [`GET ${INSPECTIONS}`]: (_body, _path, query) => (query?.has('workOrderId') ? { items: [], total: 0 } : { items: [OPEN, LATE, FAILED], total: 60 }),
  });
  api.on({
    [`GET /orgs/${NORTH.id}/dashboard`]: () => DASHBOARD,
    [`GET /orgs/${NORTH.id}/dashboard/overview`]: () => OVERVIEW,
    [DISTRIBUTION]: () => BUSY_DAY,
    [`GET /orgs/${NORTH.id}/support-requests`]: () => ({ items: [WAITING_SUPPORT], total: 1 }),
    [`GET /orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}/support-requests`]: () => [HANDOVER_REQUEST, REFUSED_SUPPORT],
    [`GET /orgs/${NORTH.id}/activities`]: () => ({ items: ACTIVITIES, total: 60 }),
    [`GET /orgs/${NORTH.id}/reports/work-orders`]: () => ({ ...REPORT, rows: { ...REPORT.rows, total: 60 } }),
  });
  const assets = `/orgs/${NORTH.id}/assets`;
  api.on({
    [`GET ${assets}`]: () => ({ items: ASSETS.map(itemOf), total: 60 }),
    [`GET /labels/${LABEL_CODE}/target`]: () => ({ kind: 'Asset', id: BOOSTER.id, isActive: true, facilityId: BOOSTER.facilityId }),
    [`GET /labels/${REVOKED_CODE}/target`]: () => problem(409, 'label.revoked'),
    [`GET ${assets}/critical`]: () => ({ items: [itemOf(BOOSTER)], total: 60 }),
  });
  for (const asset of ASSETS) {
    api.on({
      [`GET ${assets}/${asset.id}`]: () => asset,
      [`GET ${assets}/${asset.id}/children`]: () => (asset === BOOSTER ? [itemOf(MOTOR)] : []),
      [`GET ${assets}/${asset.id}/files`]: () => ({ items: FILES, total: 60 }),
      [`GET ${assets}/${asset.id}/labels/current`]: () => (asset === BOOSTER ? LABEL : undefined),
      [`GET ${assets}/${asset.id}/labels/current/svg`]: drawing,
      [`GET ${assets}/${asset.id}/history`]: () => ({ items: HISTORY, total: 60 }),
    });
  }
  return onManuals(onInsights(onAssistance(onMachines(onChannels(onIntegrations(onOperationViews(onSharing(onReportSchedules(onDashboards(onReportCatalogue(onEnvironment(onPermits(onTranslations(onVendors(onMessages(onQuality(onMeasurements(
    onParts(onControls(onFindings(onFieldService(onSecurity(onCleaning(onWorkforce(onMeters(onRouting(onMaintenance(onCatalogAdministration(api)))))))))),
  )))))))))))))))))));
}

/** Opens a page of the built app. The fake server answers, and a request without an answer fails the test. */
export async function open(page: Page, path: string, api: FakeApi) {
  let waiting = 0;
  let asked = 0;
  await page.route('**/api/v1/**', async (route) => {
    waiting++;
    asked++;
    const request = route.request();
    const body = request.postData();
    const answer = await api.handle(request.url(), {
      method: request.method(), headers: request.headers(), ...(body !== null && { body }),
    });
    await route.fulfill({ status: answer.status, headers: Object.fromEntries(answer.headers), body: await answer.text() });
    waiting--;
  });
  // The fake server cannot keep an answer open. This connection is there and stays silent, except for the greeting of the server.
  await page.addInitScript(() => {
    window.EventSource = class extends EventTarget {
      static readonly CLOSED = 2;
      onmessage: ((event: { data: string }) => void) | null = null;
      constructor(url: string) {
        super();
        // The live board waits for its first change before it reads anything.
        const kind = url.includes('/dispatch/live/') ? 'Changed' : 'Alive';
        setTimeout(() => this.onmessage?.({ data: JSON.stringify({ kind }) }));
      }

      close = () => undefined;
    } as unknown as typeof EventSource;
  });
  await page.goto(path);
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  await expect(page.getByRole('status', { name: /./ })).toHaveCount(0);

  // One answer can lead to the next request, and the last one still has to be drawn. A list that is read in many parts has
  // moments without a request between them, so no new one may come while the page is drawn.
  await expect(async () => {
    const before = asked;
    expect(waiting).toBe(0);
    await page.evaluate(() => new Promise((drawn) => { requestAnimationFrame(() => requestAnimationFrame(drawn)); }));
    expect(waiting).toBe(0);
    expect(asked).toBe(before);
  }).toPass({ intervals: [50] });
}

/** The upper one of two open dialogs, which stands inside the lower one. */
const DIALOG_ON_A_DIALOG = 'dialog:modal dialog:modal:not(:has(dialog:modal))';

export async function expectAccessible(page: Page) {
  // A dialog that still fades in has paler colors than the finished one, and so has a button that was closed until an
  // answer came. The change starts with a later frame, so the page is still only when two frames pass without one.
  // Endless animations never finish.
  await page.evaluate(async () => {
    const twoFrames = () => new Promise((drawn) => { requestAnimationFrame(() => requestAnimationFrame(drawn)); });
    const ending = () => document.getAnimations().filter((animation) => (
      animation.playState !== 'finished' && animation.effect?.getComputedTiming().endTime !== Infinity
    ));
    await twoFrames();
    for (let running = ending(); running.length > 0; running = ending()) {
      await Promise.allSettled(running.map((animation) => animation.finished));
      await twoFrames();
    }
  });
  // Nobody can reach a dialog below another one. In WebKit axe takes the lower one for the active one, and then it compares
  // its buttons with the colors of the dialog that covers them. So with two of them it reads the upper one only.
  const builder = new AxeBuilder({ page });
  if (await page.locator(DIALOG_ON_A_DIALOG).count() > 0) {
    builder.include(DIALOG_ON_A_DIALOG);
  }
  const { violations } = await builder.withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice']).analyze();
  expect(violations.map(({ id, nodes }) => ({ id, nodes: nodes.map(({ html, failureSummary }) => ({ html, failureSummary })) }))).toEqual([]);
}

/** Labels beside their values must leave them room: at least this part of the width of their list. */
const ROOM_FOR_VALUES = 1 / 4;

export async function expectRoomForValues(page: Page) {
  const narrow = await page.evaluate((least) => (
    [...document.querySelectorAll('.astryx-metadata-list > dl')].flatMap((list) => {
      const whole = list.getBoundingClientRect().width;
      return [...list.querySelectorAll(':scope > dd')]
        .map((value) => ({ label: value.previousElementSibling?.textContent, width: value.getBoundingClientRect().width }))
        .filter(({ width }) => width < whole * least)
        .map(({ label, width }) => `${label}: ${width} of ${whole}`);
    })
  ), ROOM_FOR_VALUES);
  expect(narrow).toEqual([]);
}

/** The page and the open dialog must not scroll sideways, and neither must the areas in them. A wide table scrolls in its own frame. */
export async function expectNoSidewaysScroll(page: Page) {
  // The menu at the side leaves a moment after the window became narrow. Until then it takes most of the width.
  const width = page.viewportSize()?.width;
  if (width !== undefined && width < MENU_AT_THE_SIDE) {
    await expect(page.locator('.astryx-app-shell-sidenav')).toHaveCount(0);
  }
  const wide = await page.evaluate(() => {
    const root = document.documentElement;
    const found = root.scrollWidth > root.clientWidth ? [`page: ${root.scrollWidth} of ${root.clientWidth}`] : [];
    const areas = new Set<Element>();
    // The heading leads to the areas of the page, and what a dialog holds leads to the areas of the dialog.
    for (const start of document.querySelectorAll('h1, dialog[open] :is(h2, p, input, textarea, button)')) {
      if (start.closest('table') === null) {
        for (let area = start.parentElement; area !== null && area !== root; area = area.parentElement) {
          areas.add(area);
        }
      }
    }
    for (const area of areas) {
      // Both widths are rounded, so one pixel says nothing.
      if (getComputedStyle(area).overflowX === 'auto' && area.scrollWidth > area.clientWidth + 1) {
        const edge = area.getBoundingClientRect().right;
        const outside = [...area.querySelectorAll('*')].find((part) => part.getBoundingClientRect().right > edge + 1);
        found.push(`${area.tagName}: ${area.scrollWidth} of ${area.clientWidth}, first ${outside?.outerHTML.slice(0, 200)}`);
      }
    }
    return found;
  });
  expect(wide).toEqual([]);
  await expectRoomForValues(page);
}

/**
 * Writes a search text at once. Typed letter by letter on a slow machine, the field also asks for the first letters, and
 * their answer can look like the last one. The field takes no key for a choice until the answer to the whole text is there.
 */
export async function searchFor(page: Page, text: string) {
  await page.keyboard.insertText(text);
}
