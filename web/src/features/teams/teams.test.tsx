// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { ADA, BORA, CEM, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseAction, listOf, rowOf } from '../../../test/queries';
import { LIFTS, NIGHT, TEAMS } from '../../../test/teams';
import type { Permission } from '../../api/session';

const ROOT = `/orgs/${NORTH.id}/teams`;
const LIST = `GET ${ROOT}`;
const PEOPLE = `GET /orgs/${NORTH.id}/members`;
const ALL: Permission[] = ['ViewTeams', 'ManageTeams', 'ViewMembers', 'ViewLocations'];

function person(facilityIds: string[] | null, permissions = ALL) {
  return account({ permissions: permissions.map((permission) => ({ permission, facilityIds })) });
}

function teams(more: Record<string, Handler | Reply> = {}, who = person(null)) {
  return new FakeApi({
    'GET /me': who,
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [LIST]: () => ({ items: TEAMS, total: TEAMS.length }),
    [PEOPLE]: () => ({ items: MEMBERS, total: MEMBERS.length }),
    ...more,
  });
}

test('the list shows site, leader and members', async () => {
  await openApp('/admin/teams', teams());
  const night = await rowOf('Night shift');
  expect(await night.findByText('Main site')).toBeInTheDocument();
  expect(night.getByText('Bora Kaya')).toBeInTheDocument();
  expect(night.getByText('Bora Kaya, Cem Aksoy')).toBeInTheDocument();
  const lifts = await rowOf('Lifts');
  expect(lifts.getByText('Inactive')).toBeInTheDocument();
  expect(lifts.getByText('No leader')).toBeInTheDocument();
});

test('the filters stand in the address and go to the server', async () => {
  const server = teams();
  await openApp(`/admin/teams?site=${SITE.id}&state=inactive&search=night`, server);
  await rowOf('Night shift');
  expect(server.asked(LIST)).toEqual([`search=night&facilityId=${SITE.id}&active=false&page=1&pageSize=25`]);
});

test('a new team belongs to a site that the person manages', async () => {
  const server = teams({ [`POST ${ROOT}`]: () => NIGHT }, person([OTHER_SITE.id]));
  const app = await openApp('/admin/teams', server);
  await app.user.click(await screen.findByRole('button', { name: 'Add a team' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a team' }));
  // There is only one such site, so it is chosen already.
  const site = dialog.getByRole('button', { name: /^Site.*West site$/ });
  await app.user.click(site);
  expect(listOf(site).getByRole('option', { name: 'West site', hidden: true })).toBeInTheDocument();
  expect(listOf(site).queryByRole('option', { name: 'Main site', hidden: true })).toBeNull();
  await app.user.type(dialog.getByRole('textbox', { name: /Name/, hidden: true }), 'Water');
  await app.user.click(dialog.getByRole('button', { name: 'Save', hidden: true }));
  await waitFor(() => expect(server.sent(`POST ${ROOT}`)).toEqual([{ facilityId: OTHER_SITE.id, name: 'Water' }]));
});

test('a team can be renamed', async () => {
  const route = `PUT ${ROOT}/${NIGHT.id}`;
  const server = teams({ [route]: () => NIGHT });
  const app = await openApp('/admin/teams', server);
  await chooseAction(app.user, 'Night shift', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit Night shift' }));
  expect(dialog.queryByRole('button', { name: /^Site/ })).toBeNull();
  await app.user.type(dialog.getByRole('textbox', { name: /Name/ }), ' 2{Enter}');
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: NIGHT.version, name: 'Night shift 2' }]));
});

test('only people who work in the site are offered as members', async () => {
  const route = `PUT ${ROOT}/${NIGHT.id}/members`;
  const server = teams({ [route]: () => NIGHT });
  const app = await openApp('/admin/teams', server);
  await chooseAction(app.user, 'Night shift', 'Members');
  const dialog = within(await screen.findByRole('dialog', { name: 'Members of Night shift' }));
  await app.user.click(await dialog.findByRole('button', { name: 'Add Ada Yılmaz' }));
  expect(server.asked(PEOPLE)).toEqual([`worksIn=${SITE.id}&active=true&page=1&pageSize=10`]);
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: NIGHT.version, memberIds: [BORA.id, CEM.id, ADA.id] }]));
});

test('the leader is one of the active members and can be taken away', async () => {
  const route = `PUT ${ROOT}/${NIGHT.id}/leader`;
  const server = teams({ [route]: () => NIGHT });
  const app = await openApp('/admin/teams', server);
  await chooseAction(app.user, 'Night shift', 'Choose the leader');
  const dialog = within(await screen.findByRole('dialog', { name: 'Leader of Night shift' }));
  await app.user.click(dialog.getByRole('combobox', { name: /^Leader/ }));
  expect(listOf(dialog.getByRole('combobox', { name: /^Leader/, hidden: true })).queryByRole('option', { name: 'Cem Aksoy', hidden: true })).toBeNull();
  await app.user.click(await screen.findByRole('option', { name: 'No leader', hidden: true }));
  await app.user.click(dialog.getByRole('button', { name: 'Save', hidden: true }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: NIGHT.version, leaderId: null }]));
});

test('a team changed by another person is not overwritten', async () => {
  const route = `PUT ${ROOT}/${NIGHT.id}`;
  const server = teams({ [route]: () => problem(409, 'version.conflict') });
  const app = await openApp('/admin/teams', server);
  await chooseAction(app.user, 'Night shift', 'Edit');
  await app.user.type(within(await screen.findByRole('dialog')).getByRole('textbox', { name: /Name/ }), ' 2{Enter}');
  await app.user.click(await screen.findByRole('button', { name: 'Load the current version' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  await waitFor(() => expect(server.asked(LIST)).toHaveLength(2));
});

test('a team is deactivated after a question and activated without one', async () => {
  const off = `POST ${ROOT}/${NIGHT.id}/deactivate`;
  const on = `POST ${ROOT}/${LIFTS.id}/activate`;
  const server = teams({ [off]: () => NIGHT, [on]: () => problem(409, 'team.site_inactive') });
  const app = await openApp('/admin/teams', server);
  await chooseAction(app.user, 'Night shift', 'Deactivate');
  const question = await screen.findByRole('alertdialog');
  expect(question).toHaveTextContent('The team gets no new work.');
  await app.user.click(within(question).getByRole('button', { name: 'Deactivate' }));
  await waitFor(() => expect(server.sent(off)).toEqual([{ version: NIGHT.version }]));
  await chooseAction(app.user, 'Lifts', 'Activate');
  await expectAlert('The site is inactive. Activate it first.');
});

test('a planner reads the teams, a site administrator changes those of the own site', async () => {
  const planner = await openApp('/admin/teams', teams({}, person([SITE.id], ['ViewTeams', 'ViewLocations'])));
  await rowOf('Night shift');
  expect(screen.queryByRole('button', { name: /Actions for|Add a team/ })).toBeNull();
  expect(screen.getAllByRole('link', { name: 'Teams' })[0]).toHaveAttribute('href', '/admin/teams');
  planner.unmount();
  await openApp('/admin/teams', teams({}, person([SITE.id])));
  expect((await rowOf('Night shift')).getByRole('button', { name: 'Actions for Night shift' })).toBeInTheDocument();
  expect((await rowOf('Lifts')).queryByRole('button')).toBeNull();
});
