// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { HEARD, onRecording, TRANSCRIPTS } from '../../../test/assistance';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { CREATE_READ } from '../../../test/fieldRules';
import { chosenFile } from '../../../test/files';
import { BUILDING, OTHER_SITE, SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, memberOfTwo, NORTH, SOUTH } from '../../../test/people';
import { chooseEntry, listOf, typeOver, typeOverAndLeave } from '../../../test/queries';
import {
  CATALOG_ROUTE, DEVICE, FAULT_TYPE, FILES_ROUTE, form, FOUND_AT, formRoute, NEEDED_ON, NO_POWER, onCatalog, OTHER_FAULT, POS_FORM, POS_REQUEST, POS_SERVICE,
  published, READER_PHOTO, RIDE_SERVICE, SHELF, SUPPORT, TRANSPORT, UPLOADED_ID,
} from '../../../test/requestCatalog';
import { SCANNED } from '../../../test/requests';
import { WATER } from '../../../test/workCatalog';
import type { components } from '../../api/schema';

type CreationProof = components['schemas']['CreationProof'];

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

async function changePlace(app: App, name: string) {
  await press(app, 'Clear selection');
  await choosePlace(app, name);
}

/** What the server says when the service was archived or moved while its form was open. */
const wrongTarget = (field: string) => problem(422, 'work_order.wrong_target', { errors: { [field]: ['not_supported'] } });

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
  expect(await box(/^Description/)).toHaveValue('');
  await app.user.type(await box(/^Pickup/), 'Main door');
  await app.user.type(await box(/^Destination/), 'Airport');
  await app.user.type(await box(/^Time/), '9:00');
  await app.user.click(screen.getByRole('radio', { name: 'Van' }));
  await app.user.type(await box(/^Description/), 'Two people.');
  await check(app);
  await press(app, 'Send the request');
  await waitFor(() => expect(server.sent(CREATE)).toHaveLength(1));
  expect(server.sent(CREATE)).toMatchObject([{ title: RIDE_SERVICE.title, description: 'Two people.' }]);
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

  // Before the page of the request shows, the form would stay open and keep its answers.
  await screen.findByRole('heading', { name: POS_REQUEST.title });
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

test('a text that is no day stops the form, so the day before it is not sent', async () => {
  const server = portal({ [formRoute(POS_SERVICE)]: () => published(POS_SERVICE, form('Device', NEEDED_ON)) });
  const app = await openApp(NEW, server);
  await choosePlace(app);
  await chooseService(app);
  await app.user.type(await box(/^Description/), 'It stays dark.');
  const day = await screen.findByLabelText<HTMLInputElement>(/^Needed on/);
  await typeOver(app.user, day, '2027-01-20');
  await typeOver(app.user, day, 'no day');
  await press(app, 'Continue');
  await waitFor(() => expect(day).toHaveAccessibleDescription(/Check this value\./));
  expect(day).toBeInvalid();
  expect(screen.queryByRole('heading', { name: 'Check your request' })).not.toBeInTheDocument();
  expect(server.sent(CREATE)).toEqual([]);

  await typeOver(app.user, day, '2027-01-21');
  await check(app);
  await press(app, 'Send the request');
  await waitFor(() => expect(server.sent(CREATE)).toEqual([expect.objectContaining({ answers: [{ fieldId: NEEDED_ON.id, date: '2027-01-21' }] })]));
});

test('a text that is no number stops the form, so the number before it is not sent', async () => {
  const server = portal({ [formRoute(POS_SERVICE)]: () => published(POS_SERVICE, form('Device', SHELF)) });
  const app = await openApp(NEW, server);
  await choosePlace(app);
  await chooseService(app);
  await app.user.type(await box(/^Description/), 'It stays dark.');
  const shelf = await screen.findByRole<HTMLInputElement>('spinbutton', { name: /^Shelf/ });
  await typeOverAndLeave(app.user, shelf, '4');
  await typeOverAndLeave(app.user, shelf, 'many');
  await press(app, 'Continue');
  await waitFor(() => expect(shelf).toHaveAccessibleDescription(/Check this value\./));
  expect(shelf).toBeInvalid();
  expect(screen.queryByRole('heading', { name: 'Check your request' })).not.toBeInTheDocument();
  expect(server.sent(CREATE)).toEqual([]);

  await typeOverAndLeave(app.user, shelf, '5');
  await check(app);
  await press(app, 'Send the request');
  await waitFor(() => expect(server.sent(CREATE)).toEqual([expect.objectContaining({ answers: [{ fieldId: SHELF.id, number: 5 }] })]));
});

test('a place stops the form as long as one of its two numbers cannot be read', async () => {
  const server = portal({ [formRoute(POS_SERVICE)]: () => published(POS_SERVICE, form('Device', FOUND_AT)) });
  const app = await openApp(NEW, server);
  await choosePlace(app);
  await chooseService(app);
  await app.user.type(await box(/^Description/), 'It stays dark.');
  const latitude = await screen.findByRole<HTMLInputElement>('spinbutton', { name: /^Latitude/ });
  const longitude = screen.getByRole<HTMLInputElement>('spinbutton', { name: /^Longitude/ });
  await typeOverAndLeave(app.user, latitude, '41');
  await typeOverAndLeave(app.user, longitude, '29');
  await typeOverAndLeave(app.user, longitude, 'east');
  // The other number is right, and that says nothing about this one.
  await typeOverAndLeave(app.user, latitude, '42');
  await press(app, 'Continue');
  await waitFor(() => expect(longitude).toHaveAccessibleDescription(/Check this value\./));
  expect(longitude).toBeInvalid();
  expect(screen.queryByRole('heading', { name: 'Check your request' })).not.toBeInTheDocument();
  expect(server.sent(CREATE)).toEqual([]);

  await typeOverAndLeave(app.user, longitude, '30');
  await check(app);
  await press(app, 'Send the request');
  await waitFor(() => expect(server.sent(CREATE)).toEqual([expect.objectContaining({ answers: [{ fieldId: FOUND_AT.id, latitude: 42, longitude: 30 }] })]));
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
  onCatalog(server, [RIDE_SERVICE]).on({ [CREATE]: () => wrongTarget('definitionVersionId') });
  await press(app, 'Send the request');
  await expectAlert('This service is no longer offered here.');
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Service' })).toHaveFocus());
  await chooseService(app, RIDE_SERVICE);
  expect(await box(/^Description/)).toHaveValue('');
});

test('a service that has only moved to another category is taken over with its answers', async () => {
  const server = portal();
  const app = await openApp(NEW, server);
  await fillPos(app);
  await check(app);
  onCatalog(server, [{ ...POS_SERVICE, categoryId: TRANSPORT.id }]).on({ [CREATE]: () => wrongTarget('categoryId') });
  await press(app, 'Send the request');
  await expectAlert('This form has changed in the meantime.');
  expect(await box(/^Device number/)).toHaveValue('POS-17');

  await check(app);
  server.on({ [CREATE]: () => Response.json(POS_REQUEST, { status: 201 }) });
  await press(app, 'Send the request');
  await waitFor(() => expect(app.address()).toBe(SENT));
  expect(server.sent(CREATE).at(-1)).toEqual({ ...POS_BODY, categoryId: TRANSPORT.id });
});

test('a renewal that failed can be tried again', async () => {
  const server = portal();
  const app = await openApp(NEW, server);
  await fillPos(app);
  await check(app);
  server.on({ [CREATE]: () => wrongTarget('definitionVersionId'), [CATALOG_ROUTE]: () => problem(500, 'server.error') });
  await press(app, 'Send the request');
  const again = await screen.findByRole('button', { name: 'Try again' });
  onCatalog(server, [RIDE_SERVICE]);
  await app.user.click(again);
  await expectAlert('This service is no longer offered here.');
  expect(screen.queryByRole('button', { name: 'Try again' })).toBeNull();
});

test('a form that arrives after the change to another facility is not opened', async () => {
  let arrive = () => {};
  const late = new Promise<void>((resolve) => {
    arrive = resolve;
  });
  const server = portal({
    [formRoute(POS_SERVICE)]: async () => {
      await late;
      return published(POS_SERVICE, POS_FORM);
    },
  });
  const app = await openApp(NEW, server);
  await choosePlace(app);
  const services = within(await screen.findByRole('list', { name: 'Services' }));
  await app.user.click(services.getByRole('button', { name: new RegExp(POS_SERVICE.title) }));
  await waitFor(() => expect(server.asked(formRoute(POS_SERVICE))).toHaveLength(1));
  await changePlace(app, 'West site');
  arrive();
  // The other service is asked for after the late answer, so its form is the last one to open.
  await chooseService(app, RIDE_SERVICE);
  expect(screen.queryByRole('textbox', { name: /^Device number/ })).toBeNull();
  expect(screen.queryByRole('heading', { name: POS_SERVICE.title })).toBeNull();
});

test('changed content goes out after a request without an answer only when the person says so', async () => {
  const server = portal({
    [CREATE]: () => {
      throw new TypeError('The connection is gone');
    },
  });
  const app = await openApp(NEW, server);
  await fillPos(app);
  await check(app);
  await press(app, 'Send the request');
  await expectAlert('There is no connection to the server.');
  await press(app, 'Change something');
  await app.user.type(await box(/^Description/), ' It beeps.');
  await check(app);
  server.on({ [CREATE]: () => Response.json(POS_REQUEST, { status: 201 }) });
  await press(app, 'Send the request');
  await expectAlert('Your first request may have arrived');
  const links = screen.getAllByRole('link', { name: /All my requests/ });
  expect(links.some((link) => link.getAttribute('target') === '_blank')).toBe(true);
  expect(server.sent(CREATE)).toHaveLength(1);

  await press(app, 'Send the changed request');
  await waitFor(() => expect(app.address()).toBe(SENT));
  const [first, second] = server.calls.filter(({ route }) => route === CREATE);
  expect(second?.body).toMatchObject({ description: 'It stays dark. It beeps.' });
  expect(second?.headers.get('Idempotency-Key')).not.toBe(first?.headers.get('Idempotency-Key'));
});

test('a refused form leads the focus into a group of choices', async () => {
  const several = { ...FAULT_TYPE, type: 'multipleChoice' as const, options: [NO_POWER, OTHER_FAULT] };
  const server = portal({ [formRoute(POS_SERVICE)]: () => published(POS_SERVICE, form('Device', FAULT_TYPE)) });
  const app = await openApp(NEW, server);
  await choosePlace(app);
  await chooseService(app);
  await app.user.type(await box(/^Description/), 'It stays dark.');
  await press(app, 'Continue');
  await waitFor(() => expect(screen.getByRole('radio', { name: NO_POWER.label })).toHaveFocus());

  await press(app, 'Choose another service');
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Choose another service' }));
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Service' })).toHaveFocus());
  server.on({ [formRoute(POS_SERVICE)]: () => published(POS_SERVICE, form('Device', several)) });
  await chooseService(app);
  await app.user.type(await box(/^Description/), 'It stays dark.');
  await press(app, 'Continue');
  await waitFor(() => expect(screen.getByRole('checkbox', { name: NO_POWER.label })).toHaveFocus());
});

test('two sections with the same title stay two in the summary', async () => {
  const sections = [DEVICE, FAULT_TYPE].map((field) => ({ id: `part-${field.id}`, title: 'Part', fields: [field] }));
  const app = await openApp(NEW, portal({ [formRoute(POS_SERVICE)]: () => published(POS_SERVICE, { sections }) }));
  await fillPos(app);
  await check(app);
  expect(screen.getAllByText('Part')).toHaveLength(2);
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

test('a condition of the rules is asked in the form of a service, and a second try with a proof stays the same request', async () => {
  let tries = 0;
  const server = portal({
    [`GET ${ORG}/field-rules/creation`]: () => [CREATE_READ],
    [CREATE]: ({ proof }: { proof?: CreationProof }) => {
      tries += 1;
      return proof?.declared?.length && tries > 1
        ? Response.json(POS_REQUEST, { status: 201 })
        : problem(422, 'field_rule.document_required', { errors: { [CREATE_READ.id]: ['field_rule.document_required'] } });
    },
  });
  const app = await openApp(NEW, server);
  await fillPos(app);
  expect(screen.getByRole('group', { name: 'Document read' })).toBeInTheDocument();
  await check(app);
  await press(app, 'Send the request');
  const read = within(await screen.findByRole('group', { name: 'Document read' }));
  expect(read.getByText('Read the document and confirm it first.')).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('heading', { name: POS_SERVICE.title })).toHaveFocus());
  await app.user.click(read.getByRole('checkbox', { name: 'I have read it' }));
  await check(app);
  await press(app, 'Send the request');
  await waitFor(() => expect(app.address()).toBe(SENT));
  const [first, second] = server.sent(CREATE);
  expect(first).not.toHaveProperty('proof');
  expect(second).toEqual({ ...first as object, proof: { declared: [CREATE_READ.id], position: null } });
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

test('the simple form offers only categories without a service, and the way back keeps the description', async () => {
  const support = { ...WATER, id: SUPPORT.id, name: SUPPORT.name };
  const categories = `GET ${ORG}/request-categories`;
  const server = portal({ [categories]: () => ({ items: [WATER, support], total: 2 }) });
  const app = await openApp(NEW, server);
  await choosePlace(app);
  await screen.findByRole('list', { name: 'Services' });
  await press(app, 'None of these fits');
  await app.user.click(await screen.findByRole('combobox', { name: /^Category/ }));
  expect(await screen.findByRole('option', { name: WATER.name, hidden: true })).toBeInTheDocument();
  expect(screen.queryByRole('option', { name: SUPPORT.name, hidden: true })).toBeNull();
  await app.user.type(await box(/^Description/), 'It stays dark.');
  await press(app, 'Back to the services');
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Service' })).toHaveFocus());

  server.on({ [categories]: () => ({ items: [support], total: 1 }) });
  await press(app, 'None of these fits');
  expect(await screen.findByText(/has its own service/)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Send the request' })).toBeNull();
  await press(app, 'Back to the services');
  await chooseService(app);
  expect(await box(/^Description/)).toHaveValue('It stays dark.');
});

test('a service that was published while the simple form was open can be reached', async () => {
  const off = () => ({ categories: [], services: { items: [], total: 0 } });
  const server = portal({ [CATALOG_ROUTE]: off, [CREATE]: () => problem(409, 'request_definition.required') });
  const app = await openApp(NEW, server);
  await choosePlace(app);
  await chooseEntry(app.user, await screen.findByRole('combobox', { name: /^Category/ }), WATER.name);
  await app.user.type(await box(/^Subject/), 'Reader');
  await app.user.type(await box(/^Description/), 'It stays dark.');
  onCatalog(server);
  await press(app, 'Send the request');
  await app.user.click(await screen.findByRole('button', { name: 'Back to the services' }));
  await chooseService(app);
  expect(await box(/^Description/)).toHaveValue('It stays dark.');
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

test('a changed title counts as an entry', async () => {
  const app = await openApp(NEW, portal());
  await choosePlace(app);
  await chooseService(app);
  await app.user.type(await box(/^Subject/), ' at the counter');
  await press(app, 'Choose another service');
  expect(await screen.findByRole('alertdialog', { name: 'Choose another service' })).toBeInTheDocument();
});

const AT_PLACE = `GET ${ORG}/requests/locations/${BUILDING.id}`;
const HERE = { id: BUILDING.id, facilityId: SITE.id, kind: 'Building', path: ['Main site', 'Laboratory'] };

test('the address of a location fills the place, and its services are offered at once', async () => {
  const server = portal({ [AT_PLACE]: () => HERE });
  const app = await openApp(`${NEW}?location=${BUILDING.id}`, server);
  await chooseService(app);
  expect(screen.getByRole('button', { name: new RegExp(PLACE) })).toBeInTheDocument();
  await app.user.type(await box(/^Description/), 'It stays dark.');
  await app.user.type(await box(/^Device number/), 'POS-17');
  await app.user.click(screen.getByRole('radio', { name: NO_POWER.label }));
  await check(app);
  await press(app, 'Send the request');
  await waitFor(() => expect(server.sent(CREATE)).toEqual([POS_BODY]));
});

test('an address with another location asks before the entries get lost', async () => {
  const app = await openApp(NEW, portal({ [AT_PLACE]: () => HERE }));
  await fillPos(app);
  void app.router.navigate(`${NEW}?location=${BUILDING.id}`);
  expect(await screen.findByRole('alertdialog', { name: 'Leave without saving?' })).toBeInTheDocument();
  expect(app.address()).toBe(NEW);
});

test('an address with another asset asks before the entries get lost', async () => {
  const app = await openApp(NEW, portal({ [`GET ${ORG}/requests/assets/${SCANNED.id}`]: () => SCANNED }));
  await fillPos(app);
  void app.router.navigate(`${NEW}?asset=${SCANNED.id}`);
  expect(await screen.findByRole('alertdialog', { name: 'Leave without saving?' })).toBeInTheDocument();
  expect(app.address()).toBe(NEW);
  expect(await box(/^Device number/)).toHaveValue('POS-17');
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

test('a request with a service takes a recording too', async () => {
  const confirm = `POST ${TRANSCRIPTS}/${HEARD.id}/confirm`;
  const server = onRecording(portal({ [confirm]: () => Response.json(POS_REQUEST, { status: 201 }) }));
  const app = await openApp(NEW, server);
  await choosePlace(app);
  await chooseService(app);
  await app.user.upload(screen.getByLabelText(/^Sound file/, { selector: 'input[type=file]' }), chosenFile('leak.ogg', 'audio/ogg'));
  await press(app, 'Write the words down');
  await waitFor(async () => expect(await box(/^Description/)).toHaveValue(HEARD.text));
  await app.user.type(await box(/^Device number/), 'POS-17');
  await app.user.click(screen.getByRole('radio', { name: NO_POWER.label }));
  await check(app);
  await press(app, 'Send the request');
  await waitFor(() => expect(server.sent(confirm)).toMatchObject([{ version: HEARD.version, request: { description: HEARD.text } }]));
  expect(server.sent(CREATE)).toEqual([]);
});
