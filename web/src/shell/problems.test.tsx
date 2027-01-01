// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../test/alerts';
import { BOOSTER } from '../../test/assets';
import { LEAK_DRAFT } from '../../test/assistance';
import { COUNTING } from '../../test/channels';
import { VESSEL, YEARLY } from '../../test/controls';
import { MORNING_VIEW } from '../../test/dashboards';
import { FakeApi, problem } from '../../test/fakeApi';
import { COLD_RUN } from '../../test/insights';
import { FAILED } from '../../test/inspections';
import { LABEL_CODE } from '../../test/labels';
import { ROOM } from '../../test/locations';
import { ACTIVE_PLAN } from '../../test/maintenance';
import { READ_MANUAL, THIRD_EDITION } from '../../test/manuals';
import { COLD_STORE } from '../../test/measurements';
import { CYCLES } from '../../test/meters';
import { openApp } from '../../test/openApp';
import { administrator, WHOLE_ORGANIZATION } from '../../test/people';
import { PUMP_ROUND } from '../../test/procedures';
import { HELD } from '../../test/quality';
import { COMPLETED_WORK } from '../../test/reportCatalogue';
import { LEAK } from '../../test/requests';
import { PROPOSED, WARM } from '../../test/risks';
import { MORNING, WAITING_ROUND } from '../../test/rounds';
import { NIGHT_ROUTE, OPEN_INCIDENT, WAITING_HANDOVER, WAITING_PATROL } from '../../test/security';
import { INSPECTION } from '../../test/workCatalog';

/** Every page of the organization that reads something when it opens. */
const PAGES = [
  '/locations', `/locations/${ROOM.id}`, '/assets', '/assets/critical', '/assets/transfers', `/assets/${BOOSTER.id}`, `/assets/${BOOSTER.id}/edit`,
  `/assets/new?copyOf=${BOOSTER.id}`, `/assets/${BOOSTER.id}/label`, `/assets/${BOOSTER.id}/downtime`, `/assets/${BOOSTER.id}/health`, `/assets/${BOOSTER.id}/production`, `/assets/${BOOSTER.id}/signals`, `/q/${LABEL_CODE}`, '/admin/members', '/admin/roles', '/admin/invitations',
  '/admin/join-requests', '/admin/guest-links', '/admin/departments', '/admin/teams', '/admin/categories', '/admin/request-categories', '/admin/request-routing', '/admin/request-routing/versions/2', '/admin/closure-codes', '/admin/calendars', '/admin/sla', '/admin/escalations', '/admin/work-types', '/admin/templates', '/admin/organization',
  '/inspection-rounds', `/inspection-rounds/${WAITING_ROUND.id}`, '/inspection-programs', '/inspection-programs/new', `/inspection-programs/${MORNING.id}`,
  `/inspection-programs/${MORNING.id}/edit`, '/reports/inspections',
  `/inspections/${FAILED.id}/result`, '/quality-holds', `/quality-holds/${HELD.id}`, `/procedures/${PUMP_ROUND.id}/hold-rule`,
  `/admin/work-types/${INSPECTION.id}/rules`,
  '/dashboard', '/reports', '/reports/schedules', '/reports/schedules?tab=deliveries', '/reports/operations', '/reports/operations/OP01', '/reports/operations/OP01/works?figure=Completed', `/reports/${COMPLETED_WORK.id}`, '/dashboards', '/dashboards/new', `/dashboards/${MORNING_VIEW.id}`, `/dashboards/${MORNING_VIEW.id}/edit`, '/reports/work-orders', '/reports/cleaning', '/reports/critical-assets', '/admin/failure-modes', '/activity', '/portal/requests', `/portal/requests/${LEAK.id}`, `/portal/requests/new?asset=${BOOSTER.id}`, '/operations/approvals',
  '/notifications', '/profile/notifications', '/messages', '/admin/location-sharing', '/profile/location-sharing', '/dispatch/live',
  '/settings/translations', '/settings/translations?tab=glossary', '/settings/translations?tab=review', '/settings/assistance', '/suggestions', '/suggestions/new',
  `/suggestions/${LEAK_DRAFT.id}`, `/suggestions/${LEAK_DRAFT.id}/edit`, `/insights/new?measurement=${COLD_STORE.measurement.id}`, `/insights/${COLD_RUN.id}`,
  '/checks', '/checks?view=certificates', '/checks?view=measurements', '/checks?view=lastControls', `/checks/controls/${YEARLY.id}`,
  `/checks/certificates/${VESSEL.id}`, `/assets/${BOOSTER.id}?tab=compliance`,
  '/maintenance/plans', '/maintenance/plans/new', `/maintenance/plans/${ACTIVE_PLAN.id}`, `/maintenance/plans/${ACTIVE_PLAN.id}/edit`,
  `/maintenance/plans/${ACTIVE_PLAN.id}/periods/2027-01-18`, '/maintenance/calendar', '/maintenance/calendar?view=list',
  '/budgets', '/costs', '/costs/rates', '/purchasing', '/purchasing/queues', '/purchasing/comparison', '/purchasing/offers',
  '/purchasing/orders', '/purchasing/orders/0199b3a0-0000-7000-8000-00000000c501', '/purchasing/orders/0199b3a0-0000-7000-8000-00000000c501/edit',
  '/manuals', `/manuals/${THIRD_EDITION.id}`, `/manual-suggestions/${READ_MANUAL.id}`,
  '/meters', '/meters/new', `/meters/${CYCLES.meter.id}`, `/meters/${CYCLES.meter.id}/edit`,
  '/machine-codes', '/machine-devices', '/machine-events',
  '/reliability', `/reliability/risks/${WARM.id}`, '/reliability/intervals', `/reliability/intervals/${PROPOSED.id}`, '/reliability/analyses',
  '/energy', '/channels', '/channels/new', `/channels/${COUNTING.channel.id}`, `/channels/${COUNTING.channel.id}/edit`,
  '/measurements', '/measurements/new', `/measurements/${COLD_STORE.measurement.id}`, `/measurements/${COLD_STORE.measurement.id}/edit`,
  '/security/patrols', `/security/patrols/${WAITING_PATROL.id}`, '/security/routes', '/security/routes/new', `/security/routes/${NIGHT_ROUTE.id}`,
  `/security/routes/${NIGHT_ROUTE.id}/edit`, '/security/incidents', `/security/incidents/${OPEN_INCIDENT.id}`, '/security/handovers',
  `/security/handovers/${WAITING_HANDOVER.id}`, '/security/visitors', '/reports/patrols', '/reports/incidents',
];

/** The person is signed in, and every other question gets the same answer. */
function refusing(refuse: () => Response): FakeApi {
  const api = new FakeApi({ 'GET /me': administrator({
    permissions: [
      ...WHOLE_ORGANIZATION,
      ...(['ViewReports', 'RequestPurchases', 'ManagePurchases', 'ViewStockCosts', 'HandleIncidents', 'ManageVisitors', 'ViewLiveLocations'] as const)
        .map((permission) => ({ permission, facilityIds: null })),
    ],
  }) });
  const answer = api.handle;
  api.handle = async (input, init) =>
    (new URL(new Request(input, init).url).pathname.endsWith('/me') ? await answer(input, init) : refuse());
  return api;
}

const offline = () => {
  throw new TypeError('Failed to fetch');
};

test.each(PAGES)('%s says that something is forbidden and leaves a way back', async (path) => {
  await openApp(path, refusing(() => problem(403, 'auth.forbidden')));

  await expectAlert('You are not allowed to do this.');
  expect(within(screen.getByRole('main')).queryByRole('button', { name: 'Try again' })).toBeNull();
  expect(screen.getAllByRole('link', { name: 'Overview' })[0]).toHaveAttribute('href', '/');
});

test.each(PAGES)('%s says that something does not exist', async (path) => {
  await openApp(path, refusing(() => problem(404, 'not_found')));

  await expectAlert('This item does not exist any more.');
});

test.each(PAGES)('%s asks again after a lost connection', async (path) => {
  let isOnline = false;
  const { user } = await openApp(path, refusing(() => (isOnline ? problem(404, 'not_found') : offline())));

  await screen.findAllByRole('button', { name: 'Try again' });
  isOnline = true;
  // A page can read several things, and each of them has its own button.
  await waitFor(async () => {
    const buttons = screen.queryAllByRole('button', { name: 'Try again' });
    await Promise.all(buttons.map((button) => user.click(button)));
    expect(buttons).toHaveLength(0);
  });

  await expectAlert('This item does not exist any more.');
});
