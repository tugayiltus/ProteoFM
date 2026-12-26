// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { GALLERY, galleryServer, HEATING_PUMP, LIFT_CHECK, WASTE_PUMP } from '../../../test/gallery';
import { openApp } from '../../../test/openApp';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { NEW_ROUND, PROCEDURES, procedureServer, PUMP_ROUND } from '../../../test/procedures';
import { listOf } from '../../../test/queries';

const LIST = '/ready-forms';
const PAGE = `${LIST}/${HEATING_PUMP.code}`;
const COPY = `POST ${GALLERY}/${HEATING_PUMP.code}/copy`;

const WRITER = account({ permissions: WHOLE_ORGANIZATION });
const READER = account({ permissions: [{ permission: 'ManageWorkOrders', facilityIds: null }] });

const COPIED = { ...NEW_ROUND, code: 'PMP-9', title: 'Pump service', origin: { code: HEATING_PUMP.code, version: 1 } };

function server(more: Record<string, Handler | Reply> = {}, person = WRITER) {
  const gallery = galleryServer();
  const api = new FakeApi({
    'GET /me': person,
    ...procedureServer({ item: COPIED, definition: { sections: [] } }).routes,
    ...gallery.routes,
    [`GET /orgs/${NORTH.id}/asset-categories`]: () => ({ items: [], total: 0 }),
    [`GET /orgs/${NORTH.id}/work-types`]: () => ({ items: [], total: 0 }),
    [COPY]: gallery.copyInto(COPIED, HEATING_PUMP.code),
    ...more,
  });
  return { api, gallery };
}

const rowOfCode = async (code: string) => within((await screen.findByText(code)).closest('tr') as HTMLElement);
const lastQuery = (api: FakeApi, size: number) => (
  Object.fromEntries(new URLSearchParams(api.asked(`GET ${GALLERY}`).filter((query) => query.includes(`pageSize=${size}`)).at(-1)))
);

test('two ready forms with the same title are told apart by code, sub sector and description', async () => {
  await openApp(LIST, server().api);
  const heating = await rowOfCode(HEATING_PUMP.code);
  const waste = await rowOfCode(WASTE_PUMP.code);
  for (const [row, form] of [[heating, HEATING_PUMP], [waste, WASTE_PUMP]] as const) {
    expect(row.getByRole('link', { name: 'Pump service' })).toHaveAttribute('href', `${LIST}/${form.code}?language=en`);
    expect(row.getByText(form.subSector.name)).toBeInTheDocument();
    expect(row.getByText(form.description)).toBeInTheDocument();
  }
});

test('every filter of the address reaches the server and is shown', async () => {
  const { api } = server();
  await openApp(`${LIST}?search=pump&sector=Housing&subSector=apartment_building&equipmentKind=pump&workKind=preventive&language=de`, api);
  expect(await screen.findByRole('link', { name: 'Pump service (de)' })).toBeInTheDocument();
  expect(screen.queryByText(WASTE_PUMP.code)).not.toBeInTheDocument();
  expect(lastQuery(api, 25)).toEqual({
    search: 'pump', sector: 'Housing', subSector: 'apartment_building', equipmentKind: 'pump', workKind: 'preventive',
    language: 'de', page: '1', pageSize: '25',
  });
  expect(screen.getByRole('searchbox', { name: 'Search ready forms' })).toHaveValue('pump');
  for (const [label, text] of [
    ['Sector', 'Housing'], ['Sub sector', 'Apartment building'], ['Kind of equipment', 'Pump'], ['Work type', 'Preventive'],
    ['Language of the forms', 'Deutsch'],
  ] as const) {
    await waitFor(() => expect(screen.getByRole('combobox', { name: label })).toHaveTextContent(text));
  }
});

test('a chosen mark stands in the address, and the way back from a form shows the same list', async () => {
  const { user, address, router } = await openApp(`${LIST}?page=1`, server().api);
  await rowOfCode(LIFT_CHECK.code);
  const kind = screen.getByRole('combobox', { name: 'Kind of equipment' });
  await user.click(kind);
  await user.click(await listOf(kind).findByRole('option', { name: 'Lift', hidden: true }));
  await waitFor(() => expect(screen.queryByText(HEATING_PUMP.code)).not.toBeInTheDocument());
  expect(address()).toBe(`${LIST}?equipmentKind=lift`);
  await user.click(screen.getByRole('link', { name: 'Lift check' }));
  expect(await screen.findByRole('heading', { level: 1, name: 'Lift check' })).toBeInTheDocument();
  await router.navigate(-1);
  await rowOfCode(LIFT_CHECK.code);
  expect(address()).toBe(`${LIST}?equipmentKind=lift`);
  expect(screen.queryByText(HEATING_PUMP.code)).not.toBeInTheDocument();
});

test('a mark that no form has stays visible, so that it can be taken away', async () => {
  const { user, address } = await openApp(`${LIST}?subSector=castle`, server().api);
  expect(await screen.findByText('No ready forms found.')).toBeInTheDocument();
  expect(screen.getByRole('combobox', { name: 'Sub sector' })).toHaveTextContent('castle');
  await user.click(screen.getByRole('button', { name: 'Clear Sub sector' }));
  await rowOfCode(LIFT_CHECK.code);
  expect(address()).toBe(LIST);
});

test('the list has pages', async () => {
  const { api } = server({ [`GET ${GALLERY}`]: () => ({ items: [LIFT_CHECK], total: 26 }) });
  await openApp(`${LIST}?page=2`, api);
  await rowOfCode(LIFT_CHECK.code);
  expect(lastQuery(api, 25)).toMatchObject({ page: '2' });
  expect(screen.getByRole('navigation', { name: /pagination/i })).toBeInTheDocument();
});

test('the page of a form shows its details, all its questions and the preview, and changes its language', async () => {
  const { api } = server();
  const { user, address } = await openApp(PAGE, api);
  expect(await screen.findByRole('heading', { level: 1, name: 'Pump service' })).toBeInTheDocument();
  expect(screen.getByText('Comes with ProteoFM')).toBeInTheDocument();
  expect(screen.getByText(HEATING_PUMP.code)).toBeInTheDocument();
  // The question depends on an answer, so only the list of the contents shows it.
  expect(within(screen.getByRole('list', { name: 'Checks' })).getByText('Where does it leak?')).toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: /Where does it leak/ })).not.toBeInTheDocument();
  await user.click(await screen.findByRole('radio', { name: 'Yes' }));
  expect(await screen.findByRole('textbox', { name: /Where does it leak/ })).toBeInTheDocument();

  const language = screen.getByRole('combobox', { name: 'Language of the forms' });
  await user.click(language);
  await user.click(await listOf(language).findByRole('option', { name: 'Français', hidden: true }));
  expect(await screen.findByRole('heading', { level: 1, name: 'Pump service (fr)' })).toBeInTheDocument();
  expect(address()).toBe(`${PAGE}?language=fr`);
  expect(screen.getByRole('radio', { name: 'Yes' })).toBeChecked();
  expect(screen.getByRole('link', { name: 'Back to the ready forms' })).toHaveAttribute('href', `${LIST}?language=fr`);
  const writes = api.calls.map(({ route }) => route).filter((route) => !route.startsWith('GET'));
  expect(new Set(writes)).toEqual(new Set([`POST ${GALLERY}/${HEATING_PUMP.code}/preview`]));
});

test('a copy sends the shown version with title and language, and leads to the new draft', async () => {
  const { api } = server();
  const { user, address } = await openApp(`${PAGE}?language=de`, api);
  await user.click(await screen.findByRole('button', { name: 'Copy into the library' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Copy Pump service (de)' }));
  const language = dialog.getByRole('combobox', { name: 'Language of the forms' });
  await user.click(language);
  await user.click(await listOf(language).findByRole('option', { name: 'Español', hidden: true }));
  expect(await dialog.findByText('Without a title of its own the copy is called “Pump service (es)”.')).toBeInTheDocument();
  await user.type(dialog.getByRole('textbox', { name: /^Title/ }), ' Our pumps ');
  const code = dialog.getByRole('textbox', { name: /^Code/ });
  await user.clear(code);
  await user.type(code, 'PMP-9');
  await user.click(dialog.getByRole('button', { name: 'Copy' }));
  await waitFor(() => expect(address()).toBe(`/procedures/${COPIED.id}/edit`));
  expect(api.sent(COPY)).toEqual([{ code: 'PMP-9', version: 1, title: 'Our pumps', language: 'es' }]);
});

test('without a title of its own the server names the copy', async () => {
  const { api } = server();
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Copy into the library' }));
  await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Copy' }));
  await waitFor(() => expect(api.sent(COPY)).toEqual([{ code: HEATING_PUMP.code, version: 1, title: null, language: 'en' }]));
});

test('a copy after a lost connection is the same request', async () => {
  let tries = 0;
  const { api } = server({
    [COPY]: () => {
      if (++tries === 1) {
        throw new TypeError('The connection is lost');
      }

      return Response.json(COPIED, { status: 201 });
    },
  });
  const { user, address } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Copy into the library' }));
  const save = within(await screen.findByRole('dialog')).getByRole('button', { name: 'Copy' });
  await user.click(save);
  expect(await screen.findByText(/^It is not certain that this was saved/)).toBeInTheDocument();
  await user.click(save);
  await waitFor(() => expect(address()).toBe(`/procedures/${COPIED.id}/edit`));
  const keys = api.calls.filter(({ route }) => route === COPY).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(keys[0]).toBeTruthy();
  expect(new Set(keys).size).toBe(1);
});

test('a newer form is shown before it can be copied', async () => {
  const { api, gallery } = server();
  const { user, address } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Copy into the library' }));
  gallery.renew(HEATING_PUMP.code);
  await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Copy' }));
  await expectAlert('Someone else has changed this in the meantime.');
  await user.click(screen.getByRole('button', { name: 'Load the current version' }));
  expect(await screen.findByText('This form has changed. You now see version 2. Look at it before you copy it.')).toBeInTheDocument();
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Copy into the library' }));
  await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Copy' }));
  await waitFor(() => expect(address()).toBe(`/procedures/${COPIED.id}/edit`));
  expect(api.sent(COPY)).toMatchObject([{ version: 1 }, { version: 2 }]);
});

test('whoever only reads the library looks at the forms without copying them', async () => {
  await openApp(PAGE, server({}, READER).api);
  expect(await screen.findByRole('radio', { name: 'Yes' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Copy into the library' })).not.toBeInTheDocument();
});

test('an empty library leads to the ready forms', async () => {
  const { user, address } = await openApp('/procedures', server({ [`GET ${PROCEDURES}`]: () => ({ items: [], total: 0 }) }).api);
  await user.click(await screen.findByRole('link', { name: 'Start with a ready form' }));
  expect(address()).toBe(LIST);
  await rowOfCode(LIFT_CHECK.code);
});

test('the library and the page of a copy name the ready form', async () => {
  const { user } = await openApp('/procedures', server({ [`GET ${PROCEDURES}`]: () => ({ items: [COPIED, PUMP_ROUND], total: 2 }) }).api);
  expect(await screen.findByRole('link', { name: 'Ready forms' })).toHaveAttribute('href', LIST);
  expect((await rowOfCode('PMP-9')).getByText('Copied from heating-pump-service, version 1')).toBeInTheDocument();
  expect((await rowOfCode('PMP-1')).queryByText(/^Copied from/)).not.toBeInTheDocument();
  await user.click(screen.getByRole('link', { name: 'Pump service' }));
  expect(await screen.findByRole('link', { name: 'heating-pump-service, version 1' })).toHaveAttribute('href', `${PAGE}?language=en`);
});

test('a title brings suggestions that open in a tab of their own and leave the writing alone', async () => {
  const { api } = server();
  const { user } = await openApp('/procedures', api);
  await user.click(await screen.findByRole('button', { name: 'New procedure' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'New procedure' }));
  const title = dialog.getByRole('textbox', { name: /^Title/ });
  await user.type(title, 'Pu');
  expect(api.asked(`GET ${GALLERY}`)).toEqual([]);
  await user.type(title, 'mp round');
  expect(await dialog.findByText('2 ready forms fit this title.')).toHaveAttribute('role', 'status');
  const [first] = within(dialog.getByRole('list', { name: 'Ready forms' })).getAllByRole('link');
  expect(first).toHaveAttribute('href', `${PAGE}?language=en`);
  expect(first).toHaveAttribute('target', '_blank');
  expect(title).toHaveFocus();
  expect(title).toHaveValue('Pump round');
  expect(lastQuery(api, 3)).toMatchObject({ suggestFor: 'Pump round', language: 'en' });
  await user.clear(title);
  await waitFor(() => expect(dialog.queryByRole('list', { name: 'Ready forms' })).not.toBeInTheDocument());
});
