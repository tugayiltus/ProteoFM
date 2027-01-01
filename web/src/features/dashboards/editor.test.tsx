// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { DASHBOARDS, MORNING_VIEW, NIGHT_VIEW, NUMBER_CARD, onDashboards, RING_CARD } from '../../../test/dashboards';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, drag, listOf, typeOverAndLeave } from '../../../test/queries';
import { COMPLETED_WORK, LATE_WORK, ON_TIME, onReportCatalogue } from '../../../test/reportCatalogue';
import type { DashboardContent } from './draft';

const PAIR = { ...MORNING_VIEW, cards: MORNING_VIEW.cards.filter(({ card }) => card === NUMBER_CARD || card === RING_CARD) };
const [FIRST, SECOND] = ['Repairs in time', 'Work of the sites'];
const EDIT = `/dashboards/${PAIR.id}/edit`;
const ITEM = `${DASHBOARDS}/${PAIR.id}`;

const editor = (more: Record<string, Handler | Reply> = {}) => onDashboards(onReportCatalogue(new FakeApi({
  'GET /me': account({ permissions: (['ViewReports', 'ViewLocations', 'ViewWorkOrders'] as const).map((permission) => ({ permission, facilityIds: null })) }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})), [PAIR, NIGHT_VIEW]).on(more);
const cardNames = () => screen.getAllByRole('group').map((card) => card.getAttribute('aria-label')).filter((name) => [FIRST, SECOND, LATE_WORK.name].includes(name ?? ''));
const card = async (name: string) => within(await screen.findByRole('group', { name }));
const menuOf = async (name: string) => (await card(name)).getByRole('button', { name: `Actions for ${name}` });
const actionOf = async (name: string, action: string) => listOf(await menuOf(name)).findByRole('menuitem', { name: action, hidden: true });
async function choose(user: UserEvent, name: string, action: string) {
  await user.click(await menuOf(name));
  await user.click(await actionOf(name, action));
}
const save = (user: UserEvent) => user.click(screen.getByRole('button', { name: 'Save dashboard' }));
const sent = (server: FakeApi, route: string) => server.sent(route).at(-1) as DashboardContent & { version?: number };

test('a new dashboard is put together, shared and saved', async () => {
  const create = `POST ${DASHBOARDS}`;
  const server = editor({ [create]: () => PAIR });
  const { address, user } = await openApp('/dashboards/new', server);
  await user.type(await screen.findByRole('textbox', { name: /^Name/ }), 'Morning view');
  await chooseEntry(user, screen.getByRole('button', { name: /^Share with everyone who has this right/ }), 'See work');
  await user.click(screen.getByRole('button', { name: 'Add a card' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a card' }));
  await chooseEntry(user, dialog.getByRole('button', { name: /^Report/ }), ON_TIME.name);
  await user.type(dialog.getByRole('textbox', { name: 'Title of the card' }), FIRST);
  await typeOverAndLeave(user, dialog.getByRole('spinbutton', { name: 'Target' }), '90');
  await user.click(dialog.getByRole('button', { name: 'Add' }));
  expect(await (await card(FIRST)).findByText('Target: at least 90%')).toBeInTheDocument();
  await save(user);
  await waitFor(() => expect(address()).toBe(`/dashboards/${PAIR.id}`));
  const body = sent(server, create);
  expect(body).toMatchObject({ name: 'Morning view', sharedWith: 'ViewWorkOrders' });
  expect(body.cards).toHaveLength(1);
  expect(body.cards[0]).toMatchObject({ reportId: ON_TIME.id, title: FIRST, shape: 'Number', dimension: null, target: 90, isTargetLimit: false, filter: {}, days: null });
});

test('the menu moves a card, tells its place and keeps the focus', async () => {
  const change = `PUT ${ITEM}`;
  const server = editor({ [change]: () => PAIR });
  const { user } = await openApp(EDIT, server);
  await user.click(await menuOf(FIRST));
  expect(await actionOf(FIRST, 'Move earlier')).toHaveAttribute('aria-disabled', 'true');
  await user.click(await actionOf(FIRST, 'Move later'));
  expect(cardNames()).toEqual([SECOND, FIRST]);
  expect(await menuOf(FIRST)).toHaveFocus();
  expect(await screen.findByText(`${FIRST} is now card 2 of 2.`)).toBeInTheDocument();
  await save(user);
  await waitFor(() => expect(server.sent(change)).toHaveLength(1));
  expect(sent(server, change).cards.map(({ id }) => id)).toEqual([RING_CARD.id, NUMBER_CARD.id]);
  expect(sent(server, change).version).toBe(PAIR.version);
});

test('a card can be dragged to the place of another one', async () => {
  await openApp(EDIT, editor());
  await card(FIRST);
  drag(screen.getByRole('group', { name: SECOND }), screen.getByRole('group', { name: FIRST }));
  await waitFor(() => expect(cardNames()).toEqual([SECOND, FIRST]));
});

test('a card gets wider and is removed', async () => {
  const { user } = await openApp(EDIT, editor());
  const first = await card(FIRST);
  await choose(user, FIRST, 'Wider');
  expect(first.getByText('Card 1 of 2, width: Medium')).toBeInTheDocument();
  expect(await screen.findByText(`${FIRST} now has the width: Medium.`)).toBeInTheDocument();
  await choose(user, FIRST, 'Remove card');
  expect(cardNames()).toEqual([SECOND]);
  expect(screen.getByRole('button', { name: 'Add a card' })).toHaveFocus();
});

test('the dialog offers only what the report can show', async () => {
  const { user } = await openApp(EDIT, editor());
  await user.click(await screen.findByRole('button', { name: 'Add a card' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a card' }));
  await chooseEntry(user, dialog.getByRole('button', { name: /^Report/ }), LATE_WORK.name);
  expect(dialog.queryByRole('combobox', { name: /^Period/ })).not.toBeInTheDocument();
  expect(dialog.queryByRole('checkbox', { name: 'Compare with the period before' })).not.toBeInTheDocument();
  await user.click(dialog.getByRole('combobox', { name: 'Shape' }));
  await waitFor(() => expect(screen.getByRole('option', { name: 'Table', hidden: true })).toBeInTheDocument());
  expect(screen.queryByRole('option', { name: 'Line', hidden: true })).not.toBeInTheDocument();
});

test('a ring needs groups before the card is taken over', async () => {
  const { user } = await openApp(EDIT, editor());
  await user.click(await screen.findByRole('button', { name: 'Add a card' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a card' }));
  await chooseEntry(user, dialog.getByRole('button', { name: /^Report/ }), COMPLETED_WORK.name);
  await user.click(dialog.getByRole('combobox', { name: 'Shape' }));
  await user.click(await screen.findByRole('option', { name: 'Ring', hidden: true }));
  await user.click(dialog.getByRole('button', { name: 'Add' }));
  await waitFor(() => expect(dialog.getByRole('combobox', { name: /^Group by/ })).toBeInvalid());
  expect(cardNames()).toEqual([FIRST, SECOND]);
});

test.each([
  ['dashboard.name_taken', 'You already have a dashboard with this name.'],
  ['dashboard.limit_reached', 'You can keep 20 dashboards. Remove one first.'],
])('%s is explained and nothing is lost', async (code, text) => {
  const { user } = await openApp('/dashboards/new', editor({ [`POST ${DASHBOARDS}`]: () => problem(409, code) }));
  const name = await screen.findByRole('textbox', { name: /^Name/ });
  await user.type(name, 'Morning view');
  await save(user);
  await expectAlert(text);
  expect(name).toHaveValue('Morning view');
});

test('a card that the server refuses is marked', async () => {
  const refusal = () => problem(400, 'validation.failed', { errors: { 'cards[1].shape': ['not_supported'] } });
  const { user } = await openApp(EDIT, editor({ [`PUT ${ITEM}`]: refusal }));
  await card(FIRST);
  await save(user);
  expect(await (await card(SECOND)).findByText('Check this card. Something in it was not accepted.')).toBeInTheDocument();
  expect((await card(FIRST)).queryByText('Check this card. Something in it was not accepted.')).not.toBeInTheDocument();
});

test('a conflict loses nothing that was typed', async () => {
  let version = PAIR.version;
  const change = `PUT ${ITEM}`;
  const server = editor({
    [`GET ${ITEM}`]: () => ({ ...PAIR, name: version === PAIR.version ? PAIR.name : 'Name of the other tab', version }),
    [change]: (body) => ((body as { version: number }).version === version ? PAIR : problem(409, 'version.conflict')),
  });
  const { user } = await openApp(EDIT, server);
  await choose(user, FIRST, 'Remove card');
  const name = screen.getByRole<HTMLInputElement>('textbox', { name: /^Name/ });
  // Another tab is faster.
  version += 1;
  await typeOverAndLeave(user, name, 'My own name');
  await save(user);
  await user.click(await screen.findByRole('button', { name: 'Keep my entries and continue' }));
  expect(await screen.findByText('Your entries are still here. If you save now, they replace the newer version.')).toBeInTheDocument();
  expect(name).toHaveValue('My own name');
  expect(cardNames()).toEqual([SECOND]);
  await save(user);
  await waitFor(() => expect(sent(server, change)).toMatchObject({ version, name: 'My own name' }));
  expect(sent(server, change).cards.map(({ id }) => id)).toEqual([RING_CARD.id]);
});

test('leaving with changes asks first', async () => {
  const { address, user } = await openApp(EDIT, editor());
  await choose(user, FIRST, 'Remove card');
  await user.click(screen.getByRole('link', { name: PAIR.name }));
  expect(await screen.findByRole('alertdialog')).toBeInTheDocument();
  expect(address()).toBe(EDIT);
});

test('a reader of a shared dashboard cannot change it', async () => {
  await openApp(`/dashboards/${NIGHT_VIEW.id}/edit`, editor());
  expect(await screen.findByRole('heading', { name: 'Only the person who made this dashboard can change it.' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Save dashboard' })).not.toBeInTheDocument();
});

test('a card with a day that cannot be read is not taken over', async () => {
  const { user } = await openApp(EDIT, editor());
  await user.click(await screen.findByRole('button', { name: 'Add a card' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a card' }));
  await chooseEntry(user, dialog.getByRole('button', { name: /^Report/ }), COMPLETED_WORK.name);
  await user.click(dialog.getByRole('combobox', { name: /^Period/ }));
  await user.click(await screen.findByRole('option', { name: 'Fixed days', hidden: true }));
  const day = dialog.getByLabelText(/^First day/);
  await user.type(day, 'sometime');
  await user.tab();
  await user.click(dialog.getByRole('button', { name: 'Add' }));
  await waitFor(() => expect(day).toBeInvalid());
  expect(cardNames()).toEqual([FIRST, SECOND]);
});
