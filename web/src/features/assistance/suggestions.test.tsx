// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ASSETS, itemOf } from '../../../test/assets';
import { HEARD, LEAK_DRAFT, onRecording, onSuggestion, SUGGESTIONS, TRANSCRIPTS } from '../../../test/assistance';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile } from '../../../test/files';
import { LEAKING, onFindings } from '../../../test/findings';
import { SITE, TREE } from '../../../test/locations';
import { COLD_STORE, onMeasurements } from '../../../test/measurements';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, rowOf } from '../../../test/queries';
import { giveSound, takeSound } from '../../../test/sound';
import { WATER, WORK_TYPES } from '../../../test/workCatalog';
import { PUMP_CHECK, sideRoutes } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const START = `POST ${SUGGESTIONS}`;
const KEEP_PICTURE = `POST ${ORG}/request-catalog/files`;
const WORK = `${ORG}/work-orders/${PUMP_CHECK.id}`;
const PICTURE_ID = '0199b3a0-0000-7000-8000-0000000f5020';
const PLANNER = ['ViewLocations', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders', 'CreateRequests'] as const;

const may = (permissions: readonly (typeof PLANNER)[number][]) => (
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) })
);

function planner(more: Record<string, Handler | Reply> = {}) {
  const api = new FakeApi({
    'GET /me': may(PLANNER),
    [`GET ${ORG}/locations/tree`]: () => TREE,
    [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
    [`GET ${ORG}/request-categories`]: () => ({ items: [WATER], total: 1 }),
    [`GET ${ORG}/assets`]: () => ({ items: ASSETS.map(itemOf), total: ASSETS.length }),
    [`GET ${WORK}`]: () => PUMP_CHECK,
    [`GET ${WORK}/history`]: () => ({ items: [], total: 0 }),
    [`GET ${WORK}/time-entries`]: () => ({ items: [], total: 0 }),
    [`GET ${WORK}/files`]: () => ({ items: [], total: 0 }),
    ...sideRoutes(`/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`),
  });
  onFindings(api);
  onMeasurements(api);
  return onRecording(onSuggestion(api)).on(more);
}

type App = Awaited<ReturnType<typeof openApp>>;

const suggest = async ({ user }: App) => user.click(await screen.findByRole('button', { name: 'Suggest work' }));
const text = () => screen.findByRole<HTMLTextAreaElement>('textbox', { name: /^What has to be done/ });
const expectHeading = async (name: string) => expect(await screen.findByRole('heading', { level: 1, name })).toBeVisible();
const chooseSite = async ({ user }: App) => chooseEntry(user, await screen.findByRole('button', { name: /^Site/ }), SITE.name);

beforeEach(giveSound);
afterEach(takeSound);

test('the list says where a draft comes from and what became of it, and the address keeps the state', async () => {
  const server = planner();
  const { user, address } = await openApp('/suggestions', server);
  const open = await rowOf('Seal of the booster pump leaks');
  expect(open.getByText('Open')).toBeVisible();
  expect(open.getByText('Written')).toBeVisible();
  const refused = await rowOf('Picture without a title');
  expect(refused.getByText('Rejected')).toBeVisible();
  expect(refused.getByText('Turned off')).toBeVisible();

  await user.click(screen.getByRole('combobox', { name: 'State' }));
  await user.click(await screen.findByRole('option', { name: 'Rejected', hidden: true }));
  await waitFor(() => expect(server.asked(`GET ${SUGGESTIONS}`).at(-1)).toContain('state=Rejected'));
  expect(address()).toBe('/suggestions?state=Rejected');
});

test('an empty list says so, and a missing right is told in words', async () => {
  const app = await openApp('/suggestions', planner({ [`GET ${SUGGESTIONS}`]: () => ({ items: [], total: 0 }) }));
  expect(await screen.findByText('No suggestion matches.')).toBeVisible();
  app.unmount();

  await openApp('/suggestions', planner({ [`GET ${SUGGESTIONS}`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});

test('a sentence becomes a suggestion, and the way leads to it', async () => {
  const server = planner();
  const app = await openApp('/suggestions/new', server);
  await chooseSite(app);
  await suggest(app);
  expect(await text()).toBeInvalid();
  expect(server.sent(START)).toHaveLength(0);

  await app.user.type(await text(), '  The pump leaks.  ');
  await suggest(app);
  await waitFor(() => expect(app.address()).toBe(`/suggestions/${LEAK_DRAFT.id}`));
  expect(server.sent(START).at(-1)).toEqual({
    kind: 'Text', facilityId: SITE.id, categoryId: null, assetId: null, text: 'The pump leaks.', sourceId: null, language: 'en',
  });
});

test('a picture is sent once, also when the suggestion has to be tried again', async () => {
  let isRefused = true;
  const server = planner({
    [KEEP_PICTURE]: () => Response.json({ id: PICTURE_ID, name: 'leak.png', size: 4, scanState: 'Pending' }, { status: 201 }),
    [START]: () => (isRefused ? problem(429, 'rate_limited') : Response.json(LEAK_DRAFT, { status: 201 })),
  });
  const app = await openApp('/suggestions/new', server);
  await chooseSite(app);
  await app.user.click(screen.getByRole('radio', { name: 'Picture' }));
  await app.user.upload(await screen.findByLabelText(/^Picture/, { selector: 'input[type=file]' }), chosenFile('leak.png', 'image/png'));
  await suggest(app);
  expect(await screen.findByRole('alert')).toBeVisible();

  isRefused = false;
  await suggest(app);
  await waitFor(() => expect(app.address()).toBe(`/suggestions/${LEAK_DRAFT.id}`));
  expect(server.sent(KEEP_PICTURE)).toHaveLength(1);
  expect(server.sent(START).at(-1)).toMatchObject({ kind: 'Picture', text: null, sourceId: PICTURE_ID });
});

test('a recording needs words that a person has checked, and the corrected ones are the source', async () => {
  const correct = `PUT ${TRANSCRIPTS}/${HEARD.id}`;
  const server = planner({ [correct]: () => ({ ...HEARD, text: 'The pump in the boiler room leaks.', version: 3 }) });
  const app = await openApp('/suggestions/new', server);
  await chooseSite(app);
  await app.user.click(screen.getByRole('radio', { name: 'Recording' }));
  await app.user.type(await text(), 'The pump leaks.');
  await suggest(app);
  await expectAlert('Make a recording or choose a sound file first, and check the words.');

  await app.user.upload(await screen.findByLabelText(/^Sound file/, { selector: 'input[type=file]' }), chosenFile('leak.ogg', 'audio/ogg'));
  await app.user.clear(await text());
  await app.user.type(await text(), 'The pump in the boiler room leaks.');
  await suggest(app);
  await waitFor(() => expect(app.address()).toBe(`/suggestions/${LEAK_DRAFT.id}`));
  expect(server.sent(correct).at(-1)).toMatchObject({ text: 'The pump in the boiler room leaks.' });
  expect(server.sent(START).at(-1)).toMatchObject({ kind: 'Recording', sourceId: HEARD.id });
});

test('a person who may not send files starts from text only', async () => {
  await openApp('/suggestions/new', planner({ 'GET /me': may(['ViewLocations', 'ViewAssets', 'ManageWorkOrders']) }));
  expect(await text()).toBeVisible();
  expect(screen.queryByRole('radio')).toBeNull();
});

test('a finding starts a suggestion, and one that has work by now leads to that work', async () => {
  const server = planner();
  const app = await openApp(`/findings/${LEAKING.id}`, server);
  await suggest(app);
  await waitFor(() => expect(app.address()).toBe(`/suggestions/${LEAK_DRAFT.id}`));
  expect(server.sent(START).at(-1)).toEqual({ kind: 'Finding', sourceId: LEAKING.id, language: 'en' });
  app.unmount();

  const second = await openApp(`/findings/${LEAKING.id}`, planner({ [START]: () => ({ id: PUMP_CHECK.id, number: PUMP_CHECK.number }) }));
  await suggest(second);
  await waitFor(() => expect(second.address()).toBe(`/work-orders/${PUMP_CHECK.id}`));
  await expectHeading(PUMP_CHECK.title);
});

test('only an alarm without work starts a suggestion, and only for a planner', async () => {
  const page = `/measurements/${COLD_STORE.measurement.id}`;
  const server = planner();
  const app = await openApp(page, server);
  const alarms = within(await screen.findByRole('table', { name: 'Alarms' }));
  const [button, ...others] = alarms.getAllByRole('button', { name: /^Suggest work for the alarm of/ });
  expect(others).toHaveLength(0);
  await app.user.click(button as HTMLElement);
  await waitFor(() => expect(app.address()).toBe(`/suggestions/${LEAK_DRAFT.id}`));
  expect(server.sent(START).at(-1)).toMatchObject({ kind: 'Measurement' });
  app.unmount();

  await openApp(page, planner({ 'GET /me': may(['ViewLocations', 'ViewAssets', 'ViewWorkOrders']) }));
  await screen.findByRole('table', { name: 'Alarms' });
  expect(screen.queryByRole('button', { name: /^Suggest work/ })).toBeNull();
});
