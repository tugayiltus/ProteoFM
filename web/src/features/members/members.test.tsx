// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { ADA, BORA, CEM, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import type { Permission } from '../../api/session';

const ROOT = `/orgs/${NORTH.id}/members`;
const LIST = `GET ${ROOT}`;
const ROLES = `PUT ${ROOT}/${BORA.id}/roles`;
const ALL: Permission[] = ['ViewMembers', 'ManageMembers', 'AssignRoles', 'ViewLocations'];

function person(facilityIds: string[] | null, permissions = ALL) {
  return account({ permissions: permissions.map((permission) => ({ permission, facilityIds })) });
}

const siteAdministrator = () => person([SITE.id], ['ViewMembers', 'AssignRoles', 'ViewLocations']);

function members(more: Record<string, Handler | Reply> = {}, who = person(null)) {
  return new FakeApi({
    'GET /me': who,
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [LIST]: () => ({ items: MEMBERS, total: MEMBERS.length }),
    ...more,
  });
}

const rowOf = async (name: string) => {
  const cell = await screen.findByRole('cell', { name: new RegExp(name) });
  const row = cell.closest('tr');
  if (!row) {
    throw new Error(`No row for ${name}`);
  }

  return within(row);
};

/** Every selector has a list of its own, also while it is closed. */
function listOf(selector: HTMLElement) {
  const list = document.getElementById(selector.getAttribute('aria-controls') ?? '');
  if (!list) {
    throw new Error('This selector has no list');
  }

  return within(list);
}

test('the list shows who has which role where', async () => {
  await openApp('/admin/members', members());
  const bora = await rowOf('Bora Kaya');
  expect(bora.getByText('bora@north.test')).toBeInTheDocument();
  expect(await bora.findByText('Planner: Main site')).toBeInTheDocument();
  expect(bora.getByText('Technician: West site')).toBeInTheDocument();
  expect((await rowOf('Ada Yılmaz')).getByText('Emergency administrator')).toBeInTheDocument();
  const cem = await rowOf('Cem Aksoy');
  expect(cem.getByText('Closed')).toBeInTheDocument();
  expect(cem.getByText('No role')).toBeInTheDocument();
});

test('filters and the page stand in the address and go to the server', async () => {
  const server = members({ [LIST]: () => ({ items: MEMBERS, total: 60 }) });
  const app = await openApp(`/admin/members?role=Planner&site=${SITE.id}&state=active&page=2`, server);
  await rowOf('Bora Kaya');
  expect(server.asked(LIST).at(-1)).toBe(`role=Planner&facilityId=${SITE.id}&active=true&page=2&pageSize=25`);

  await app.user.type(screen.getByRole('searchbox', { name: 'Search by name or email address' }), 'bora');
  await waitFor(() => expect(server.asked(LIST).at(-1)).toBe(`search=bora&role=Planner&facilityId=${SITE.id}&active=true&page=1&pageSize=25`));
  expect(app.address()).toBe(`/admin/members?role=Planner&site=${SITE.id}&state=active&search=bora`);
  expect(screen.getByRole('searchbox')).toHaveFocus();
});

test('the pages lead to the last member', async () => {
  const server = members({ [LIST]: () => ({ items: MEMBERS, total: 60 }) });
  const app = await openApp('/admin/members', server);
  await rowOf('Bora Kaya');
  await app.user.click(screen.getByRole('button', { name: /3/ }));
  await waitFor(() => expect(server.asked(LIST).at(-1)).toBe('page=3&pageSize=25'));
  expect(app.address()).toBe('/admin/members?page=3');
});

test('a filter without a hit says so', async () => {
  await openApp('/admin/members?search=nobody', members({ [LIST]: () => ({ items: [], total: 0 }) }));
  expect(await screen.findByText('No member matches these filters.')).toBeInTheDocument();
});

test('closing an access asks first and sends the version', async () => {
  const route = `POST ${ROOT}/${BORA.id}/deactivate`;
  const server = members({ [route]: () => ({ ...BORA, isActive: false }) });
  const app = await openApp('/admin/members', server);
  await app.user.click((await rowOf('Bora Kaya')).getByRole('button', { name: 'Close access' }));
  const question = await screen.findByRole('alertdialog');
  expect(question).toHaveTextContent('Bora Kaya is signed out at once');
  expect(server.sent(route)).toEqual([]);
  await app.user.click(within(question).getByRole('button', { name: 'Close access' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: BORA.version }]));
  await waitFor(() => expect(server.asked(LIST)).toHaveLength(2));
});

test('the last administrator stays, and the page says why', async () => {
  const server = members({ [`POST ${ROOT}/${ADA.id}/deactivate`]: () => problem(409, 'member.last_admin') });
  const app = await openApp('/admin/members', server);
  await app.user.click((await rowOf('Ada Yılmaz')).getByRole('button', { name: 'Close access' }));
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Close access' }));
  await expectAlert('The organization needs at least one administrator.');
});

test('a closed access can be opened again', async () => {
  const route = `POST ${ROOT}/${CEM.id}/activate`;
  const server = members({ [route]: () => ({ ...CEM, isActive: true }) });
  const app = await openApp('/admin/members', server);
  await app.user.click((await rowOf('Cem Aksoy')).getByRole('button', { name: 'Open access' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: CEM.version }]));
});

test('roles are chosen per site and saved together', async () => {
  const server = members({ [ROLES]: () => BORA });
  const app = await openApp('/admin/roles', server);
  await app.user.click((await rowOf('Bora Kaya')).getByRole('button', { name: 'Change roles' }));
  const dialog = await screen.findByRole('dialog', { name: 'Roles of Bora Kaya' });
  expect(within(dialog).getByRole('checkbox', { name: /Organization administrator/ })).not.toBeChecked();
  const planner = within(dialog).getByRole('combobox', { name: /^Planner/ });
  await app.user.click(planner);
  await app.user.click(await listOf(planner).findByRole('option', { name: 'West site', hidden: true }));
  await app.user.click(within(dialog).getByRole('button', { name: 'Save', hidden: true }));
  await waitFor(() => expect(server.sent(ROLES)).toEqual([{
    version: BORA.version,
    grants: [
      { role: 'Planner', facilityId: SITE.id },
      { role: 'Planner', facilityId: OTHER_SITE.id },
      { role: 'Technician', facilityId: OTHER_SITE.id },
    ],
  }]));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
});

test('a refused change keeps the choice and tells the reason', async () => {
  const server = members({ [`PUT ${ROOT}/${ADA.id}/roles`]: () => problem(409, 'member.last_admin') });
  const app = await openApp('/admin/roles', server);
  await app.user.click((await rowOf('Ada Yılmaz')).getByRole('button', { name: 'Change roles' }));
  const box = await screen.findByRole('checkbox', { name: /Organization administrator/ });
  await app.user.click(box);
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await expectAlert('The organization needs at least one administrator.');
  expect(box).not.toBeChecked();
});

test('a site administrator changes roles of the own site only and cannot close an access', async () => {
  const app = await openApp('/admin/members', members({}, siteAdministrator()));
  const row = await rowOf('Bora Kaya');
  expect(row.queryByRole('button', { name: 'Close access' })).toBeNull();
  await app.user.click(screen.getByRole('link', { name: 'Manage roles' }));
  await screen.findByRole('heading', { level: 1, name: 'Roles' });
  await app.user.click(await (await rowOf('Bora Kaya')).findByRole('button', { name: 'Change roles' }));
  const dialog = await screen.findByRole('dialog');
  expect(within(dialog).queryByRole('checkbox', { name: /Organization administrator/ })).toBeNull();
  const requester = within(dialog).getByRole('combobox', { name: /^Requester/ });
  await app.user.click(requester);
  expect(await listOf(requester).findByRole('option', { name: 'Main site', hidden: true })).toBeInTheDocument();
  expect(listOf(requester).queryByRole('option', { name: 'West site', hidden: true })).toBeNull();
});

test('the navigation shows both pages only to a person who may open them', async () => {
  const seeing = await openApp('/menu', members({}, siteAdministrator()));
  expect((await screen.findAllByRole('link', { name: 'Members' }))[0]).toHaveAttribute('href', '/admin/members');
  expect(screen.getAllByRole('link', { name: 'Roles' })[0]).toHaveAttribute('href', '/admin/roles');
  seeing.unmount();

  await openApp('/menu', new FakeApi({ 'GET /me': account() }));
  await screen.findAllByRole('link', { name: 'Profile' });
  expect(screen.queryByRole('link', { name: 'Members' })).toBeNull();
});
