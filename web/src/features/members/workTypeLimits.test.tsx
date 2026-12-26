// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { LIMITED_MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { rowOf } from '../../../test/queries';
import { CLEANING, INSPECTION, NO_LONGER_USED, WORK_TYPES } from '../../../test/workCatalog';

const ROOT = `/orgs/${NORTH.id}/work-type-grants`;
const LIST = `GET ${ROOT}`;
const [OPEN, LIMITED] = LIMITED_MEMBERS;
const SAVE = `PUT ${ROOT}/${LIMITED.id}`;

const limits = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ManageMembers', facilityIds: null }] }),
  [`GET /orgs/${NORTH.id}/work-types`]: () => ({ items: [...WORK_TYPES, NO_LONGER_USED], total: WORK_TYPES.length + 1 }),
  [LIST]: () => ({ items: LIMITED_MEMBERS, total: LIMITED_MEMBERS.length }),
  ...more,
});

const change = async (name: string) => screen.findByRole('button', { name: `Change limit for ${name}` });

test('the list names the kinds of work of each member, and the filters go to the server', async () => {
  const server = limits();
  const app = await openApp(`/admin/permissions?type=${INSPECTION.id}&limit=limited&search=bora`, server);
  expect((await rowOf(LIMITED.displayName)).getByText('Inspection, Old kind')).toBeInTheDocument();
  expect((await rowOf(OPEN.displayName)).getByText('All types')).toBeInTheDocument();
  expect(server.asked(LIST).at(-1)).toBe(`search=bora&workTypeId=${INSPECTION.id}&limited=true&page=1&pageSize=25`);
  expect(app.address()).toContain('limit=limited');
});

test('a limit is saved with the version that was seen, and an old kind can stay in it', async () => {
  const server = limits({ [SAVE]: () => LIMITED });
  const { user } = await openApp('/admin/permissions', server);
  await user.click(await change(LIMITED.displayName));
  const dialog = within(await screen.findByRole('dialog'));
  expect(dialog.getByRole('checkbox', { name: 'Old kind' })).toBeChecked();
  await user.click(dialog.getByRole('checkbox', { name: 'Cleaning' }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));

  await waitFor(() => expect(server.sent(SAVE)).toEqual([
    { version: LIMITED.version, workTypeIds: [INSPECTION.id, NO_LONGER_USED.id, CLEANING.id] },
  ]));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
});

test('a kind out of use is not offered to somebody who does not have it', async () => {
  const { user } = await openApp('/admin/permissions', limits());
  await user.click(await change(OPEN.displayName));
  const dialog = within(await screen.findByRole('dialog'));
  await user.click(dialog.getByRole('checkbox', { name: /^No limit/ }));
  expect(dialog.getByRole('checkbox', { name: 'Cleaning' })).toBeInTheDocument();
  expect(dialog.queryByRole('checkbox', { name: 'Old kind' })).toBeNull();
});

test('the own limit is shown, but only another administrator changes it', async () => {
  await openApp('/admin/permissions', limits({ [LIST]: () => ({ items: [OPEN, { ...LIMITED, isOwn: true }], total: 2 }) }));
  const own = await rowOf(LIMITED.displayName);
  expect(own.getByText('Inspection, Old kind')).toBeInTheDocument();
  expect(own.getByText('Another administrator changes your own limit.')).toBeInTheDocument();
  expect(own.queryByRole('button')).toBeNull();
  expect(await change(OPEN.displayName)).toBeInTheDocument();
});

test('a limit without any kind is not sent, and removing the limit is sent as such', async () => {
  const server = limits({ [SAVE]: () => ({ ...LIMITED, workTypes: [] }) });
  const { user } = await openApp('/admin/permissions', server);
  await user.click(await change(LIMITED.displayName));
  const dialog = within(await screen.findByRole('dialog'));
  await user.click(dialog.getByRole('checkbox', { name: 'Inspection' }));
  await user.click(dialog.getByRole('checkbox', { name: 'Old kind' }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText('Choose at least one type.')).toBeInTheDocument();
  expect(server.sent(SAVE)).toEqual([]);

  await user.click(dialog.getByRole('checkbox', { name: /^No limit/ }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(SAVE)).toEqual([{ version: LIMITED.version, workTypeIds: null }]));
});

test('a member who was changed meanwhile keeps the other change', async () => {
  const { user } = await openApp('/admin/permissions', limits({ [SAVE]: problem(409, 'version.conflict') }));
  await user.click(await change(LIMITED.displayName));
  const dialog = within(await screen.findByRole('dialog'));
  await user.click(dialog.getByRole('checkbox', { name: 'Cleaning' }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByRole('button', { name: 'Load the current version' })).toBeInTheDocument();
});

test('only somebody who manages all members sees the page in the navigation', async () => {
  const { unmount } = await openApp('/menu', limits());
  expect((await screen.findAllByRole('link', { name: 'Work type limits' })).length).toBeGreaterThan(0);
  unmount();
  await openApp('/menu', limits({ 'GET /me': account({ permissions: [{ permission: 'ManageMembers', facilityIds: [OPEN.id] }] }) }));
  await screen.findByRole('heading', { level: 1, name: 'Menu' });
  expect(screen.queryByRole('link', { name: 'Work type limits' })).toBeNull();
});
