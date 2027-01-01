// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { CREATE_NEAR, CREATE_READ, DEVICE_PLACE } from '../../../test/fieldRules';
import { LABEL_CODE } from '../../../test/labels';
import { BUILDING, SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, rowOf } from '../../../test/queries';
import { LEAK, REFUSED, requestItem, SCANNED } from '../../../test/requests';
import { WATER } from '../../../test/workCatalog';
import type { components } from '../../api/schema';

type CreationProof = components['schemas']['CreationProof'];

const ORG = `/orgs/${NORTH.id}`;
const MINE = `${ORG}/requests/mine`;
const NEW = '/portal/requests/new';

const portal = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: (['CreateRequests', 'ViewAssetNames'] as const).map((permission) => ({ permission, facilityIds: null })) }),
  [`GET ${MINE}`]: () => ({ items: [LEAK, REFUSED].map(requestItem), total: 2 }),
  [`GET ${MINE}/${LEAK.id}`]: () => LEAK,
  [`GET ${MINE}/${REFUSED.id}`]: () => REFUSED,
  [`GET ${ORG}/requests/assets/${BOOSTER.id}`]: () => SCANNED,
  [`GET ${ORG}/requests/locations`]: () => ({
    items: [
      { id: SITE.id, facilityId: SITE.id, kind: 'Facility', path: ['Main site'] },
      { id: BUILDING.id, facilityId: SITE.id, kind: 'Building', path: ['Main site', 'Laboratory'] },
    ],
    total: 2,
  }),
  [`GET ${ORG}/request-categories`]: () => ({ items: [WATER], total: 1 }),
  ...more,
});

type App = Awaited<ReturnType<typeof openApp>>;

async function choose({ user }: App, name: RegExp, option: string) {
  await chooseEntry(user, await screen.findByRole('combobox', { name }), option);
}

async function describe({ user }: App) {
  await user.type(screen.getByRole('textbox', { name: /^Subject/ }), ' Water on the floor ');
  await user.type(screen.getByRole('textbox', { name: /^Description/ }), 'It drips.');
}

const send = ({ user }: App) => user.click(screen.getByRole('button', { name: 'Send the request' }));

test('the list shows number, place and state of the own requests', async () => {
  await openApp('/portal/requests', portal());
  const row = await rowOf('Water on the floor');
  expect(row.getByText('2026-00012')).toBeInTheDocument();
  expect(row.getByText('Main site › Laboratory')).toBeInTheDocument();
  expect(row.getByText('Waiting for a decision')).toBeInTheDocument();
  expect(row.getByText('Step 1 of 4')).toBeInTheDocument();
  expect((await rowOf('New chairs')).getByText('Rejected')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'New request' })).toHaveAttribute('href', NEW);
});

test('the address of a scanned asset fills the form, and the server keeps its place', async () => {
  const server = portal({ [`POST ${ORG}/requests`]: () => Response.json(LEAK, { status: 201 }) });
  const app = await openApp(`${NEW}?asset=${BOOSTER.id}`, server);
  expect(await screen.findByText(`${BOOSTER.name} (${BOOSTER.code})`)).toBeInTheDocument();
  expect(screen.queryByRole('combobox', { name: /^Place/ })).toBeNull();
  await choose(app, /^Category/, 'Water');
  await describe(app);
  await send(app);
  await waitFor(() => expect(app.address()).toBe(`/portal/requests/${LEAK.id}`));
  expect(server.sent(`POST ${ORG}/requests`)).toEqual([{
    facilityId: SITE.id, locationId: null, assetId: BOOSTER.id, categoryId: WATER.id, title: 'Water on the floor', description: 'It drips.',
  }]);
});

test('a refused entry of a picker gets the focus at its button, and Enter does not replace it', async () => {
  const first = { ...WATER, id: 'another-category', name: 'Another category' };
  const server = portal({
    [`GET ${ORG}/request-categories`]: () => ({ items: [first, WATER], total: 2 }),
    [`POST ${ORG}/requests`]: () => problem(422, 'work_order.wrong_target', { errors: { categoryId: ['not_supported'] } }),
  });
  const app = await openApp(`${NEW}?asset=${BOOSTER.id}`, server);
  await choose(app, /^Category/, WATER.name);
  await describe(app);
  await send(app);
  await waitFor(() => expect(screen.getByRole('button', { name: new RegExp(WATER.name) })).toHaveFocus());
  await app.user.keyboard('{Enter}');
  await send(app);
  await waitFor(() => expect(server.sent(`POST ${ORG}/requests`)).toHaveLength(2));
  expect(server.sent(`POST ${ORG}/requests`)[1]).toMatchObject({ categoryId: WATER.id });
});

test('a request without an asset names a place, and missing answers are told', async () => {
  const server = portal({ [`POST ${ORG}/requests`]: () => Response.json(LEAK, { status: 201 }) });
  const app = await openApp(NEW, server);
  await screen.findByRole('combobox', { name: /^Place/ });
  await send(app);
  for (const [role, name] of [['combobox', /^Place/], ['combobox', /^Category/], ['textbox', /^Subject/], ['textbox', /^Description/]] as const) {
    await waitFor(() => expect(screen.getByRole(role, { name })).toHaveAccessibleDescription(/Fill in this field\./));
  }

  expect(server.sent(`POST ${ORG}/requests`)).toEqual([]);
  await choose(app, /^Place/, 'Main site › Laboratory');
  await choose(app, /^Category/, 'Water');
  await describe(app);
  await send(app);
  await waitFor(() => expect(server.sent(`POST ${ORG}/requests`)).toEqual([{
    facilityId: SITE.id, locationId: BUILDING.id, assetId: null, categoryId: WATER.id, title: 'Water on the floor', description: 'It drips.',
  }]));
});

test('leaving a filled form asks first', async () => {
  const app = await openApp(NEW, portal());
  await app.user.type(await screen.findByRole('textbox', { name: /^Subject/ }), 'Water');
  await app.user.click(screen.getByRole('link', { name: 'All my requests' }));
  const question = within(await screen.findByRole('alertdialog'));
  expect(app.address()).toBe(NEW);
  await app.user.click(question.getByRole('button', { name: 'Leave' }));
  await waitFor(() => expect(app.address()).toBe('/portal/requests'));
});

test('a photo of a request has no link before its check', async () => {
  const files = REFUSED.files.map((file) => ({ ...file, scanState: 'Waiting' }));
  await openApp(`/portal/requests/${REFUSED.id}`, portal({ [`GET ${MINE}/${REFUSED.id}`]: () => ({ ...REFUSED, files }) }));
  expect(await screen.findByText(/^Being checked/)).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'chair.jpg' })).toBeNull();
});

test('a decided request shows the message and its photos, and can no longer be changed', async () => {
  await openApp(`/portal/requests/${REFUSED.id}`, portal());
  expect(await screen.findByText('Please ask the purchasing team.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'chair.jpg' })).toHaveAttribute('href', `/api/v1${ORG}/files/${REFUSED.files[0]?.id}/content`);
  expect(screen.queryByRole('button', { name: 'Withdraw the request' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Upload' })).toBeNull();
});

test('a request in its approval steps only says that it waits', async () => {
  await openApp(`/portal/requests/${LEAK.id}`, portal());
  expect((await screen.findAllByText('Waiting for a decision')).length).toBeGreaterThan(0);
  expect(screen.queryByRole('list', { name: 'Approval steps' })).toBeNull();
  expect(screen.queryByText(/^Step 1 of/)).toBeNull();
});

test('a request is withdrawn after a question, and a decision that came first is told', async () => {
  const route = `POST ${MINE}/${LEAK.id}/cancel`;
  const server = portal({ [route]: () => problem(409, 'work_order.wrong_status') });
  const app = await openApp(`/portal/requests/${LEAK.id}`, server);
  await app.user.click(await screen.findByRole('button', { name: 'Withdraw the request' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Withdraw the request' }));
  server.on({ [`GET ${MINE}/${LEAK.id}`]: () => ({ ...LEAK, status: 'Accepted', canChange: true, version: 2 }) });
  await app.user.click(question.getByRole('button', { name: 'Withdraw the request' }));
  await expectAlert('already been decided');
  expect(await screen.findByText('Accepted')).toBeInTheDocument();
  expect(server.sent(route)).toEqual([{ version: 1 }]);
});

test('after a request is withdrawn, its button is gone and the focus goes to the title', async () => {
  let request = LEAK;
  const server = portal({
    [`GET ${MINE}/${LEAK.id}`]: () => request,
    [`POST ${MINE}/${LEAK.id}/cancel`]: () => {
      request = { ...LEAK, status: 'Cancelled', canChange: false, version: 2 };
      return request;
    },
  });
  const { user } = await openApp(`/portal/requests/${LEAK.id}`, server);
  const name = 'Withdraw the request';
  await user.click(await screen.findByRole('button', { name }));
  await user.click(within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name }));
  await waitFor(() => expect(screen.queryByRole('button', { name })).not.toBeInTheDocument());
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('a request that the planner cancelled is not shown as withdrawn by the person', async () => {
  const cancelled = { ...REFUSED, status: 'Cancelled' };
  await openApp(`/portal/requests/${REFUSED.id}`, portal({ [`GET ${MINE}/${REFUSED.id}`]: () => cancelled }));
  expect(await screen.findByText('Cancelled')).toBeInTheDocument();
});

test('a label leads a person without the right to see assets to a new request', async () => {
  const app = await openApp(`/q/${LABEL_CODE}`, portal({ [`GET /labels/${LABEL_CODE}/target`]: () => ({ kind: 'Asset', id: BOOSTER.id, isActive: true, facilityId: BOOSTER.facilityId }) }));
  await waitFor(() => expect(app.address()).toBe(`${NEW}?asset=${BOOSTER.id}`));
});

const AT_PLACE = `GET ${ORG}/requests/locations/${BUILDING.id}`;

test('the label of a location leads to a request with its place, and it goes out without an asset', async () => {
  const server = portal({
    [`GET /labels/${LABEL_CODE}/target`]: () => ({ kind: 'Location', id: BUILDING.id, isActive: true, facilityId: SITE.id }),
    [AT_PLACE]: () => ({ id: BUILDING.id, facilityId: SITE.id, kind: 'Building', path: ['Main site', 'Laboratory'] }),
    [`POST ${ORG}/requests`]: () => Response.json(LEAK, { status: 201 }),
  });
  const app = await openApp(`/q/${LABEL_CODE}`, server);
  await waitFor(() => expect(app.address()).toBe(`${NEW}?location=${BUILDING.id}`));
  expect(await screen.findByRole('button', { name: /Main site › Laboratory/ })).toBeInTheDocument();
  await choose(app, /^Category/, 'Water');
  await describe(app);
  await send(app);
  await waitFor(() => expect(server.sent(`POST ${ORG}/requests`)).toHaveLength(1));
  expect(server.sent(`POST ${ORG}/requests`)[0]).toMatchObject({ facilityId: SITE.id, locationId: BUILDING.id, assetId: null });
});

test('a place that takes no requests is explained, and another one can be chosen', async () => {
  const app = await openApp(`${NEW}?location=${BUILDING.id}`, portal({ [AT_PLACE]: () => problem(404, 'not_found') }));
  expect(await screen.findByText(/^Nothing new can be recorded at this place/)).toBeInTheDocument();
  await choose(app, /^Place/, 'Main site › Laboratory');
  expect(screen.queryByText('This item does not exist any more.')).toBeNull();
});

test('coming back to the window keeps the text in the form for a closed place', async () => {
  const server = portal({ [AT_PLACE]: () => problem(404, 'not_found') });
  const app = await openApp(`${NEW}?location=${BUILDING.id}`, server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Subject/ }), 'Water on the floor');
  window.dispatchEvent(new Event('visibilitychange'));
  await waitFor(() => expect(server.asked(AT_PLACE)).toHaveLength(2));
  expect(await screen.findByRole('textbox', { name: /^Subject/ })).toHaveValue('Water on the floor');
  expect(screen.getByText(/^Nothing new can be recorded at this place/)).toBeInTheDocument();
});

test('a place that cannot be read is an error, not a closed place', async () => {
  await openApp(`${NEW}?location=${BUILDING.id}`, portal({ [AT_PLACE]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByText(/^Nothing new can be recorded/)).toBeNull();
});

test('a request says what its rules ask for, and measures the place only when asked', async () => {
  const getCurrentPosition = vi.fn((found: PositionCallback) => found({ coords: DEVICE_PLACE, timestamp: Date.now() } as unknown as GeolocationPosition));
  Object.defineProperty(navigator, 'geolocation', { configurable: true, value: { getCurrentPosition } });
  const server = portal({
    [`GET ${ORG}/field-rules/creation`]: () => [CREATE_READ, CREATE_NEAR],
    [`POST ${ORG}/requests`]: ({ proof }: { proof?: CreationProof }) => (proof?.declared?.length
      ? Response.json(LEAK, { status: 201 })
      : problem(422, 'field_rule.document_required', { errors: { [CREATE_READ.id]: ['field_rule.document_required'] } })),
  });
  const app = await openApp(NEW, server);
  await choose(app, /^Place/, 'Main site › Laboratory');
  await choose(app, /^Category/, 'Water');
  await describe(app);
  const read = within(await screen.findByRole('group', { name: 'Document read' }));
  expect(read.getByText('House rules')).toBeInTheDocument();
  await send(app);
  expect(await read.findByText('Read the document and confirm it first.')).toBeInTheDocument();
  // Nobody has pressed the button yet, so nothing was measured or sent.
  expect(getCurrentPosition).not.toHaveBeenCalled();
  expect(server.sent(`POST ${ORG}/requests`)[0]).not.toHaveProperty('proof');
  await app.user.click(read.getByRole('checkbox', { name: 'I have read it' }));
  await app.user.click(screen.getByRole('button', { name: 'Measure my place' }));
  expect(await screen.findByText(/^Measured, accurate to about 20 m\./)).toBeInTheDocument();
  await send(app);
  await waitFor(() => expect(app.address()).toBe(`/portal/requests/${LEAK.id}`));
  expect(server.sent(`POST ${ORG}/requests`)[1]).toMatchObject({
    proof: { declared: [CREATE_READ.id], position: { latitude: DEVICE_PLACE.latitude, longitude: DEVICE_PLACE.longitude, accuracyMeters: 20 } },
  });
  Reflect.deleteProperty(navigator, 'geolocation');
});

test('a second try with a new measurement finds the request of the first one', async () => {
  const getCurrentPosition = vi.fn((found: PositionCallback) => found({
    coords: { ...DEVICE_PLACE, accuracy: getCurrentPosition.mock.calls.length * 10 }, timestamp: Date.now(),
  } as unknown as GeolocationPosition));
  Object.defineProperty(navigator, 'geolocation', { configurable: true, value: { getCurrentPosition } });
  let tries = 0;
  const server = portal({
    [`GET ${ORG}/field-rules/creation`]: () => [CREATE_NEAR],
    [`POST ${ORG}/requests`]: () => {
      tries += 1;
      if (tries === 1) {
        throw new TypeError('The connection is lost');
      }

      return problem(409, 'idempotency.replayed');
    },
  });
  const app = await openApp(NEW, server);
  await choose(app, /^Place/, 'Main site › Laboratory');
  await choose(app, /^Category/, 'Water');
  await describe(app);
  await app.user.click(await screen.findByRole('button', { name: 'Measure my place' }));
  await screen.findByText(/accurate to about 10 m\./);
  await send(app);
  await waitFor(() => expect(server.sent(`POST ${ORG}/requests`)).toHaveLength(1));
  await app.user.click(await screen.findByRole('button', { name: 'Measure again' }));
  await screen.findByText(/accurate to about 20 m\./);
  await send(app);
  expect(await screen.findByText(/^This request was already sent\./)).toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: /^Subject/ })).toBeNull();
  const sent = server.sent(`POST ${ORG}/requests`);
  expect(sent).toMatchObject([{ proof: { position: { accuracyMeters: 10 } } }, { proof: { position: { accuracyMeters: 20 } } }]);
  const keys = server.calls.filter(({ route }) => route === `POST ${ORG}/requests`).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(keys).toEqual([expect.any(String), keys[0]]);
  Reflect.deleteProperty(navigator, 'geolocation');
});
