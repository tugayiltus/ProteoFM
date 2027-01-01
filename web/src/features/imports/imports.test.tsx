// @vitest-environment jsdom
import { File as NodeFile } from 'node:buffer';
import { screen, waitFor } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { APPLIED, BLOCKED, BLOCKED_REST, importAnswers, IMPORTS, LOCATIONS_CSV, PREVIEW, READY } from '../../../test/imports';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { chooseEntry, listOf } from '../../../test/queries';
import { LARGEST_IMPORT } from './imports';

const APPLY = `POST ${IMPORTS}/${READY.id}/apply`;
const READ = `GET ${IMPORTS}/${READY.id}`;
const created = (body: object) => Response.json(body, { status: 201 });
const lost = () => { throw new TypeError('Failed to fetch'); };

const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: WHOLE_ORGANIZATION }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  ...importAnswers(),
  [PREVIEW]: () => created(READY),
  ...more,
});

// Vitest cannot send a file of jsdom, so the page gets the file and the form of Node. The form has no name to import.
beforeEach(async () => {
  const form = await new Response('', { headers: { 'Content-Type': 'application/x-www-form-urlencoded' } }).formData();
  vi.stubGlobal('File', NodeFile);
  vi.stubGlobal('FormData', form.constructor);
});

afterEach(() => {
  vi.restoreAllMocks();
});

async function choose(user: UserEvent, field: string, option: string) {
  const selector = await screen.findByRole('combobox', { name: field });
  await user.click(selector);
  // jsdom knows no popover, so an open list still counts as hidden.
  await user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
}

const chooseFile = async (user: UserEvent, content: BlobPart, name = 'places.csv') => {
  const picker = await screen.findByLabelText(/^CSV file/, { selector: 'input[type=file]' });
  await user.upload(picker, new File([content], name, { type: 'text/csv' }));
};

/** Opens the page with the kind, the site and the file chosen. */
async function prepare(api: FakeApi, content = LOCATIONS_CSV) {
  const app = await openApp('/admin/imports', api);
  await choose(app.user, 'Type of data', 'Locations');
  await chooseEntry(app.user, screen.getByRole('button', { name: /^Site/ }), 'Main site');
  await chooseFile(app.user, content);
  await screen.findByRole('button', { name: 'Check the file' });
  return app;
}

async function openPreview(api: FakeApi) {
  const app = await prepare(api);
  await app.user.click(screen.getByRole('button', { name: 'Check the file' }));
  await screen.findByRole('heading', { name: 'Preview' });
  return app;
}

const apply = (user: UserEvent) => user.click(screen.getByRole('button', { name: 'Import 2 rows' }));

/** The text parts of the form that the server has received. */
function sentParts(api: FakeApi) {
  const body = api.sent(PREVIEW).at(-1) as { text: string };
  const part = (name: string) => new RegExp(`name="${name}"\r\n\r\n([^\r]*)\r\n`).exec(body.text)?.[1];
  return { kind: part('kind'), facilityId: part('facilityId'), mapping: JSON.parse(part('mapping') ?? 'null') as unknown, text: body.text };
}

const keysOf = (api: FakeApi) => api.calls.filter(({ route }) => route === APPLY).map(({ headers }) => headers.get('Idempotency-Key'));

/** jsdom can neither store a file nor give one an address. */
function catchDownloads() {
  const names: string[] = [];
  Object.assign(URL, { createObjectURL: () => 'blob:sample', revokeObjectURL: () => undefined });
  vi.spyOn(HTMLElement.prototype, 'click').mockImplementation(function click(this: HTMLElement) {
    names.push(this.getAttribute('download') ?? '');
  });
  return names;
}

test('a person without the right finds no entry and no form', async () => {
  const permissions = WHOLE_ORGANIZATION.filter(({ permission }) => permission !== 'ImportData');
  const api = server({ 'GET /me': account({ permissions }) });
  await openApp('/admin/imports', api);
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByRole('link', { name: 'Import', hidden: true })).not.toBeInTheDocument();
  expect(screen.queryByRole('combobox', { name: 'Type of data' })).not.toBeInTheDocument();
  expect(api.calls.some(({ route }) => route.includes('/imports'))).toBe(false);
});

test('a file is checked, then imported with a key, and the result leads to the records', async () => {
  const api = server({ [APPLY]: () => created(APPLIED) });
  const app = await openPreview(api);
  expect(screen.getByRole('heading', { name: 'Preview' })).toHaveFocus();
  expect(screen.getByText(/Nothing is saved yet/)).toBeInTheDocument();
  expect(screen.getByText('This code is already in use.')).toBeInTheDocument();

  const sent = sentParts(api);
  expect(sent).toMatchObject({ kind: 'Locations', facilityId: SITE.id });
  expect(sent.mapping).toEqual([{ header: 'code', field: 'code' }, { header: 'name', field: 'name' }, { header: 'type', field: 'type' }]);
  expect(sent.text).toContain('Pump house');
  // The name of a file can tell something about people.
  expect(sent.text).not.toContain('places.csv');

  await apply(app.user);
  expect(await screen.findByRole('heading', { name: 'The import is finished' })).toHaveFocus();
  expect(screen.getByText('2 records were added.')).toBeInTheDocument();
  expect(screen.getByText('1 row existed already and was skipped.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Show the locations' })).toHaveAttribute('href', expect.stringContaining(SITE.id));
  expect(api.sent(APPLY)).toEqual([{ version: READY.version }]);
  expect(keysOf(api)[0]).toMatch(/^[0-9a-f-]{36}$/);
  expect(app.address()).toBe('/admin/imports');
  expect(JSON.stringify(window.localStorage)).not.toContain('Pump house');
  expect(window.sessionStorage).toHaveLength(0);

  await app.user.click(screen.getByRole('button', { name: 'Import another file' }));
  expect(await screen.findByRole('combobox', { name: 'Type of data' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Check the file' })).not.toBeInTheDocument();
});

test('an imported price list leads to the offers', async () => {
  const app = await openPreview(server({ [APPLY]: () => created({ ...APPLIED, kind: 'Offers' }) }));
  await apply(app.user);
  expect(await screen.findByRole('link', { name: 'Show the offers' })).toHaveAttribute('href', '/purchasing/offers');
});

test('the template can be stored, and its fields are the choices of a column', async () => {
  const names = catchDownloads();
  const app = await openApp('/admin/imports', server());
  await choose(app.user, 'Type of data', 'Assets');
  await app.user.click(await screen.findByRole('button', { name: 'Download the template' }));
  await waitFor(() => expect(names).toEqual(['Assets.csv']));

  await chooseEntry(app.user, screen.getByRole('button', { name: /^Site/ }), 'Main site');
  await chooseFile(app.user, 'code,Power in kW\nP1,4');
  await choose(app.user, 'Power in kW', 'Attribute power');
  expect(screen.getByRole('combobox', { name: 'Power in kW' })).toHaveTextContent('Attribute power');
});

test('an unknown column and a missing field are told at their place and can be corrected', async () => {
  let answer: () => Reply = () => problem(400, 'import.mapping', {
    errors: { 'columns.2': ['import.column_unknown'], 'columns.4': ['import.column_unknown'], 'fields.name': ['required'] },
  });
  const api = server({ [PREVIEW]: () => answer() });
  const app = await prepare(api, 'code,Label,type,Note\nB7,Pump house,Building,new');
  await app.user.click(screen.getByRole('button', { name: 'Check the file' }));
  await expectAlert('No column stands for: Name.');
  expect(sentParts(api).mapping).toEqual([{ header: 'code', field: 'code' }, { header: 'type', field: 'type' }]);
  await waitFor(() => expect(screen.getByRole('combobox', { name: 'Label' })).toHaveFocus());
  expect(screen.getByRole('combobox', { name: 'Label' })).toBeInvalid();
  expect(screen.getByRole('combobox', { name: 'Note' })).toBeInvalid();

  await choose(app.user, 'Label', 'Name');
  await waitFor(() => expect(alertText()).not.toContain('No column stands for'));
  expect(screen.getByRole('combobox', { name: 'Label' })).not.toBeInvalid();
  expect(screen.getByRole('combobox', { name: 'Note' })).toBeInvalid();
  await choose(app.user, 'Note', 'Leave the column out');

  answer = () => created(READY);
  await app.user.click(screen.getByRole('button', { name: 'Check the file' }));
  await screen.findByRole('heading', { name: 'Preview' });
  expect(sentParts(api).mapping).toContainEqual({ header: 'Label', field: 'name' });
  expect(sentParts(api).mapping).toContainEqual({ header: 'Note', field: null });
});

test('faulty rows block the import, are read page by page and can be stored', async () => {
  const names = catchDownloads();
  const api = server({ [PREVIEW]: () => created(BLOCKED), [`GET ${IMPORTS}/${BLOCKED.id}`]: () => BLOCKED_REST });
  const app = await openPreview(api);
  expect(screen.getByText(/Some rows are faulty/)).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Import 0 rows' })).toHaveAttribute('aria-disabled', 'true');
  // The headers and the first page.
  expect(screen.getAllByRole('row')).toHaveLength(26);

  await app.user.click(screen.getByRole('button', { name: /next/i }));
  await waitFor(() => expect(screen.getAllByRole('row')).toHaveLength(6));
  expect(api.asked(`GET ${IMPORTS}/${BLOCKED.id}`)).toEqual(['page=2&pageSize=25']);

  await app.user.click(screen.getByRole('button', { name: 'Download the errors' }));
  await waitFor(() => expect(names).toEqual(['errors.csv']));
  expect(api.asked(`GET ${IMPORTS}/${BLOCKED.id}/errors`)).toEqual(['language=en']);
});

test('a change after the preview takes the preview away', async () => {
  const app = await openPreview(server());
  await choose(app.user, 'name', 'Leave the column out');
  expect(screen.queryByRole('heading', { name: 'Preview' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Import 2 rows' })).not.toBeInTheDocument();
});

test('a lost connection is never told as success, and the next try sends the same key', async () => {
  let answer: () => Reply = lost;
  const api = server({ [APPLY]: () => answer(), [READ]: () => READY });
  const app = await openPreview(api);
  await apply(app.user);
  await expectAlert('It is not certain whether the import has finished.');
  expect(alertText()).toContain('There is no connection to the server.');
  expect(screen.queryByRole('heading', { name: 'The import is finished' })).not.toBeInTheDocument();

  answer = () => created(APPLIED);
  await apply(app.user);
  await screen.findByRole('heading', { name: 'The import is finished' });
  const keys = keysOf(api);
  expect(keys).toHaveLength(2);
  expect(keys[0]).toBeTruthy();
  expect(keys[1]).toBe(keys[0]);
});

test('an answer that was lost on its way is found again', async () => {
  const app = await openPreview(server({ [APPLY]: lost, [READ]: () => APPLIED }));
  await apply(app.user);
  await screen.findByRole('heading', { name: 'The import is finished' });
  expect(alertText()).toBe('');
});

test('a repeated try is led to the result of the first one', async () => {
  const other = { ...APPLIED, id: BLOCKED.id };
  const app = await openPreview(server({
    [APPLY]: () => problem(409, 'idempotency.replayed', {}, { Location: `/api/v1${IMPORTS}/${other.id}` }),
    [`GET ${IMPORTS}/${other.id}`]: () => other,
  }));
  await apply(app.user);
  await screen.findByRole('heading', { name: 'The import is finished' });
});

test.each([
  ['import.outdated', 'Something has changed since the preview.'],
  ['import.expired', 'This preview is too old.'],
])('after %s only a new check goes on', async (code, text) => {
  const api = server({ [APPLY]: () => problem(409, code) });
  const app = await openPreview(api);
  await apply(app.user);
  await expectAlert(text);
  expect(alertText()).not.toContain('It is not certain');
  expect(screen.getByRole('button', { name: 'Import 2 rows' })).toHaveAttribute('aria-disabled', 'true');

  await app.user.click(screen.getByRole('button', { name: 'Check the file again' }));
  await waitFor(() => expect(api.sent(PREVIEW)).toHaveLength(2));
  await waitFor(() => expect(screen.getByRole('button', { name: 'Import 2 rows' })).not.toHaveAttribute('aria-disabled'));
  expect(alertText()).toBe('');
});

test('a file that cannot be read is refused before anything is sent', async () => {
  const api = server();
  const app = await openApp('/admin/imports', api);
  await choose(app.user, 'Type of data', 'Locations');
  await chooseFile(app.user, new Uint8Array([0x63, 0xf6, 0x64, 0x65]));
  await expectAlert('The file is not in UTF-8.');
  await chooseFile(app.user, new Uint8Array(LARGEST_IMPORT + 1), 'large.csv');
  await waitFor(() => expect(alertText()).toContain('large.csv'));
  expect(screen.queryByRole('button', { name: 'Check the file' })).not.toBeInTheDocument();
  expect(api.sent(PREVIEW)).toEqual([]);
});

test('the row that the server cannot read is named', async () => {
  const app = await prepare(server({ [PREVIEW]: () => problem(400, 'import.format', { errors: { 'rows.2': ['invalid'] } }) }));
  await app.user.click(screen.getByRole('button', { name: 'Check the file' }));
  await expectAlert('Row 2 cannot be read.');
});

test('a file that was imported before adds nothing again', async () => {
  const app = await prepare(server({ [PREVIEW]: () => APPLIED }));
  await app.user.click(screen.getByRole('button', { name: 'Check the file' }));
  expect(await screen.findByText(/This file was already imported on/)).toBeInTheDocument();
});

test('without a site the page leads to the locations', async () => {
  await openApp('/admin/imports', server({ [`GET /orgs/${NORTH.id}/locations/tree`]: () => [] }));
  expect(await screen.findByRole('heading', { name: 'There is no active site' })).toBeInTheDocument();
});
