// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { ADA, BORA, CEM, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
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
  await app.user.click((await rowOf('Bora Kaya')).getByRole('button', { name: 'Close access: Bora Kaya' }));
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
  await app.user.click((await rowOf('Ada Yılmaz')).getByRole('button', { name: 'Close access: Ada Yılmaz' }));
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Close access' }));
  await expectAlert('The organization needs at least one administrator.');
});

test('handing over administration asks first and sends the version and a key', async () => {
  const route = `POST ${ROOT}/${BORA.id}/hand-over`;
  const server = members({ [route]: () => undefined });
  const app = await openApp('/admin/members', server);
  await app.user.click((await rowOf('Bora Kaya')).getByRole('button', { name: 'Hand over administration: Bora Kaya' }));
  const question = await screen.findByRole('alertdialog');
  expect(question).toHaveTextContent('Bora Kaya becomes an administrator of the whole organization');
  expect(server.sent(route)).toEqual([]);
  await app.user.click(within(question).getByRole('button', { name: 'Hand over administration' }));
  expect(await screen.findByText('Bora Kaya is an administrator now.')).toBeInTheDocument();
  expect(server.sent(route)).toEqual([{ version: BORA.version }]);
  expect(server.calls.find((call) => call.route === route)?.headers.get('Idempotency-Key')).not.toBeNull();
});

test('nobody hands over to a closed access or without the right for the whole organization', async () => {
  const app = await openApp('/admin/members', members());
  expect((await rowOf('Cem Aksoy')).queryByRole('button', { name: 'Hand over administration: Cem Aksoy' })).toBeNull();
  app.unmount();
  await openApp('/admin/members', members({}, siteAdministrator()));
  expect((await rowOf('Bora Kaya')).queryByRole('button', { name: 'Hand over administration: Bora Kaya' })).toBeNull();
});

test('a closed access can be opened again', async () => {
  const route = `POST ${ROOT}/${CEM.id}/activate`;
  const server = members({ [route]: () => ({ ...CEM, isActive: true }) });
  const app = await openApp('/admin/members', server);
  await app.user.click((await rowOf('Cem Aksoy')).getByRole('button', { name: 'Open access: Cem Aksoy' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: CEM.version }]));
  expect(await screen.findByText('Cem Aksoy can open this organization again.')).toBeInTheDocument();
});

test('nobody closes the own access here, but is led to the way out', async () => {
  const who = person(null);
  await openApp('/admin/members', members({ [LIST]: () => ({ items: [{ ...BORA, userId: who.user.id }], total: 1 }) }, who));
  const row = await rowOf('Bora Kaya');
  expect(row.queryByRole('button', { name: /Close access/ })).toBeNull();
  expect(row.getByRole('link', { name: 'Leave North Campus' })).toHaveAttribute('href', '/profile/data');
});

test('places that cannot be read are reported, and the members stay', async () => {
  await openApp('/admin/members', members({ [`GET /orgs/${NORTH.id}/locations/tree`]: problem(403, 'auth.forbidden') }));
  await rowOf('Bora Kaya');
  await expectAlert('You are not allowed to do this.');
});

test('only somebody who sees incidents is offered the role that opens them', async () => {
  const closed = await openApp('/admin/roles', members());
  await closed.user.click((await rowOf('Bora Kaya')).getByRole('button', { name: 'Change roles: Bora Kaya' }));
  const without = within(await screen.findByRole('dialog'));
  expect(without.getByRole('combobox', { name: /^Planner/ })).toBeInTheDocument();
  expect(without.queryByRole('combobox', { name: /^Security guard/ })).not.toBeInTheDocument();
  closed.unmount();

  const guard = account({ permissions: [
    ...ALL.map((permission) => ({ permission, facilityIds: null })), { permission: 'HandleIncidents', facilityIds: [SITE.id] },
  ] });
  const open = await openApp('/admin/roles', members({}, guard));
  await open.user.click((await rowOf('Bora Kaya')).getByRole('button', { name: 'Change roles: Bora Kaya' }));
  const field = within(await screen.findByRole('dialog')).getByRole('combobox', { name: /^Security guard/ });
  await open.user.click(field);
  // The other site is not offered, because the person sees no incident there.
  expect((await listOf(field).findAllByRole('option', { hidden: true })).map(({ textContent }) => textContent)).toEqual([SITE.name]);
});

test('roles are chosen per site and saved together', async () => {
  const server = members({ [ROLES]: () => BORA });
  const app = await openApp('/admin/roles', server);
  await app.user.click((await rowOf('Bora Kaya')).getByRole('button', { name: 'Change roles: Bora Kaya' }));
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

test.each([
  [/^Store keeper/, 'StoreKeeper'], [/^Purchaser/, 'Purchaser'],
])('somebody gets the role %s in one site', async (label, role) => {
  const server = members({ [ROLES]: () => BORA });
  const app = await openApp('/admin/roles', server);
  await app.user.click((await rowOf('Bora Kaya')).getByRole('button', { name: 'Change roles: Bora Kaya' }));
  const dialog = await screen.findByRole('dialog', { name: 'Roles of Bora Kaya' });
  const field = within(dialog).getByRole('combobox', { name: label });
  await app.user.click(field);
  await app.user.click(await listOf(field).findByRole('option', { name: 'Main site', hidden: true }));
  await app.user.click(within(dialog).getByRole('button', { name: 'Save', hidden: true }));
  await waitFor(() => expect(server.sent(ROLES)).toMatchObject([{
    grants: [
      { role: 'Planner', facilityId: SITE.id },
      { role: 'Technician', facilityId: OTHER_SITE.id },
      { role, facilityId: SITE.id },
    ],
  }]));
});

test('a refused change keeps the choice and tells the reason', async () => {
  const server = members({ [`PUT ${ROOT}/${ADA.id}/roles`]: () => problem(409, 'member.last_admin') });
  const app = await openApp('/admin/roles', server);
  await app.user.click((await rowOf('Ada Yılmaz')).getByRole('button', { name: 'Change roles: Ada Yılmaz' }));
  const box = await screen.findByRole('checkbox', { name: /Organization administrator/ });
  await app.user.click(box);
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await expectAlert('The organization needs at least one administrator.');
  expect(box).not.toBeChecked();
});

test('a site administrator changes roles of the own site only and cannot close an access', async () => {
  const app = await openApp('/admin/members', members({}, siteAdministrator()));
  const row = await rowOf('Bora Kaya');
  expect(row.queryByRole('button', { name: 'Close access: Bora Kaya' })).toBeNull();
  await app.user.click(screen.getByRole('link', { name: 'Manage roles' }));
  await screen.findByRole('heading', { level: 1, name: 'Roles' });
  await app.user.click(await (await rowOf('Bora Kaya')).findByRole('button', { name: 'Change roles: Bora Kaya' }));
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
