// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { ADA, BORA, CEM, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseAction, rowOf } from '../../../test/queries';
import { ARCHIVE, DEPARTMENTS, ELECTRIC, OPERATIONS } from '../../../test/teams';
import type { Permission } from '../../api/session';

const ROOT = `/orgs/${NORTH.id}/departments`;
const LIST = `GET ${ROOT}`;
const PEOPLE = `GET /orgs/${NORTH.id}/members`;

const WATER = { ...ELECTRIC, id: 'w', parentId: ELECTRIC.id, path: ['Operations', 'Electric'], code: 'WA', name: 'Water' };
const PUMPS = { ...WATER, id: 'p', parentId: WATER.id, path: ['Operations', 'Electric', 'Water'], code: 'PU', name: 'Pumps' };

function person(facilityIds: string[] | null, permissions: Permission[] = ['ViewTeams', 'ManageTeams', 'ViewMembers']) {
  return account({ permissions: permissions.map((permission) => ({ permission, facilityIds })) });
}

function departments(more: Record<string, Handler | Reply> = {}, who = person(null)) {
  return new FakeApi({
    'GET /me': who,
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [LIST]: () => ({ items: DEPARTMENTS, total: DEPARTMENTS.length }),
    [PEOPLE]: () => ({ items: MEMBERS, total: MEMBERS.length }),
    ...more,
  });
}

test('the list shows the tree with managers and members', async () => {
  await openApp('/admin/departments', departments());
  const operations = await rowOf('Operations');
  expect(operations.getByText('Ada Yılmaz')).toBeInTheDocument();
  expect(operations.getByText('Ada Yılmaz, Bora Kaya')).toBeInTheDocument();
  const electric = await rowOf('Electric');
  expect(electric.getByText('Operations')).toBeInTheDocument();
  expect(electric.getByText('No members')).toBeInTheDocument();
  expect((await rowOf('Archive')).getByText('Inactive')).toBeInTheDocument();
});

test('the filter and the page stand in the address and go to the server', async () => {
  const server = departments({ [LIST]: () => ({ items: DEPARTMENTS, total: 60 }) });
  const app = await openApp('/admin/departments?state=active&page=2', server);
  await rowOf('Electric');
  expect(server.asked(LIST)).toEqual(['active=true&page=2&pageSize=25']);
  await app.user.type(screen.getByRole('searchbox', { name: 'Search by name or code' }), 'el');
  await waitFor(() => expect(server.asked(LIST).at(-1)).toBe('search=el&active=true&page=1&pageSize=25'));
  expect(app.address()).toBe('/admin/departments?state=active&search=el');
});

test('a new department gets a parent and a manager', async () => {
  const server = departments({ [`POST ${ROOT}`]: () => ELECTRIC });
  const app = await openApp('/admin/departments', server);
  await app.user.click(await screen.findByRole('button', { name: 'Add a department' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a department' }));
  await app.user.type(dialog.getByRole('textbox', { name: /Name/ }), 'Water');
  await app.user.type(dialog.getByRole('textbox', { name: /Code/ }), ' WA ');
  await app.user.type(dialog.getByRole('combobox', { name: /Belongs to/ }), 'elec');
  await app.user.click(await screen.findByRole('option', { name: 'Operations › Electric', hidden: true }));
  await app.user.click(await dialog.findByRole('button', { name: 'Choose Bora Kaya' }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(`POST ${ROOT}`)).toEqual([{ name: 'Water', code: 'WA', parentId: ELECTRIC.id, managerId: BORA.id }]));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  await waitFor(() => expect(server.asked(LIST).filter((query) => query.includes('pageSize=25'))).toHaveLength(2));
});

test('an existing department keeps what is not changed', async () => {
  const route = `PUT ${ROOT}/${OPERATIONS.id}`;
  const server = departments({ [route]: () => OPERATIONS });
  const app = await openApp('/admin/departments', server);
  await chooseAction(app.user, 'Operations', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit Operations' }));
  await app.user.type(dialog.getByRole('textbox', { name: /Name/ }), ' 2');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{
    version: OPERATIONS.version, name: 'Operations 2', code: 'OPS', parentId: null, managerId: ADA.id,
  }]));
});

test('a department is not offered a parent that stands below it', async () => {
  const app = await openApp('/admin/departments', departments({
    [LIST]: () => ({ items: [...DEPARTMENTS, WATER, PUMPS], total: DEPARTMENTS.length + 2 }),
  }));
  await chooseAction(app.user, 'Electric', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit Electric' }));
  await app.user.click(await dialog.findByRole('button', { name: /^Belongs to.*Operations/ }));
  await app.user.type(await dialog.findByRole('combobox', { name: /Belongs to/ }), 'e');
  expect(await screen.findByRole('option', { name: 'Operations › Archive', hidden: true })).toBeInTheDocument();
  expect(screen.queryByRole('option', { name: /Electric|Water|Pumps/, hidden: true })).toBeNull();
});

test('a refused department keeps the text and tells the reason', async () => {
  const route = `PUT ${ROOT}/${ELECTRIC.id}`;
  const server = departments({ [route]: () => problem(409, 'department.code_taken') });
  const app = await openApp('/admin/departments', server);
  await chooseAction(app.user, 'Electric', 'Edit');
  const dialog = within(await screen.findByRole('dialog'));
  const code = dialog.getByRole('textbox', { name: /Code/ });
  await app.user.clear(code);
  await app.user.type(code, 'OPS');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('This code is already in use.');
  expect(code).toHaveValue('OPS');
});

test('a manager who lost the access meanwhile is refused next to the search', async () => {
  const route = `PUT ${ROOT}/${ELECTRIC.id}`;
  const server = departments({ [route]: () => problem(400, 'validation', { errors: { managerId: ['not_supported'] } }) });
  const app = await openApp('/admin/departments', server);
  await chooseAction(app.user, 'Electric', 'Edit');
  const dialog = within(await screen.findByRole('dialog'));
  await app.user.click(await dialog.findByRole('button', { name: 'Choose Bora Kaya' }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(dialog.getByRole('searchbox', { name: 'Search for a person' })).toHaveAccessibleDescription(/Choose a value from the list/));
});

test('members are searched on the server and saved together', async () => {
  const route = `PUT ${ROOT}/${OPERATIONS.id}/members`;
  const server = departments({ [route]: () => OPERATIONS, [PEOPLE]: () => ({ items: MEMBERS, total: 11 }) });
  const app = await openApp('/admin/departments', server);
  await chooseAction(app.user, 'Operations', 'Members');
  const dialog = within(await screen.findByRole('dialog', { name: 'Members of Operations' }));
  await app.user.type(dialog.getByRole('searchbox', { name: 'Search for a person' }), 'cem');
  await waitFor(() => expect(server.asked(PEOPLE).at(-1)).toBe('search=cem&active=true&page=1&pageSize=10'));
  await app.user.click(await dialog.findByRole('button', { name: 'Add Cem Aksoy' }));
  await app.user.click(within(dialog.getByRole('list', { name: 'Members' })).getByRole('button', { name: 'Remove Ada Yılmaz' }));
  await app.user.click(dialog.getByRole('button', { name: /next/i }));
  await waitFor(() => expect(server.asked(PEOPLE).at(-1)).toBe('search=cem&active=true&page=2&pageSize=10'));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: OPERATIONS.version, memberIds: [BORA.id, CEM.id] }]));
});

test('deactivating tells what else it changes and asks first', async () => {
  const route = `POST ${ROOT}/${OPERATIONS.id}/deactivate`;
  const server = departments({ [route]: () => ({ ...OPERATIONS, isActive: false }) });
  const app = await openApp('/admin/departments', server);
  await chooseAction(app.user, 'Operations', 'Deactivate');
  const question = await screen.findByRole('alertdialog');
  expect(question).toHaveTextContent('1 active department below it is deactivated as well.');
  expect(server.sent(route)).toEqual([]);
  await app.user.click(within(question).getByRole('button', { name: 'Deactivate' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: OPERATIONS.version }]));
});

test('an inactive department can only be activated', async () => {
  const route = `POST ${ROOT}/${ARCHIVE.id}/activate`;
  const server = departments({ [route]: () => problem(409, 'department.inactive') });
  const app = await openApp('/admin/departments', server);
  await chooseAction(app.user, 'Archive', 'Activate');
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: ARCHIVE.version }]));
  await expectAlert('This department or the one above is inactive. Activate it first.');
});

test('a person with rights in one site only reads the departments', async () => {
  const items = DEPARTMENTS.map((item) => ({ ...item, members: null }));
  await openApp('/admin/departments', departments({ [LIST]: () => ({ items, total: 3 }) }, person([SITE.id])));
  await rowOf('Electric');
  expect(screen.queryByRole('button', { name: /Actions for|Add a department/ })).toBeNull();
  expect(screen.queryByRole('columnheader', { name: 'Members' })).toBeNull();
});
