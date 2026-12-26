// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile } from '../../../test/files';
import { BUILDING, OTHER_SITE, SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, memberOfTwo, NORTH, SOUTH } from '../../../test/people';
import { chooseEntry, listOf } from '../../../test/queries';
import {
  CATALOG_ROUTE, DEVICE, FAULT_TYPE, FILES_ROUTE, form, formRoute, NO_POWER, onCatalog, POS_FORM, POS_REQUEST, POS_SERVICE, published, READER_PHOTO,
  RIDE_SERVICE, SUPPORT, UPLOADED_ID,
} from '../../../test/requestCatalog';
import { WATER } from '../../../test/workCatalog';

const ORG = `/orgs/${NORTH.id}`;
const NEW = '/portal/requests/new';
const CREATE = `POST ${ORG}/requests`;
const SENT = `/portal/requests/${POS_REQUEST.id}`;
const PLACE = 'Main site › Laboratory';
const RIGHTS = (['CreateRequests', 'ViewAssetNames'] as const).map((permission) => ({ permission, facilityIds: null }));

const portal = (more: Record<string, Handler | Reply> = {}) => onCatalog(new FakeApi({
  'GET /me': account({ permissions: RIGHTS }),
  [`GET ${ORG}/requests/mine`]: () => ({ items: [], total: 0 }),
  [`GET ${ORG}/requests/mine/${POS_REQUEST.id}`]: () => POS_REQUEST,
  [`GET ${ORG}/requests/locations`]: () => ({
    items: [
      { id: BUILDING.id, facilityId: SITE.id, kind: 'Building', path: ['Main site', 'Laboratory'] },
      { id: OTHER_SITE.id, facilityId: OTHER_SITE.id, kind: 'Facility', path: ['West site'] },
    ],
    total: 2,
  }),
  [`GET ${ORG}/request-categories`]: () => ({ items: [WATER], total: 1 }),
  [CREATE]: () => Response.json(POS_REQUEST, { status: 201 }),
})).on(more);

type App = Awaited<ReturnType<typeof openApp>>;

const press = ({ user }: App, name: string) => user.click(screen.getByRole('button', { name }));
const box = (name: RegExp) => screen.findByRole('textbox', { name });
const choosePlace = async ({ user }: App, name = PLACE) => chooseEntry(user, await screen.findByRole('combobox', { name: /^Place/ }), name);

async function chooseService({ user }: App, { title } = POS_SERVICE) {
  const services = within(await screen.findByRole('list', { name: 'Services' }));
  await user.click(services.getByRole('button', { name: new RegExp(title) }));
  await screen.findByRole('heading', { name: title });
}

/** Opens the form for a broken card reader and fills it in. */
async function fillPos(app: App) {
  await choosePlace(app);
  await chooseService(app);
  await app.user.type(await box(/^Description/), 'It stays dark.');
  await app.user.type(await box(/^Device number/), 'POS-17');
  await app.user.click(screen.getByRole('radio', { name: NO_POWER.label }));
}

async function check(app: App) {
  await press(app, 'Continue');
  await screen.findByRole('heading', { name: 'Check your request' });
}

const POS_BODY = {
  facilityId: SITE.id, locationId: BUILDING.id, assetId: null, categoryId: SUPPORT.id, title: POS_SERVICE.title, description: 'It stays dark.',
  definitionVersionId: published(POS_SERVICE, POS_FORM).versionId,
  answers: [{ fieldId: DEVICE.id, text: 'POS-17' }, { fieldId: FAULT_TYPE.id, optionIds: [NO_POWER.id] }],
};

test('each service asks for its own fields, and nothing of the first form goes with the second one', async () => {
  const server = portal();
  const app = await openApp(NEW, server);
  await fillPos(app);
  await press(app, 'Choose another service');
  const question = within(await screen.findByRole('alertdialog'));
  await app.user.click(question.getByRole('button', { name: 'Choose another service' }));

  await chooseService(app, RIDE_SERVICE);
  for (const name of [/^Pickup/, /^Destination/, /^Time/]) {
    expect(await box(name)).toHaveValue('');
  }

  expect(screen.getByRole('radio', { name: 'Van' })).not.toBeChecked();
  expect(screen.queryByRole('textbox', { name: /^Device number/ })).toBeNull();
  expect(screen.queryByRole('radio', { name: NO_POWER.label })).toBeNull();
  expect(await box(/^Subject/)).toHaveValue(RIDE_SERVICE.title);
  await app.user.type(await box(/^Pickup/), 'Main door');
  await app.user.type(await box(/^Destination/), 'Airport');
  await app.user.type(await box(/^Time/), '9:00');
  await app.user.click(screen.getByRole('radio', { name: 'Van' }));
  await app.user.type(await box(/^Description/), 'Two people.');
  await check(app);
  await press(app, 'Send the request');
  await waitFor(() => expect(server.sent(CREATE)).toHaveLength(1));
  const text = JSON.stringify(server.sent(CREATE));
  expect(text).toContain('Airport');
  expect(text).not.toContain(DEVICE.id);
  expect(text).not.toContain('POS-17');
});

test('the summary shows the answers, and after the request a new one starts empty', async () => {
  const server = portal();
  const app = await openApp(NEW, server);
  await fillPos(app);
  await check(app);
  expect(screen.getByText('POS-17')).toBeInTheDocument();
  expect(screen.getByText(NO_POWER.label)).toBeInTheDocument();
  await press(app, 'Send the request');
  await waitFor(() => expect(app.address()).toBe(SENT));
  expect(server.sent(CREATE)).toEqual([POS_BODY]);

  await app.router.navigate(NEW);
  await choosePlace(app);
  await chooseService(app);
  expect(await box(/^Device number/)).toHaveValue('');
  expect(await box(/^Description/)).toHaveValue('');
});

test('missing answers are named at their field before anything is sent', async () => {
  const server = portal();
  const app = await openApp(NEW, server);
  await choosePlace(app);
  await chooseService(app);
  await press(app, 'Continue');
  await waitFor(async () => expect(await box(/^Description/)).toHaveAccessibleDescription(/Fill in this field\./));
  expect(await box(/^Device number/)).toHaveAccessibleDescription(/An answer is required\./);
  expect(await box(/^Description/)).toHaveFocus();
  expect(server.sent(CREATE)).toEqual([]);
});

test('a service is found by a word and by its category', async () => {
  const app = await openApp(NEW, portal());
  await choosePlace(app);
  const services = () => within(screen.getByRole('list', { name: 'Services' }));
  await screen.findByRole('list', { name: 'Services' });
  await app.user.type(screen.getByLabelText('Search for a service'), 'pos');
  await waitFor(() => expect(services().queryByText(RIDE_SERVICE.title)).toBeNull());
  expect(services().getByText(POS_SERVICE.title)).toBeInTheDocument();

  await app.user.clear(screen.getByLabelText('Search for a service'));
  await screen.findByText(RIDE_SERVICE.title);
  const category = screen.getByRole('button', { name: /^Category/ });
  await app.user.click(category);
  await app.user.click(await listOf(category).findByRole('option', { name: 'Transport', hidden: true }));
  await waitFor(() => expect(services().queryByText(POS_SERVICE.title)).toBeNull());
  expect(services().getByText(RIDE_SERVICE.title)).toBeInTheDocument();
});

test('a request is sent once and its photo too, however often the person tries', async () => {
  let tries = 0;
  const server = portal({
    [CREATE]: () => {
      if (++tries === 1) {
        throw new TypeError('The connection is gone');
      }

      return problem(409, 'idempotency.replayed');
    },
  });
  const app = await openApp(NEW, server);
  await fillPos(app);
  await app.user.upload(screen.getByLabelText(/^Photo of the reader/, { selector: 'input[type=file]' }), chosenFile('reader.png', 'image/png'));
  await check(app);
  await press(app, 'Send the request');
  await waitFor(() => expect(server.sent(CREATE)).toHaveLength(1));
  await waitFor(() => expect(screen.getByRole('button', { name: 'Send the request' })).not.toHaveAttribute('aria-disabled'));
  await press(app, 'Send the request');
  await waitFor(() => expect(app.address()).toBe('/portal/requests'));

  expect(server.sent(FILES_ROUTE)).toHaveLength(1);
  expect(server.asked(FILES_ROUTE)).toEqual(['name=reader.png']);
  const [first, second] = server.calls.filter(({ route }) => route === CREATE);
  expect(first?.body).toMatchObject({ answers: [...POS_BODY.answers, { fieldId: READER_PHOTO.id, fileId: UPLOADED_ID }] });
  expect(second?.body).toEqual(first?.body);
  expect(first?.headers.get('Idempotency-Key')).toBeTruthy();
  expect(second?.headers.get('Idempotency-Key')).toBe(first?.headers.get('Idempotency-Key'));
});

test('a form that has changed is explained, and the answers that still fit are kept', async () => {
  const next = { ...POS_SERVICE, number: 2 };
  const cause = { ...FAULT_TYPE, id: 'cause', label: 'Cause' };
  const server = portal();
  const app = await openApp(NEW, server);
  await fillPos(app);
  await check(app);
  onCatalog(server, [next]).on({
    [CREATE]: () => problem(409, 'request_definition.changed'),
    [formRoute(next)]: () => published(next, form('Device', DEVICE, cause)),
  });
  await press(app, 'Send the request');
  await expectAlert('This form has changed in the meantime.');
  await expectAlert('Not taken over: Fault type');
  expect(await box(/^Device number/)).toHaveValue('POS-17');
  expect(await box(/^Description/)).toHaveValue('It stays dark.');
  expect(screen.getByRole('radiogroup', { name: /^Cause/ })).toBeInTheDocument();

  await app.user.click(screen.getByRole('radio', { name: NO_POWER.label }));
  await check(app);
  server.on({ [CREATE]: () => Response.json(POS_REQUEST, { status: 201 }) });
  await press(app, 'Send the request');
  await waitFor(() => expect(app.address()).toBe(SENT));
  expect(server.sent(CREATE).at(-1)).toMatchObject({ definitionVersionId: published(next, POS_FORM).versionId });
});

test('a service that is no longer offered leads back to the choice', async () => {
  const server = portal();
  const app = await openApp(NEW, server);
  await fillPos(app);
  await check(app);
  onCatalog(server, [RIDE_SERVICE]).on({ [CREATE]: () => problem(409, 'request_definition.archived') });
  await press(app, 'Send the request');
  await expectAlert('This service is no longer offered here.');
  expect(await screen.findByRole('list', { name: 'Services' })).toBeInTheDocument();
});

test('what the server finds at an answer stands at its field', async () => {
  const server = portal({ [CREATE]: () => problem(400, 'validation.failed', { errors: { [`answers.${DEVICE.id}`]: ['too_long'] } }) });
  const app = await openApp(NEW, server);
  await fillPos(app);
  await check(app);
  await press(app, 'Send the request');
  await waitFor(async () => expect(await box(/^Device number/)).toHaveAccessibleDescription(/This text is too long\./));
  expect(await box(/^Device number/)).toHaveFocus();
});

test('without a catalog the simple form stays', async () => {
  const off = () => ({ categories: [], services: { items: [], total: 0 } });
  const app = await openApp(NEW, portal({ [CATALOG_ROUTE]: off }));
  expect(await box(/^Subject/)).toHaveValue('');
  expect(screen.getByRole('combobox', { name: /^Category/ })).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Send the request' })).toBeInTheDocument();
  await choosePlace(app);
  expect(screen.queryByRole('list', { name: 'Services' })).toBeNull();
});

test('who finds no service asks with the simple form, and the place goes along', async () => {
  const server = portal();
  const app = await openApp(NEW, server);
  await choosePlace(app);
  await screen.findByRole('list', { name: 'Services' });
  await press(app, 'None of these fits');
  await chooseEntry(app.user, await screen.findByRole('combobox', { name: /^Category/ }), 'Water');
  await app.user.type(await box(/^Subject/), 'Leak');
  await app.user.type(await box(/^Description/), 'It drips.');
  await press(app, 'Send the request');
  await waitFor(() => expect(server.sent(CREATE)).toEqual([{
    facilityId: SITE.id, locationId: BUILDING.id, assetId: null, categoryId: WATER.id, title: 'Leak', description: 'It drips.',
  }]));
});

test('another organization sees nothing of the form, the search or the entries of the first one', async () => {
  let isSouth = false;
  const other = `/orgs/${SOUTH.id}`;
  const server = portal({
    'GET /me': () => memberOfTwo({ permissions: RIGHTS, ...(isSouth && { organization: { ...SOUTH, defaultLocale: 'en' } }) }),
    'POST /auth/organization': () => {
      isSouth = true;
      return undefined;
    },
    [`GET ${other}/settings/setup-tour`]: () => ({ isOpen: false, steps: [] }),
    [`GET ${other}/request-catalog`]: () => ({
      categories: [{ ...SUPPORT, id: 'south-category', name: 'House service' }],
      services: { items: [{ ...POS_SERVICE, id: 'south-service', categoryId: 'south-category', title: 'Broken window' }], total: 1 },
    }),
    [`GET ${other}/requests/locations`]: () => ({ items: [{ id: 'clinic', facilityId: 'clinic', kind: 'Facility', path: ['Clinic'] }], total: 1 }),
  });
  const app = await openApp(NEW, server);
  await fillPos(app);
  void app.router.navigate('/organizations/select');
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Leave' }));
  await app.user.click(await screen.findByRole('button', { name: 'Open South Clinic' }));
  await waitFor(() => expect(app.address()).toBe('/'));

  await app.router.navigate(NEW);
  expect(await screen.findByRole('combobox', { name: /^Place/ })).toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: /^Device number/ })).toBeNull();
  await choosePlace(app, 'Clinic');
  const services = within(await screen.findByRole('list', { name: 'Services' }));
  expect(services.getByText('Broken window')).toBeInTheDocument();
  expect(services.queryByText(POS_SERVICE.title)).toBeNull();
  expect(screen.queryByDisplayValue('POS-17')).toBeNull();
  expect(screen.queryByDisplayValue('It stays dark.')).toBeNull();
});

test('leaving a form with entries asks first', async () => {
  const app = await openApp(NEW, portal());
  await fillPos(app);
  await app.user.click(screen.getByRole('link', { name: 'All my requests' }));
  expect(await screen.findByRole('alertdialog', { name: 'Leave without saving?' })).toBeInTheDocument();
  expect(app.address()).toBe(NEW);
});

test('a sent request is read in the words of its own version, also when a newer one is open', async () => {
  const server = portal();
  onCatalog(server, [{ ...POS_SERVICE, number: 2 }]);
  await openApp(SENT, server);
  expect(await screen.findByText('POS-17')).toBeInTheDocument();
  expect(screen.getByText('Device number')).toBeInTheDocument();
  expect(screen.getByText(NO_POWER.label)).toBeInTheDocument();
  expect(server.asked(formRoute(POS_SERVICE))).toEqual([]);
});
