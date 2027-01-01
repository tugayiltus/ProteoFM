// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { ALL_CONNECTIONS, CONNECTIONS, MATCHED, MATCHES, onIntegrations, PERSONNEL_LINK } from '../../../test/integrations';
import { BORA, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import type { Account } from '../../api/session';

const PAGE = '/integrations/people';
const LIST = `GET ${MATCHES}`;
const ADD = `POST ${MATCHES}`;
const REMOVE = `DELETE ${MATCHES}/${MATCHED.id}`;
const REMOVE_LABEL = `Remove the match of ${MATCHED.outsideId}`;
const RIGHTS: Account['permissions'] = [{ permission: 'ManageIntegrations', facilityIds: null }, { permission: 'ViewMembers', facilityIds: null }];
const CLOSED = { ...PERSONNEL_LINK, id: '0199b3a0-0000-7000-8000-00000000f106', sourceSystem: 'closed-hr', status: 'Revoked' };

const server = (more: Record<string, Handler | Reply> = {}, permissions = RIGHTS) => onIntegrations(new FakeApi({})).on({
  'GET /me': account({ permissions }),
  [`GET ${CONNECTIONS}`]: () => ({ items: [...ALL_CONNECTIONS, PERSONNEL_LINK, CLOSED], total: ALL_CONNECTIONS.length + 2 }),
  [`GET /orgs/${NORTH.id}/members`]: () => ({ items: MEMBERS, total: MEMBERS.length }),
  ...more,
});

const openPage = async (api: FakeApi, path = PAGE) => {
  const app = await openApp(path, api);
  await screen.findByRole('heading', { level: 1, name: 'People' });
  return app;
};

const openDialog = async (api: FakeApi) => {
  const app = await openPage(api);
  await app.user.click(await screen.findByRole('button', { name: 'Match a person' }));
  return { ...app, dialog: within(await screen.findByRole('dialog', { name: 'Match a person' })) };
};

/** Fills the form of a new match. The outside number has a space too many. */
const fill = async ({ user, dialog }: Pick<Awaited<ReturnType<typeof openDialog>>, 'user' | 'dialog'>) => {
  const system = await dialog.findByRole('combobox', { name: /^System/ });
  await user.click(system);
  // The filter of the page behind the dialog offers the same systems.
  await user.click(await listOf(system).findByRole('option', { name: PERSONNEL_LINK.sourceSystem, hidden: true }));
  await user.type(dialog.getByRole('textbox', { name: /^Number there/ }), ' P-2001 ');
  await user.click(await dialog.findByRole('button', { name: `Choose ${BORA.displayName}` }));
};

test('each number stands beside its member and its system', async () => {
  await openPage(server());
  const row = await rowOf(MATCHED.outsideId);
  expect(row.getByText(MATCHED.name)).toBeInTheDocument();
  expect(row.getByText(MATCHED.sourceSystem)).toBeInTheDocument();
  expect(within(screen.getByRole('navigation', { name: 'Sections' })).getByRole('link', { name: 'People' })).toHaveAttribute('href', PAGE);
});

test('the filter by system stands in the address and goes to the server', async () => {
  const api = server();
  const { user, address } = await openPage(api);
  await user.click(await screen.findByRole('combobox', { name: 'System' }));
  await user.click(await screen.findByRole('option', { name: 'north-hr', hidden: true }));
  await waitFor(() => expect(api.asked(LIST).at(-1)).toBe('sourceSystem=north-hr&page=1&pageSize=25'));
  expect(address()).toBe(`${PAGE}?system=north-hr`);
});

test('without a match the page says so', async () => {
  await openPage(server({ [LIST]: () => ({ items: [], total: 0 }) }));
  expect(await screen.findByRole('heading', { name: 'No person is matched yet.' })).toBeInTheDocument();
});

test('a new match names the system, the number there and a member, and the list is read again', async () => {
  const added = { ...MATCHED, id: '0199b3a0-0000-7000-8000-00000000f502', outsideId: 'P-2001' };
  let items = [MATCHED];
  const api = server({ [LIST]: () => ({ items, total: items.length }), [ADD]: () => { items = [MATCHED, added]; return added; } });
  const { user, dialog } = await openDialog(api);
  await fill({ user, dialog });
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await rowOf('P-2001');
  expect(api.sent(ADD)).toEqual([{ sourceSystem: 'north-hr', outsideId: 'P-2001', membershipId: BORA.id }]);
  expect(screen.queryByRole('dialog', { name: 'Match a person' })).toBeNull();
  expect(screen.getByRole('link', { name: 'Show what waits' })).toHaveAttribute('href', '/integrations/events?state=Failed');
  await waitFor(() => expect(screen.getByRole('button', { name: 'Match a person' })).toHaveFocus());
});

test('only an open connection that may send people can be chosen', async () => {
  const { user, dialog } = await openDialog(server());
  const system = await dialog.findByRole('combobox', { name: /^System/ });
  await user.click(system);
  expect(await listOf(system).findByRole('option', { name: 'north-hr', hidden: true })).toBeInTheDocument();
  expect(listOf(system).queryByRole('option', { name: 'closed-hr', hidden: true })).toBeNull();
});

test('nothing is sent while a value is missing', async () => {
  const api = server();
  const { user, dialog } = await openDialog(api);
  await dialog.findByRole('combobox', { name: /^System/ });
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Number there/ })).toBeInvalid());
  expect(api.sent(ADD)).toEqual([]);
});

test('a number that is taken stays in the form with the reason', async () => {
  const { user, dialog } = await openDialog(server({ [ADD]: () => problem(409, 'integration.person_matched') }));
  await fill({ user, dialog });
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('This number or this person is already matched in this system. Remove the other match first.');
  expect(dialog.getByRole('textbox', { name: /^Number there/ })).toHaveValue(' P-2001 ');
});

test('without a connection that sends people the dialog says what to do first', async () => {
  const { dialog } = await openDialog(server({ [`GET ${CONNECTIONS}`]: () => ({ items: ALL_CONNECTIONS, total: ALL_CONNECTIONS.length }) }));
  expect(await dialog.findByText(/^No open connection may send availability and certificates\./)).toBeVisible();
  expect(dialog.queryByRole('button', { name: 'Save' })).toBeNull();
});

test('without the right to see members the dialog says why nobody can be chosen', async () => {
  const api = server({}, [{ permission: 'ManageIntegrations', facilityIds: null }]);
  const { dialog } = await openDialog(api);
  expect(await dialog.findByText(/^You may not see the members/)).toBeVisible();
  expect(dialog.queryByRole('button', { name: 'Save' })).toBeNull();
  expect(api.asked(`GET /orgs/${NORTH.id}/members`)).toEqual([]);
});

test('a removal asks first and says what goes with the match', async () => {
  let items = [MATCHED];
  const api = server({ [LIST]: () => ({ items, total: items.length }), [REMOVE]: () => { items = []; return undefined; } });
  const { user } = await openPage(api);
  await user.click(await screen.findByRole('button', { name: REMOVE_LABEL }));
  const question = within(await screen.findByRole('alertdialog', { name: REMOVE_LABEL }));
  expect(question.getByText(/absences and certificates that came for this number are removed too\. The system can send them again after a new match\./)).toBeVisible();
  expect(api.sent(REMOVE)).toHaveLength(0);
  await user.click(question.getByRole('button', { name: REMOVE_LABEL }));
  expect(await screen.findByRole('heading', { name: 'No person is matched yet.' })).toBeInTheDocument();
  expect(api.sent(REMOVE)).toHaveLength(1);
  await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'People' })).toHaveFocus());
});

test('whoever may not manage integrations finds the page closed, without a button or a question to the server', async () => {
  const api = server({}, []);
  await openApp(PAGE, api);
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByRole('button', { name: 'Match a person' })).toBeNull();
  expect(api.sent(LIST)).toEqual([]);
});

test('the page shows the refusal of the server', async () => {
  await openPage(server({ [LIST]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});
